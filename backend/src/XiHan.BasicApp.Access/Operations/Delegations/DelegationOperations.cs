// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Queries;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Operations.Delegations;

/// <summary>
/// 分页列出当前一侧的委托
/// </summary>
/// <remarks>
/// <c>POST /api/delegations:list</c>。状态按撤销时间与有效期推出（未到生效时间、生效中、已到期、已撤销）
/// </remarks>
/// <param name="queries">委托查询</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.DelegationsRead)]
public sealed class ListDelegations(DelegationQueries queries) : IOperation<PageRequest, PageResult<DelegationResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "delegations.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<DelegationResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 新建委托
/// </summary>
/// <remarks>
/// <c>POST /api/delegations:create</c>。委托人此刻须持有所委托的权限码或角色；被委托人在有效期内按无条件授予拿到权限码，或按角色的继承链拿到授予（不拿数据范围与字段安全）
/// 委托角色等于被委托人多持有一个角色：过静态职责分离、基数与条件
/// 代他人委托时操作者自己也要持有（或持 <c>*</c>）：不然持有委托权限的人能把所有者的权限委托给自己
/// 被委托人是外部账号时只能委托对外开放的权限码（角色即它与上级授予的码），否则 <see cref="AccessErrors.DelegationNotExternal"/> 并列出不对外开放的码
/// </remarks>
/// <param name="service">委托服务</param>
/// <param name="enforcer">约束规则求值</param>
/// <param name="users">用户仓储（被委托人的登录名）</param>
/// <param name="evaluator">授予全貌（核对代他人委托的操作者）</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.DelegationsCreate)]
public sealed class CreateDelegation(DelegationService service, ConstraintEnforcer enforcer, IRepository<SysUser, Guid> users, GrantEvaluator evaluator) : IOperation<CreateDelegationRequest, DelegationResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "delegations.create";

    /// <inheritdoc />
    public async ValueTask<Result<DelegationResponse>> HandleAsync(CreateDelegationRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先核对操作者有没有资格替这位委托人转出去
        var owner = SideRows.SideOf(context);
        var entitled = await EntitledAsync(owner, request, context).ConfigureAwait(false);
        if (!entitled.TryGetValue(out var mayDelegate))
        {
            return entitled.Error!;
        }

        if (!mayDelegate)
        {
            return Error.Denied(AccessErrors.DelegationNotEntitled, AccessMessages.DelegationNotEntitled);
        }

        // 写入委托：双方在不在这一侧、委托人是否持有、有效期与重复都在委托服务里校验
        var created = await service.CreateAsync(owner, request.ToDefinition(), context.CancellationToken).ConfigureAwait(false);
        if (!created.TryGetValue(out var delegation))
        {
            return created.Error!;
        }

        // 委托角色等于让被委托人多持有一个角色，要过约束规则。委托已经写入，拦下时返回失败、随事务回滚
        if (delegation.RoleId is { } roleId)
        {
            // 把这次委托的角色并进已持有的角色，按「委托之后」的样子判定
            var held = await enforcer.HeldRolesAsync(delegation.OwnerTenantId, delegation.DelegateeId, context.CancellationToken).ConfigureAwait(false);
            held.Add(roleId);
            var delegatee = await users.FindAsync(delegation.DelegateeId, context.CancellationToken).ConfigureAwait(false);
            var violations = await enforcer.CheckUserRolesAsync(delegation.OwnerTenantId, delegation.DelegateeId, delegatee.TryGetValue(out var user) ? user.UserName : null, held, [roleId], context).ConfigureAwait(false);
            if (ConstraintEnforcer.Settle(context, violations, roleId, delegation.DelegateeId) is { } blocked)
            {
                return blocked;
            }
        }

        DelegationLog.Record(context, delegation, "create");
        return await DelegationLog.RespondAsync(service, delegation, context).ConfigureAwait(false);
    }

    /// <summary>
    /// 操作者能否办这次委托
    /// </summary>
    /// <remarks>
    /// 委托自己手里的不用再核对。代他人委托时操作者自己也要持有同样的权限或角色，或持有 <c>*</c>，否则有委托权限的人能把别人的权限转给自己
    /// </remarks>
    /// <param name="owner">所属侧：平台为 <c>platform</c>，否则是租户 ID</param>
    /// <param name="request">新建委托的请求</param>
    /// <param name="context">调用上下文</param>
    /// <returns>有资格为真。操作者没有用户身份为假</returns>
    private async Task<Result<bool>> EntitledAsync(string owner, CreateDelegationRequest request, InvocationContext context)
    {
        // 调用方不是用户（主体 ID 不是用户 ID），谈不上持有什么
        if (!Guid.TryParse(context.GetSecurity().Principal.Id, out var caller))
        {
            return false;
        }

        // 委托自己的：委托人是否真的持有由委托服务校验
        if (caller == request.DelegatorId)
        {
            return true;
        }

        // 代他人委托：持有 * 的直接放行，否则要自己也持有这个权限码或角色
        var holdsAll = await evaluator.HoldsAsync(owner, caller, PermissionGrant.All, null, context.CancellationToken).ConfigureAwait(false);
        if (!holdsAll.TryGetValue(out var all) || all)
        {
            return holdsAll;
        }

        return await evaluator.HoldsAsync(owner, caller, request.Permission, request.RoleId, context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 撤销委托
/// </summary>
/// <remarks>
/// <c>POST /api/delegations:revoke</c>。只撤销未到生效时间或生效中的，保留记录；撤销即刻失效
/// </remarks>
/// <param name="service">委托服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.DelegationsRevoke)]
public sealed class RevokeDelegation(DelegationService service) : IOperation<RevokeDelegationRequest, DelegationResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "delegations.revoke";

    /// <inheritdoc />
    public async ValueTask<Result<DelegationResponse>> HandleAsync(RevokeDelegationRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只在当前一侧里找：别的侧的委托等同不存在
        if (!(await service.FindAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var delegation))
        {
            return Error.NotFound(AccessErrors.DelegationNotFound, AccessMessages.DelegationNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 记下撤销人。已撤销或已到期的不能再撤，由委托服务拦下
        var revokedBy = Guid.TryParse(context.GetSecurity().Principal.Id, out var actor) ? actor : (Guid?)null;
        var revoked = await service.RevokeAsync(delegation, revokedBy, context.CancellationToken).ConfigureAwait(false);
        if (revoked.IsFailure)
        {
            return revoked.Error!;
        }

        // 撤销只写撤销时间、记录保留，再留一条权限变更日志
        DelegationLog.Record(context, delegation, "revoke");
        return await DelegationLog.RespondAsync(service, delegation, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 删除委托记录
/// </summary>
/// <remarks>
/// <c>POST /api/delegations:delete</c>。任何状态都可删；生效中的随之失效
/// </remarks>
/// <param name="service">委托服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.DelegationsDelete)]
public sealed class DeleteDelegations(DelegationService service) : IOperation<DelegationIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "delegations.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(DelegationIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐条删除：找不到的只记这一条失败，其余照常
        foreach (var id in request.Ids.Distinct())
        {
            if (!(await service.FindAsync(id, owner, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var delegation))
            {
                failed.Add(new BatchFailure(id, AccessErrors.DelegationNotFound, AccessMessages.DelegationNotFound.L(("id", id))));
                continue;
            }

            // 生效中的委托删掉即失效。写库失败不归到单条：整次调用失败，前面删掉的随事务回滚
            var removed = await service.DeleteAsync(delegation, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            DelegationLog.Record(context, delegation, "delete");
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}

/// <summary>
/// 委托的权限变更日志与响应组装
/// </summary>
internal static class DelegationLog
{
    /// <summary>
    /// 记一条权限变更日志（Delegation）
    /// </summary>
    /// <remarks>
    /// 目标用户是被委托人，明细写动作、委托人与目标
    /// </remarks>
    /// <param name="context">调用上下文（日志登记在它上面）</param>
    /// <param name="delegation">变动的委托</param>
    /// <param name="action">动作：<c>create</c>、<c>revoke</c> 或 <c>delete</c></param>
    public static void Record(InvocationContext context, SysPermissionDelegation delegation, string action)
    {
        context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.Delegation)
        {
            RoleId = delegation.RoleId,
            TargetUserId = delegation.DelegateeId,
            PermissionCodes = delegation.Permission is { } permission ? [permission] : [],
            Detail = $"{action} from:{delegation.DelegatorId} {(delegation.Permission is { } code ? code : $"role:{delegation.RoleId}")} until:{delegation.ExpiresAt:O}",
        });
    }

    /// <summary>
    /// 带显示名的响应
    /// </summary>
    /// <param name="service">委托服务</param>
    /// <param name="delegation">委托</param>
    /// <param name="context">调用上下文</param>
    /// <returns>带用户与角色显示名、按此刻推出状态的响应</returns>
    public static async Task<DelegationResponse> RespondAsync(DelegationService service, SysPermissionDelegation delegation, InvocationContext context)
    {
        var (users, roles) = await service.NamesAsync([delegation], delegation.OwnerTenantId, context.CancellationToken).ConfigureAwait(false);
        return DelegationResponse.From(delegation, service.Now, users, roles);
    }
}
