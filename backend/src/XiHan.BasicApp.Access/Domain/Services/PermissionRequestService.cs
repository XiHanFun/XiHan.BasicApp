// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using SqlSugar;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Operations.PermissionRequests;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 授权申请的提交、重新提交、撤回、手工处理与查询（作用域）
/// </summary>
/// <remarks>
/// 提交即在同一个事务里经审批业务服务发起 <see cref="PermissionRequestStore.BusinessCode"/> 的流程；
/// 修改后重新提交撤回旧流程、按新内容重新发起；申请人撤回与管理员手工驳回 / 撤回都同时撤回进行中的流程（业务自己撤回，不回调中止）
/// Workflow 模块关掉时没有审批业务服务：列表照常、进度为空并标「审批未启用」，提交与重新提交即 <see cref="AccessErrors.ApprovalUnavailable"/>（方案 W1）
/// </remarks>
/// <param name="store">读写与校验</param>
/// <param name="ids">ID 生成</param>
/// <param name="workflows">审批业务服务（Workflow 关掉时没有）</param>
public sealed class PermissionRequestService(PermissionRequestStore store, IIdGenerator<Guid> ids, IEnumerable<IWorkflowBusinessService> workflows)
{
    private const string FieldStatus = "status";
    private const string FieldRequestUserId = "requestUserId";
    private const string FieldRoleId = "roleId";
    private const string FieldPermissionCode = "permissionCode";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 审批业务服务
    /// </summary>
    /// <remarks>
    /// Workflow 模块关掉时为空，即审批未启用
    /// </remarks>
    private IWorkflowBusinessService? Workflow => workflows.FirstOrDefault();

    /// <summary>
    /// 提交
    /// </summary>
    /// <param name="request">申请的对象、原因与期望有效期</param>
    /// <param name="context">调用上下文</param>
    /// <returns>新申请；模仿会话、审批未启用、校验不过或发起失败即失败</returns>
    public async Task<Result<PermissionRequestResponse>> CreateAsync(CreatePermissionRequestRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 模仿登录时不能以对方的身份提交申请
        var impersonation = PermissionRequestStore.RejectImpersonation(context);
        if (impersonation.IsFailure)
        {
            return impersonation.Error!;
        }

        // 审批未启用就没有谁能批准它，不收申请
        if (Workflow is not { } workflow)
        {
            return Error.Unavailable(AccessErrors.ApprovalUnavailable, AccessMessages.ApprovalUnavailable);
        }

        // 依次核对：申请的对象与有效期、申请人是这一侧的在用账号、同一对象没有待审批的
        var target = await store.ValidateAsync(request.RoleId, request.PermissionCode, request.ExpectedEffectiveAt, request.ExpectedExpiresAt, context).ConfigureAwait(false);
        if (!target.TryGetValue(out var resolved))
        {
            return target.Error!;
        }

        var requester = await store.RequesterAsync(context).ConfigureAwait(false);
        if (!requester.TryGetValue(out var me))
        {
            return requester.Error!;
        }

        var side = SideRows.SideOf(context);
        var unique = await store.EnsureNoDuplicateAsync(side, me, resolved, null, context.CancellationToken).ConfigureAwait(false);
        if (unique.IsFailure)
        {
            return unique.Error!;
        }

        var row = new SysPermissionRequest
        {
            Id = ids.NewId(),
            TenantId = side,
            RequestUserId = me,
            RoleId = resolved.Role?.Id,
            PermissionCode = resolved.Permission?.Code,
            Reason = request.Reason.Trim(),
            ExpectedEffectiveAt = request.ExpectedEffectiveAt,
            ExpectedExpiresAt = request.ExpectedExpiresAt,
            Remark = Optional(request.Remark),
        };
        // 申请先落库，再在同一个事务里发起流程，发起失败一起回滚
        await store.Rows.InsertAsync(row, context.CancellationToken).ConfigureAwait(false);
        var started = await StartAsync(workflow, row.Id, resolved, me, context).ConfigureAwait(false);
        return started.IsSuccess ? await GetAsync(row.Id, context).ConfigureAwait(false) : started.Error!;
    }

    /// <summary>
    /// 替用户提交
    /// </summary>
    /// <remarks>
    /// 给用户指派角色或直授权限触犯「需审批」的约束规则时由 <see cref="ConstraintApprovalRouter"/> 调用：申请人是这个用户、发起人是当前调用者（缺省流程不让发起人与申请人审批），
    /// 原因写明触犯的规则，流程变量 <c>constraintRule</c> 带上规则编码，流程定义可以按它路由。对象、有效期与「同一对象只能有一条待审批」照本人提交的规则核对
    /// </remarks>
    /// <param name="userId">申请人</param>
    /// <param name="roleId">要指派的角色（与权限码二选一）</param>
    /// <param name="permissionCode">要直授的权限码</param>
    /// <param name="effectiveAt">期望生效时间</param>
    /// <param name="expiresAt">期望失效时间</param>
    /// <param name="violation"><c>ACCESS_CONFLICT_018</c>，参数里是规则的编码与名称</param>
    /// <param name="context">调用上下文</param>
    /// <returns>新申请的 ID</returns>
    public async Task<Result<Guid>> SubmitForAsync(Guid userId, Guid? roleId, string? permissionCode, DateTimeOffset? effectiveAt, DateTimeOffset? expiresAt, Error violation, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(violation);
        ArgumentNullException.ThrowIfNull(context);
        var impersonation = PermissionRequestStore.RejectImpersonation(context);
        if (impersonation.IsFailure)
        {
            return impersonation.Error!;
        }

        // 审批未启用就转不了审批，由调用方说明是哪条规则要求审批
        if (Workflow is not { } workflow)
        {
            return Error.Unavailable(AccessErrors.ApprovalUnavailable, AccessMessages.ApprovalUnavailable);
        }

        // 对象、有效期与重复照本人提交的规则核对
        var target = await store.ValidateAsync(roleId, permissionCode, effectiveAt, expiresAt, context).ConfigureAwait(false);
        if (!target.TryGetValue(out var resolved))
        {
            return target.Error!;
        }

        var side = SideRows.SideOf(context);
        var unique = await store.EnsureNoDuplicateAsync(side, userId, resolved, null, context.CancellationToken).ConfigureAwait(false);
        if (unique.IsFailure)
        {
            return unique.Error!;
        }

        // 申请人是这个用户，原因写明触犯的规则
        var row = new SysPermissionRequest
        {
            Id = ids.NewId(),
            TenantId = side,
            RequestUserId = userId,
            RoleId = resolved.Role?.Id,
            PermissionCode = resolved.Permission?.Code,
            Reason = context.Localize(resolved.Role is null ? AccessMessages.PermissionRequestConstraintPermissionReason : AccessMessages.PermissionRequestConstraintRoleReason, violation.Details),
            ExpectedEffectiveAt = effectiveAt,
            ExpectedExpiresAt = expiresAt,
        };
        await store.Rows.InsertAsync(row, context.CancellationToken).ConfigureAwait(false);
        // 发起人不是申请人：标题带上申请人的名字，规则编码进流程变量
        var applicant = await store.DisplayNameAsync(userId, context.CancellationToken).ConfigureAwait(false);
        var started = await StartAsync(workflow, row.Id, resolved, userId, context, violation.Details?["code"] as string, applicant).ConfigureAwait(false);
        return started.IsSuccess ? row.Id : started.Error!;
    }

    /// <summary>
    /// 修改并重新提交
    /// </summary>
    /// <param name="request">申请 ID 与新内容</param>
    /// <param name="context">调用上下文</param>
    /// <returns>修改后的申请；不是本人的、不在待审批、校验不过或发起失败即失败</returns>
    public async Task<Result<PermissionRequestResponse>> UpdateAsync(UpdatePermissionRequestRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var impersonation = PermissionRequestStore.RejectImpersonation(context);
        if (impersonation.IsFailure)
        {
            return impersonation.Error!;
        }

        if (Workflow is not { } workflow)
        {
            return Error.Unavailable(AccessErrors.ApprovalUnavailable, AccessMessages.ApprovalUnavailable);
        }

        var side = SideRows.SideOf(context);
        var found = await store.FindAsync(side, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var row))
        {
            return found.Error!;
        }

        var requester = await store.RequesterAsync(context).ConfigureAwait(false);
        if (!requester.TryGetValue(out var me))
        {
            return requester.Error!;
        }

        // 只能改自己的、还在待审批的；已经批准、驳回或撤回的不能再改
        var maintainable = OwnPending(row, me);
        if (maintainable.IsFailure)
        {
            return maintainable.Error!;
        }

        // 新内容照提交时的规则重新核对，查重时略过这条申请自己
        var target = await store.ValidateAsync(request.RoleId, request.PermissionCode, request.ExpectedEffectiveAt, request.ExpectedExpiresAt, context).ConfigureAwait(false);
        if (!target.TryGetValue(out var resolved))
        {
            return target.Error!;
        }

        var unique = await store.EnsureNoDuplicateAsync(side, me, resolved, row.Id, context.CancellationToken).ConfigureAwait(false);
        if (unique.IsFailure)
        {
            return unique.Error!;
        }

        // 改的还是同一条申请，状态仍是待审批
        row.RoleId = resolved.Role?.Id;
        row.PermissionCode = resolved.Permission?.Code;
        row.Reason = request.Reason.Trim();
        row.ExpectedEffectiveAt = request.ExpectedEffectiveAt;
        row.ExpectedExpiresAt = request.ExpectedExpiresAt;
        row.Remark = Optional(request.Remark);
        await store.Rows.UpdateAsync(row, context.CancellationToken).ConfigureAwait(false);

        // 申请内容变了，审批人此前看到的不再是同一份申请：撤回旧流程、按新内容重新发起
        var withdrawn = await workflow.WithdrawAsync(PermissionRequestStore.BusinessCode, row.Id.ToString(), context.Localize(AccessMessages.PermissionRequestResubmitted), context).ConfigureAwait(false);
        if (withdrawn.IsFailure)
        {
            return withdrawn.Error!;
        }

        var started = await StartAsync(workflow, row.Id, resolved, me, context).ConfigureAwait(false);
        return started.IsSuccess ? await GetAsync(row.Id, context).ConfigureAwait(false) : started.Error!;
    }

    /// <summary>
    /// 申请人撤回自己待审批的申请
    /// </summary>
    /// <param name="request">要撤回的申请 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>逐条的结果；模仿会话或申请人不是在用账号时整体失败</returns>
    public async Task<Result<BatchResult>> WithdrawAsync(PermissionRequestIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var impersonation = PermissionRequestStore.RejectImpersonation(context);
        if (impersonation.IsFailure)
        {
            return impersonation.Error!;
        }

        var requester = await store.RequesterAsync(context).ConfigureAwait(false);
        if (!requester.TryGetValue(out var me))
        {
            return requester.Error!;
        }

        var reason = context.Localize(AccessMessages.PermissionRequestWithdrawnByRequester);
        // 待审批 → 已撤回；不是本人的、已经完结的记失败，不影响其余
        return await EachAsync(request.Ids, context, row => Task.FromResult(OwnPending(row, me)), PermissionRequestStatus.Withdrawn, null, reason).ConfigureAwait(false);
    }

    /// <summary>
    /// 管理员手工驳回或撤回别人待审批的申请
    /// </summary>
    /// <param name="request">申请 ID、目标状态与备注</param>
    /// <param name="context">调用上下文</param>
    /// <returns>逐条的结果；模仿会话或目标状态不允许时整体失败</returns>
    public async Task<Result<BatchResult>> SetStatusAsync(SetPermissionRequestStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var impersonation = PermissionRequestStore.RejectImpersonation(context);
        if (impersonation.IsFailure)
        {
            return impersonation.Error!;
        }

        // 手工只能驳回或撤回；批准要走审批流程，授予才会跟着执行
        if (request.Status is not (PermissionRequestStatus.Rejected or PermissionRequestStatus.Withdrawn))
        {
            return Error.Validation(AccessErrors.PermissionRequestStatusInvalid, AccessMessages.PermissionRequestStatusInvalid, MessageArguments.Of(("status", request.Status)));
        }

        var operatorId = Guid.TryParse(context.GetSecurity().Principal.Id, out var me) ? me : Guid.Empty;
        var remark = Optional(request.Remark);
        // 流程的撤回原因用备注，没填就用统一的说法
        var reason = remark ?? context.Localize(AccessMessages.PermissionRequestClosedByAdmin);
        // 自己的申请不能自己处理，别人的也要自己授得出才能处理；已经是目标状态的算成功
        return await EachAsync(request.Ids, context, row => row.RequestUserId == operatorId
            ? Task.FromResult<Result>(Error.Denied(AccessErrors.PermissionRequestSelfHandled, AccessMessages.PermissionRequestSelfHandled))
            : store.CanGrantAsync(row, context), request.Status, remark, reason, allowSame: true).ConfigureAwait(false);
    }

    /// <summary>
    /// 分页列出这一侧的申请
    /// </summary>
    /// <remarks>
    /// 持有查看权限即看这一侧全部的申请；关键字匹配申请人（经用户目录按登录名与显示名，见 <see cref="PermissionRequestStore.RequestersMatchingAsync"/>）、申请原因与备注，
    /// 筛选申请人、角色、权限码与状态，缺省按提交时间降序
    /// </remarks>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页申请与审批进度；字段或运算符不支持筛选、排序即失败</returns>
    public async Task<Result<PageResult<PermissionRequestResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var query = store.Rows.Query<SysPermissionRequest>(side);
        // 关键字先到用户目录换成申请人，再与原因、备注一起匹配；没有对得上的人就只看原因与备注
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            var requesters = await store.RequestersMatchingAsync(side, keyword, context.CancellationToken).ConfigureAwait(false);
            query = requesters.Count == 0
                ? query.Where(r => r.Reason.Contains(keyword) || (r.Remark != null && r.Remark.Contains(keyword)))
                : query.Where(r => r.Reason.Contains(keyword) || (r.Remark != null && r.Remark.Contains(keyword)) || requesters.Contains(r.RequestUserId));
        }

        // 认不出的字段、运算符或取值一律报错，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value ?? string.Empty;
            ISugarQueryable<SysPermissionRequest>? filtered = (filter.Field, filter.Operator) switch
            {
                (FieldStatus, "eq" or "in") when EnumsOf<PermissionRequestStatus>(value) is { } statuses => query.Where(r => statuses.Contains(r.Status)),
                (FieldRequestUserId, "eq") when Guid.TryParse(value, out var user) => query.Where(r => r.RequestUserId == user),
                (FieldRoleId, "eq") when Guid.TryParse(value, out var role) => query.Where(r => r.RoleId == role),
                (FieldPermissionCode, "eq") => query.Where(r => r.PermissionCode == value),
                _ => null,
            };
            if (filtered is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }

            query = filtered;
        }

        // 没指定排序时，新提交的在前
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(static r => r.CreatedAt, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldCreatedAt => query.OrderBy(static r => r.CreatedAt, direction),
                FieldStatus => query.OrderBy(static r => r.Status, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var page = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        // 这一页的审批进度一次取回，再投影补上各种名字
        var progress = await ProgressAsync(page, context).ConfigureAwait(false);
        if (!progress.TryGetValue(out var map))
        {
            return progress.Error!;
        }

        return new PageResult<PermissionRequestResponse>(await store.ProjectAsync(page, map.TryGetValue(out var known) ? known : null, context).ConfigureAwait(false), total.Value, request.Page);
    }

    /// <summary>
    /// 取一条
    /// </summary>
    /// <param name="id">申请 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>申请与审批进度；不存在即失败</returns>
    public async Task<Result<PermissionRequestResponse>> GetAsync(Guid id, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var found = await store.FindAsync(SideRows.SideOf(context), id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var row))
        {
            return found.Error!;
        }

        var progress = await ProgressAsync([row], context).ConfigureAwait(false);
        if (!progress.TryGetValue(out var map))
        {
            return progress.Error!;
        }

        return (await store.ProjectAsync([row], map.TryGetValue(out var known) ? known : null, context).ConfigureAwait(false))[0];
    }

    /// <summary>
    /// 发起审批流程并回填实例
    /// </summary>
    /// <remarks>
    /// 发起时可能就走完了（结论回写已改了状态）：先重读一遍再回填，免得盖掉
    /// </remarks>
    /// <param name="workflow">审批业务服务</param>
    /// <param name="id">申请 ID</param>
    /// <param name="target">申请的对象</param>
    /// <param name="requester">申请人</param>
    /// <param name="context">调用上下文</param>
    /// <param name="constraintRule">触犯的约束规则编码；本人提交为空</param>
    /// <param name="applicant">替别人发起时写进标题的申请人显示名；本人提交为空</param>
    /// <returns>发起失败即失败</returns>
    private async Task<Result> StartAsync(IWorkflowBusinessService workflow, Guid id, PermissionRequestTarget target, Guid requester, InvocationContext context, string? constraintRule = null, string? applicant = null)
    {
        // 流程变量：流程定义可以按申请的内容路由
        var variables = new JsonObject
        {
            ["requestUserId"] = requester.ToString(),
            ["roleId"] = target.Role?.Id.ToString(),
            ["roleCode"] = target.Role?.Code,
            ["permissionCode"] = target.Permission?.Code,
            ["constraintRule"] = constraintRule,
        };
        var started = await workflow.StartAsync(new WorkflowBusinessStartRequest(PermissionRequestStore.BusinessCode, id.ToString(), PermissionRequestStore.TitleOf(target, context, applicant), variables), context).ConfigureAwait(false);
        if (!started.TryGetValue(out var instance))
        {
            return started.Error!;
        }

        var reloaded = await store.FindAsync(SideRows.SideOf(context), id, context.CancellationToken).ConfigureAwait(false);
        if (!reloaded.TryGetValue(out var row))
        {
            return reloaded.Error!;
        }

        row.WorkflowInstanceId = instance.InstanceId;
        await store.Rows.UpdateAsync(row, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 逐条置为完结状态，并撤回进行中的流程
    /// </summary>
    /// <param name="ids">申请 ID，重复的只处理一次</param>
    /// <param name="context">调用上下文</param>
    /// <param name="check">判断能不能处理这一条</param>
    /// <param name="status">要置成的完结状态</param>
    /// <param name="remark">写进申请的备注；为空保留原来的</param>
    /// <param name="reason">撤回流程的原因</param>
    /// <param name="allowSame">为真时已经是目标状态的算成功，否则记失败</param>
    /// <returns>逐条的结果；撤回流程失败时整体失败</returns>
    private async Task<Result<BatchResult>> EachAsync(IReadOnlyList<Guid> ids, InvocationContext context, Func<SysPermissionRequest, Task<Result>> check, PermissionRequestStatus status, string? remark, string reason, bool allowSame = false)
    {
        var side = SideRows.SideOf(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in ids.Distinct())
        {
            var found = await store.FindAsync(side, id, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var row))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            // 不能处理的记失败，接着处理下一条
            var allowed = await check(row).ConfigureAwait(false);
            if (allowed.IsFailure)
            {
                failed.Add(BatchFailure.From(id, allowed.Error!));
                continue;
            }

            // 已经是目标状态的不用再动；其余只有待审批的能转成完结状态
            if (allowSame && row.Status == status)
            {
                succeeded.Add(id);
                continue;
            }

            if (row.Status != PermissionRequestStatus.Pending)
            {
                failed.Add(new BatchFailure(id, AccessErrors.PermissionRequestNotPending, AccessMessages.PermissionRequestNotPending.L(("id", id), ("status", row.Status))));
                continue;
            }

            row.Status = status;
            row.Remark = remark ?? row.Remark;
            await store.Rows.UpdateAsync(row, context.CancellationToken).ConfigureAwait(false);
            // 申请完结了，进行中的流程也要撤掉，免得审批人再去处理
            if (Workflow is { } workflow)
            {
                var withdrawn = await workflow.WithdrawAsync(PermissionRequestStore.BusinessCode, id.ToString(), reason, context).ConfigureAwait(false);
                if (withdrawn.IsFailure)
                {
                    return withdrawn.Error!;
                }
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 核对申请是本人的且还在待审批
    /// </summary>
    /// <param name="row">申请</param>
    /// <param name="me">当前用户</param>
    /// <returns>不是本人的，或已经完结即失败</returns>
    private static Result OwnPending(SysPermissionRequest row, Guid me)
        => row.RequestUserId != me
            ? Result.Failure(Error.Denied(AccessErrors.PermissionRequestNotOwner, AccessMessages.PermissionRequestNotOwner))
            : row.Status != PermissionRequestStatus.Pending
                ? Result.Failure(Error.Conflict(AccessErrors.PermissionRequestNotPending, AccessMessages.PermissionRequestNotPending, MessageArguments.Of(("id", row.Id), ("status", row.Status))))
                : Result.Success();

    /// <summary>
    /// 一批申请的审批进度
    /// </summary>
    /// <remarks>
    /// 审批未启用时整个为空，与启用了但没有进度分得开
    /// </remarks>
    /// <param name="rows">申请</param>
    /// <param name="context">调用上下文</param>
    /// <returns>按申请 ID 索引的进度；审批未启用为空</returns>
    private async Task<Result<Maybe<IReadOnlyDictionary<string, WorkflowBusinessProgress>>>> ProgressAsync(IReadOnlyList<SysPermissionRequest> rows, InvocationContext context)
    {
        if (Workflow is not { } workflow)
        {
            return Maybe.None<IReadOnlyDictionary<string, WorkflowBusinessProgress>>();
        }

        var progress = await workflow.ProgressAsync(PermissionRequestStore.BusinessCode, [.. rows.Select(static r => r.Id.ToString())], context).ConfigureAwait(false);
        return progress.TryGetValue(out var map) ? Maybe.Some(map) : progress.Error!;
    }

    /// <summary>
    /// 去掉首尾空白，空白当作没填
    /// </summary>
    /// <param name="value">原文</param>
    /// <returns>去掉首尾空白的文本；没有内容为空</returns>
    private static string? Optional(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// 解析逗号分隔的枚举名
    /// </summary>
    /// <param name="value">逗号分隔的枚举名，不分大小写</param>
    /// <returns>枚举值；有一个认不出即为空（交给不支持的筛选报错）</returns>
    private static List<TEnum>? EnumsOf<TEnum>(string value) where TEnum : struct, Enum
    {
        var parts = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var parsed = new List<TEnum>(parts.Length);
        foreach (var part in parts)
        {
            // 数字文本也解析得出来，还要看是不是定义过的值
            if (!Enum.TryParse<TEnum>(part, ignoreCase: true, out var item) || !Enum.IsDefined(item))
            {
                return null;
            }

            parsed.Add(item);
        }

        return parsed.Count == 0 ? null : parsed;
    }
}
