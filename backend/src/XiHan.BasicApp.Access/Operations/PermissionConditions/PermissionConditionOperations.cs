// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Operations.PermissionConditions;

/// <summary>
/// 列出条件属性目录
/// </summary>
/// <remarks>
/// <c>GET /api/permission-conditions:attributes</c>。权限条件与访问策略共用，带每个属性可用的运算符与认证前能否取得
/// </remarks>
/// <param name="registry">条件属性登记表</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsRead)]
public sealed class ListConditionAttributes(IConditionAttributeRegistry registry) : IOperation<ConditionAttributesRequest, ConditionAttributesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.attributes";

    /// <inheritdoc />
    public ValueTask<Result<ConditionAttributesResponse>> HandleAsync(ConditionAttributesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return ValueTask.FromResult<Result<ConditionAttributesResponse>>(Of(registry));
    }

    /// <summary>
    /// 登记表投影成目录（访问策略的 <c>policies.attributes</c> 共用）
    /// </summary>
    /// <param name="registry">条件属性登记表</param>
    /// <returns>属性目录，带可用的运算符与认证前能否取得</returns>
    public static ConditionAttributesResponse Of(IConditionAttributeRegistry registry)
    {
        ArgumentNullException.ThrowIfNull(registry);
        return new ConditionAttributesResponse(registry.Attributes
            .Select(static a => new ConditionAttributeResponse(a.Name, a.Kind, a.IsMultiValued, a.IsFamily, a.Aliases ?? [], ConditionOperatorRules.AllowedFor(a), AccessConditionAttributes.BeforeAuthentication.Contains(a.Name)))
            .ToList());
    }
}

/// <summary>
/// 列出一个主体上的授权绑定与条件
/// </summary>
/// <remarks>
/// <c>GET /api/permission-conditions?subjectKind=&amp;subjectId=</c>。授予来自框架授予存储，拒绝来自规则行；子句含停用的
/// </remarks>
/// <param name="service">条件服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsRead)]
public sealed class ListPermissionConditions(PermissionConditionService service) : IOperation<PermissionConditionsRequest, PermissionConditionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.list";

    /// <inheritdoc />
    public async ValueTask<Result<PermissionConditionsResponse>> HandleAsync(PermissionConditionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        // 先取主体此刻的授予与拒绝。主体不在这一侧，或角色是内置的、停用的，到这里就失败
        var bindings = await service.BindingsAsync(owner, request.SubjectKind, request.SubjectId, context.CancellationToken).ConfigureAwait(false);
        if (!bindings.TryGetValue(out var current))
        {
            return bindings.Error!;
        }

        // 再取挂在它们上面的条件子句，停用的也列出来
        var rows = await service.ListAsync(owner, request.SubjectKind, request.SubjectId, context.CancellationToken).ConfigureAwait(false);
        return new PermissionConditionsResponse(
            request.SubjectKind,
            request.SubjectId,
            [.. current.OrderBy(static b => b.Permission, StringComparer.Ordinal).ThenBy(static b => b.Action).Select(static b => new ConditionBindingResponse(b.Permission, b.Action, b.EffectiveAt, b.ExpiresAt))],
            [.. rows.OrderBy(static c => c.Permission, StringComparer.Ordinal).ThenBy(static c => c.Action).ThenBy(static c => c.GroupNo).ThenBy(static c => c.CreatedAt).Select(PermissionConditionResponse.From)]);
    }
}

/// <summary>
/// 在授权绑定上加一条条件子句
/// </summary>
/// <remarks>
/// <c>POST /api/permission-conditions</c>。挂在授予上是满足才授予，挂在拒绝上是满足才拒绝；调用时按请求属性判定
/// </remarks>
/// <param name="service">条件服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsCreate)]
public sealed class CreatePermissionCondition(PermissionConditionService service) : IOperation<CreatePermissionConditionRequest, PermissionConditionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.create";

    /// <inheritdoc />
    public async ValueTask<Result<PermissionConditionResponse>> HandleAsync(CreatePermissionConditionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 条件只能挂在主体确实有的授予或拒绝上，没有这个绑定由条件服务拦下
        var binding = new ConditionBinding(request.SubjectKind, request.SubjectId, request.Permission.Trim(), request.Action);
        var created = await service.CreateAsync(SideRows.SideOf(context), binding, request.ToDefinition(), context.CancellationToken).ConfigureAwait(false);
        if (!created.TryGetValue(out var condition))
        {
            return created.Error!;
        }

        // 条件改变授权何时算数，按权限变更留一条日志
        ConditionLog.Record(context, condition, "create");
        return PermissionConditionResponse.From(condition);
    }
}

/// <summary>
/// 修改一条条件子句（含启停）
/// </summary>
/// <remarks>
/// <c>PUT /api/permission-conditions/{id}</c>。启用时重新校验绑定
/// </remarks>
/// <param name="service">条件服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsUpdate)]
public sealed class UpdatePermissionCondition(PermissionConditionService service) : IOperation<UpdatePermissionConditionRequest, PermissionConditionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.update";

    /// <inheritdoc />
    public async ValueTask<Result<PermissionConditionResponse>> HandleAsync(UpdatePermissionConditionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只在当前一侧里找：别的侧的子句等同不存在
        if (!(await service.FindAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var condition))
        {
            return Error.NotFound(AccessErrors.ConditionNotFound, AccessMessages.ConditionNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 只改子句内容，挂在哪个授权上不变。启用时重新核对那个授权还在不在
        var updated = await service.UpdateAsync(condition, request.ToDefinition(), context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        ConditionLog.Record(context, condition, "update");
        return PermissionConditionResponse.From(condition);
    }
}

/// <summary>
/// 删除条件子句
/// </summary>
/// <remarks>
/// <c>DELETE /api/permission-conditions?ids=</c>
/// </remarks>
/// <param name="service">条件服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsDelete)]
public sealed class DeletePermissionConditions(PermissionConditionService service) : IOperation<PermissionConditionIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(PermissionConditionIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐条删除：找不到的只记这一条失败，其余照常
        foreach (var id in request.Ids.Distinct())
        {
            if (!(await service.FindAsync(id, owner, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var condition))
            {
                failed.Add(new BatchFailure(id, AccessErrors.ConditionNotFound, AccessMessages.ConditionNotFound.L(("id", id))));
                continue;
            }

            // 写库失败不归到单条：整次调用失败，前面删掉的随事务回滚
            var removed = await service.DeleteAsync(condition, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            ConditionLog.Record(context, condition, "delete");
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}

/// <summary>
/// 权限条件的权限变更日志（ConditionChange）
/// </summary>
/// <remarks>
/// 目标是角色或用户，明细写动作、绑定与子句
/// </remarks>
internal static class ConditionLog
{
    /// <summary>
    /// 记一条
    /// </summary>
    /// <param name="context">调用上下文（日志登记在它上面）</param>
    /// <param name="condition">变动的条件子句</param>
    /// <param name="action">动作：<c>create</c>、<c>update</c> 或 <c>delete</c></param>
    public static void Record(InvocationContext context, SysPermissionCondition condition, string action)
    {
        // 主体是角色就记角色，是用户就记目标用户，明细写动作与子句的内容
        context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.ConditionChange)
        {
            RoleId = condition.SubjectKind == GrantSubjectKind.Role ? condition.SubjectId : null,
            TargetUserId = condition.SubjectKind == GrantSubjectKind.User ? condition.SubjectId : null,
            PermissionCodes = [condition.Permission],
            Detail = $"{action} {condition.Action} group:{condition.GroupNo} {(condition.IsNegated ? "not " : string.Empty)}{condition.AttributeName} {condition.Operator} {condition.Value} {condition.Status}",
        });
    }
}

/// <summary>
/// 条件试算
/// </summary>
/// <remarks>
/// <c>GET /api/permission-conditions:trial</c>。一个用户在一个权限码上按给定的请求情形判定，逐组逐子句说明；按他此刻的有效指派与委托，不看令牌
/// </remarks>
/// <param name="insight">试算与盘点</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsTrial)]
public sealed class TrialPermissionCondition(ConditionInsightService insight) : IOperation<ConditionTrialRequest, ConditionTrialResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.trial";

    /// <inheritdoc />
    public async ValueTask<Result<ConditionTrialResponse>> HandleAsync(ConditionTrialRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await insight.TrialAsync(SideRows.SideOf(context), request, e => context.Localize(e), context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 影响试算
/// </summary>
/// <remarks>
/// <c>GET /api/permission-conditions:batch-trial</c>。一个绑定影响到的人此刻各自的结论（角色即它及其下级角色的有效成员，最多 200 人）
/// </remarks>
/// <param name="insight">试算与盘点</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsTrial)]
public sealed class BatchTrialPermissionCondition(ConditionInsightService insight) : IOperation<ConditionBatchTrialRequest, ConditionBatchTrialResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.batch-trial";

    /// <inheritdoc />
    public async ValueTask<Result<ConditionBatchTrialResponse>> HandleAsync(ConditionBatchTrialRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await insight.BatchTrialAsync(SideRows.SideOf(context), request, context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 条件盘点
/// </summary>
/// <remarks>
/// <c>GET /api/permission-conditions:inventory</c>。这一侧每条子句的诊断（属性未登记、旧写法、编译不过、绑定已不在）与所在组的结论
/// </remarks>
/// <param name="insight">试算与盘点</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.PermissionConditionsTrial)]
public sealed class PermissionConditionInventory(ConditionInsightService insight) : IOperation<ConditionInventoryRequest, ConditionInventoryResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "permission-conditions.inventory";

    /// <inheritdoc />
    public async ValueTask<Result<ConditionInventoryResponse>> HandleAsync(ConditionInventoryRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await insight.InventoryAsync(SideRows.SideOf(context), e => context.Localize(e), context.CancellationToken).ConfigureAwait(false);
    }
}
