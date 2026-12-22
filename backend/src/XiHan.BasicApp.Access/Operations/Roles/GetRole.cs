// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.Roles;

/// <summary>
/// 角色详情：<c>GET /api/roles/{id}</c>，带当前授予的权限码与成员数
/// </summary>
/// <param name="service">角色域服务</param>
/// <param name="grants">角色授予</param>
/// <param name="scopes">角色数据范围服务</param>
/// <param name="members">指派仓储</param>
/// <param name="rules">授予规则</param>
/// <param name="dimensions">维度取值服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.RolesRead)]
public sealed class GetRole(RoleService service, RoleGrants grants, IRepository<SysUserRole, Guid> members, RoleDataScopeService scopes, PermissionRuleWriter rules, DataScopeDimensionValueService dimensions) : IOperation<GetRoleRequest, RoleDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "roles.get";

    /// <inheritdoc />
    public async ValueTask<Result<RoleDetailResponse>> HandleAsync(GetRoleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只在当前一侧里找：别的侧的角色等同不存在
        if (!(await service.FindAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var role))
        {
            return Error.NotFound(AccessErrors.RoleNotFound, AccessMessages.RoleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        var listed = await grants.ListAsync(role, context.CancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var permissions))
        {
            return listed.Error!;
        }

        // 成员数按指派行数，已到期的也算在内
        var roleId = role.Id;
        var count = await members.CountAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.RoleId == roleId)), context.CancellationToken).ConfigureAwait(false);
        // 只有自定义范围才有部门明细，别的范围不用查
        var custom = role.DataScope == DataScope.Custom
            ? (await scopes.ListAsync(role.Id, context.CancellationToken).ConfigureAwait(false)).Select(static s => new DataScopeDepartmentRequest(s.DepartmentId, s.IncludeChildren)).ToList()
            : [];
        // 授予规则（拒绝、有效期与原因）和业务维度的取值一并带上，一次取全
        var ruleRows = await rules.ListAsync(role.OwnerTenantId, GrantSubjectKind.Role, role.Id, context.CancellationToken).ConfigureAwait(false);
        var dimensionValues = await dimensions.ListAsync(role.OwnerTenantId, DataScopeSubjectKind.Role, role.Id, context.CancellationToken).ConfigureAwait(false);
        return new RoleDetailResponse(RoleResponse.From(role), permissions, count, custom, ruleRows.OrderBy(static r => r.Permission, StringComparer.Ordinal).Select(PermissionRuleResponse.From).ToList(), dimensionValues);
    }
}
