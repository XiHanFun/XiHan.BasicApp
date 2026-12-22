// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.UserGrants;

/// <summary>
/// 列出一个用户在当前这一侧的直接授权
/// </summary>
/// <remarks>
/// <c>GET /api/user-grants?userId=</c>。授予来自框架授予存储（含别的包直接写入的，如超管的 <c>*</c>），拒绝与有效期来自授予规则
/// </remarks>
/// <param name="users">这一侧的用户</param>
/// <param name="grants">用户直接授予</param>
/// <param name="rules">授予规则</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.UserGrantsRead)]
public sealed class ListUserGrants(SideUsers users, Infrastructure.UserGrants grants, PermissionRuleWriter rules) : IOperation<UserGrantsRequest, UserGrantsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "user-grants.list";

    /// <inheritdoc />
    public async ValueTask<Result<UserGrantsResponse>> HandleAsync(UserGrantsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        // 用户要在当前一侧，外部成员也算
        var found = await UserGrantBatch.FindUserAsync(users, request.UserId, owner, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var user))
        {
            return found.Error!;
        }

        // 有哪些授予以框架的授予存储为准，规则行只补有效期与原因
        var listed = await grants.ListAsync(user.Id, owner, context.CancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var granted))
        {
            return listed.Error!;
        }

        var ruleRows = (await rules.ListAsync(owner, GrantSubjectKind.User, user.Id, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static r => r.Permission, StringComparer.Ordinal);
        // 先列授予，再接上只存在于规则行的拒绝，合在一起按权限码排
        var items = granted
            .Select(p => ruleRows.TryGetValue(p, out var rule) && rule.Action == PermissionAction.Grant
                ? new UserGrantResponse(p, PermissionAction.Grant, rule.EffectiveAt, rule.ExpiresAt, rule.Reason)
                : new UserGrantResponse(p, PermissionAction.Grant, null, null, null))
            .Concat(ruleRows.Values.Where(static r => r.Action == PermissionAction.Deny).Select(static r => new UserGrantResponse(r.Permission, PermissionAction.Deny, r.EffectiveAt, r.ExpiresAt, r.Reason)))
            .OrderBy(static g => g.Permission, StringComparer.Ordinal)
            .ToList();
        return new UserGrantsResponse(user.Id, items);
    }
}

/// <summary>
/// 给用户直接授予
/// </summary>
/// <remarks>
/// <c>POST /api/user-grants:grant</c>。权限码须在目录里且作用侧相符；已有的授予算成功。带有效期或原因时写 Grant 规则（原来的 Deny 一并改成授予）
/// 触犯「需审批」约束规则的权限码不授予，替该用户发起授权申请，在结果里记为 <c>ACCESS_CONFLICT_019</c>（已转审批）
/// </remarks>
/// <param name="grants">直授</param>
/// <param name="approvals">转审批</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.UserGrantsGrant)]
public sealed class GrantUser(UserGrantService grants, ConstraintApprovalRouter approvals) : IOperation<UserPermissionsRequest, PermissionBatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "user-grants.grant";

    /// <inheritdoc />
    public async ValueTask<Result<PermissionBatchResult>> HandleAsync(UserPermissionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        // 直授的校验与写入集中在直授服务里，审批通过后的授予也走它
        var granted = await grants.GrantAsync(request, context).ConfigureAwait(false);
        // 触犯需审批规则的权限码还没授予，替用户发起授权申请，结果里换成「已转审批」
        return granted.TryGetValue(out var result) ? await approvals.RouteAsync(request, result, context).ConfigureAwait(false) : granted.Error!;
    }
}

/// <summary>
/// 给用户直接拒绝
/// </summary>
/// <remarks>
/// <c>POST /api/user-grants:deny</c>。用户上的 Deny 压过一切授予（角色、直接授予）；同码的直接授予撤掉，换成 Deny 规则（可带有效期与原因）
/// </remarks>
/// <param name="users">这一侧的用户</param>
/// <param name="catalog">权限目录</param>
/// <param name="grants">用户直接授予</param>
/// <param name="rules">授予规则</param>
/// <param name="conditions">权限条件（绑定没了连同删除）</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.UserGrantsGrant)]
public sealed class DenyUser(SideUsers users, PermissionCatalog catalog, Infrastructure.UserGrants grants, PermissionRuleWriter rules, PermissionConditionService conditions) : IOperation<UserPermissionsRequest, PermissionBatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "user-grants.deny";

    /// <inheritdoc />
    public async ValueTask<Result<PermissionBatchResult>> HandleAsync(UserPermissionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var window = GrantWindow.Validate(request.EffectiveAt, request.ExpiresAt);
        if (window.IsFailure)
        {
            return window.Error!;
        }

        return await UserGrantBatch.RunAsync(request, context, users, catalog, PermissionChangeType.UserDeny, async (user, owner, permissions, ct) =>
        {
            // 拒绝替掉授予：先撤同码的授予，本来就没有也无妨，所以不看结果
            await grants.RevokeAsync(user.Id, owner, permissions, ct).ConfigureAwait(false);
            // 写拒绝规则，再删掉原来授予上的条件。共同骨架只收逐项结果，失败就抛出，整次调用回滚
            (await rules.SetAsync(owner, GrantSubjectKind.User, user.Id, permissions, PermissionAction.Deny, request.EffectiveAt, request.ExpiresAt, request.Reason, ct).ConfigureAwait(false)).ThrowIfFailure();
            (await conditions.RemoveBindingsAsync(owner, GrantSubjectKind.User, user.Id, permissions, PermissionAction.Grant, ct).ConfigureAwait(false)).ThrowIfFailure();
            // 规则写成了，这些权限码就都算成功
            return permissions.Select(p => new PermissionOutcome(new XiHan.Framework.Security.Abstractions.Permissions.PermissionGrant { Subject = Infrastructure.UserGrants.SubjectOf(user.Id), Permission = p, TenantId = Infrastructure.UserGrants.TenantOf(owner) }, Result.Success())).ToList();
        }).ConfigureAwait(false);
    }
}

/// <summary>
/// 撤销用户的直接授予或拒绝
/// </summary>
/// <remarks>
/// <c>POST /api/user-grants:revoke</c>。连同这些权限码上的规则一起删；只有 Deny 的撤销即解除拒绝，算成功；两者都没有的是 NotFound
/// </remarks>
/// <param name="users">这一侧的用户</param>
/// <param name="catalog">权限目录</param>
/// <param name="grants">用户直接授予</param>
/// <param name="rules">授予规则</param>
/// <param name="conditions">权限条件（绑定没了连同删除）</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.UserGrantsGrant)]
public sealed class RevokeUser(SideUsers users, PermissionCatalog catalog, Infrastructure.UserGrants grants, PermissionRuleWriter rules, PermissionConditionService conditions) : IOperation<UserPermissionsRequest, PermissionBatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "user-grants.revoke";

    /// <inheritdoc />
    public ValueTask<Result<PermissionBatchResult>> HandleAsync(UserPermissionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return UserGrantBatch.RunAsync(request, context, users, catalog, PermissionChangeType.UserRevoke, async (user, owner, permissions, ct) =>
        {
            // 撤掉授予，再清这些权限码上的规则（拒绝、有效期与原因）和挂在上面的条件，失败就抛出、整次调用回滚
            var outcomes = await grants.RevokeAsync(user.Id, owner, permissions, ct).ConfigureAwait(false);
            var removed = await rules.RemoveAsync(owner, GrantSubjectKind.User, user.Id, permissions, ct).ConfigureAwait(false);
            (await conditions.RemoveBindingsAsync(owner, GrantSubjectKind.User, user.Id, permissions, null, ct).ConfigureAwait(false)).ThrowIfFailure();
            var cleared = removed.ValueOrThrow();
            // 只有规则、没有授予的（如单独的拒绝），授予存储报没找到，规则既已删掉就算撤销成功
            return outcomes.Select(o => o.Outcome.IsFailure && o.Outcome.Error!.Kind == "NOTFOUND" && cleared.Contains(o.Grant.Permission) ? o with { Outcome = Result.Success() } : o).ToList();
        });
    }
}
