// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.Roles;

/// <summary>
/// 给角色授予权限
/// </summary>
/// <remarks>
/// <c>POST /api/roles/{id}:grant</c>。权限码须在目录里且作用侧相符；已有的授予算成功
/// 先过权限互斥（拦下的权限码记为失败 <c>ACCESS_CONFLICT_012</c>）；带有效期或原因时为这些权限码写 Grant 规则（原来的 Deny 一并改成授予），不带即普通授予（删掉原有的规则行）
/// </remarks>
/// <param name="service">角色域服务</param>
/// <param name="catalog">权限目录</param>
/// <param name="grants">角色授予</param>
/// <param name="rules">授予规则</param>
/// <param name="conditions">权限条件（绑定没了连同删除）</param>
/// <param name="enforcer">约束规则求值</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.RolesGrant)]
public sealed class GrantRole(RoleService service, PermissionCatalog catalog, RoleGrants grants, PermissionRuleWriter rules, PermissionConditionService conditions, ConstraintEnforcer enforcer) : IOperation<RolePermissionsRequest, PermissionBatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "roles.grant";

    /// <inheritdoc />
    public async ValueTask<Result<PermissionBatchResult>> HandleAsync(RolePermissionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var window = GrantWindow.Validate(request.EffectiveAt, request.ExpiresAt);
        if (window.IsFailure)
        {
            return window.Error!;
        }

        var result = await RolePermissionBatch.RunAsync(request, context, service, catalog, PermissionChangeType.RoleGrant, grants.GrantAsync, async (role, accepted, ct) =>
            await enforcer.ScreenPermissionsAsync(role.OwnerTenantId, [.. (await grants.ListAsync(role, ct).ConfigureAwait(false)).ValueOrThrow()], accepted, context, roleId: role.Id).ConfigureAwait(false)).ConfigureAwait(false);
        if (!result.TryGetValue(out var batch))
        {
            return result;
        }

        var written = await rules.SetAsync(SideRows.SideOf(context), GrantSubjectKind.Role, request.Id, batch.Succeeded, PermissionAction.Grant, request.EffectiveAt, request.ExpiresAt, request.Reason, context.CancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written.Error!;
        }

        // 拒绝换成了授予：拒绝上的条件随之删除
        var cleared = await conditions.RemoveBindingsAsync(SideRows.SideOf(context), GrantSubjectKind.Role, request.Id, batch.Succeeded, PermissionAction.Deny, context.CancellationToken).ConfigureAwait(false);
        return cleared.IsFailure ? cleared.Error! : batch;
    }
}
