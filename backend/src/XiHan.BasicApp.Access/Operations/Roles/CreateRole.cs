// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.Roles;

/// <summary>
/// 创建角色
/// </summary>
/// <remarks>
/// <c>POST /api/roles</c>。角色码在作用侧内唯一
/// </remarks>
/// <param name="roles">角色仓储</param>
/// <param name="service">角色域服务</param>
/// <param name="scopes">角色数据范围服务</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.RolesCreate)]
public sealed class CreateRole(IRepository<SysRole, Guid> roles, RoleService service, RoleDataScopeService scopes, IIdGenerator<Guid> ids) : IOperation<CreateRoleRequest, RoleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "roles.create";

    /// <inheritdoc />
    public async ValueTask<Result<RoleResponse>> HandleAsync(CreateRoleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var code = request.Code.Trim();
        // 角色码在这一侧内唯一，别的侧用了同样的码不碍事
        if ((await service.FindByCodeAsync(owner, code, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.Conflict(AccessErrors.RoleCodeTaken, AccessMessages.RoleCodeTaken, MessageArguments.Of(("code", code)));
        }

        // 没指定数据范围时，平台角色取全部，租户角色从只看自己起步
        var role = new SysRole
        {
            Id = ids.NewId(),
            OwnerTenantId = owner,
            Code = code,
            Name = request.Name.Trim(),
            Description = Texts.Trimmed(request.Description),
            Order = request.Order,
            DataScope = request.DataScope ?? (TenantIds.IsPlatform(owner) ? DataScope.All : DataScope.SelfOnly),
            RequireTwoFactor = request.RequireTwoFactor,
        };
        // 平台角色只能是全部。新建时不收部门，选自定义范围会因没有部门而不通过，要先建再改
        var validated = await scopes.ValidateAsync(role, role.DataScope, [], context.CancellationToken).ConfigureAwait(false);
        if (validated.IsFailure)
        {
            return validated.Error!;
        }

        var added = await roles.AddAsync(role, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : RoleResponse.From(role);
    }
}
