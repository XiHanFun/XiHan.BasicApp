// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Organization.Domain.Services;
using XiHan.BasicApp.Organization.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Organization.Operations.Departments;

/// <summary>
/// 移动部门
/// </summary>
/// <remarks>
/// <c>POST /api/departments/{id}:move</c>。新上级必须存在且不是自己或自己的子孙；整棵子树的闭包行重算
/// </remarks>
/// <param name="service">部门域服务</param>
/// <param name="snapshots">部门缓存</param>
[Operation(Id, Expose = Expose.Http, Permission = OrganizationPermissions.DepartmentsUpdate)]
public sealed class MoveDepartment(DepartmentService service, DepartmentSnapshots snapshots) : IOperation<MoveDepartmentRequest, DepartmentResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "departments.move";

    /// <inheritdoc />
    public async ValueTask<Result<DepartmentResponse>> HandleAsync(MoveDepartmentRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var scope = OrganizationScope.RequireTenant(context);
        if (scope.IsFailure)
        {
            return scope.Error!;
        }

        if (!(await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var department))
        {
            return Error.NotFound(OrganizationErrors.DepartmentNotFound, OrganizationMessages.DepartmentNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 填了新上级就要存在，没填即移到顶层
        if (request.ParentId is { } parentId && !(await service.FindAsync(parentId, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.NotFound(OrganizationErrors.DepartmentNotFound, OrganizationMessages.DepartmentNotFound, MessageArguments.Of(("id", parentId)));
        }

        // 移到自己或子孙之下由域服务拒绝，其余情况重算整棵子树的闭包行
        var moved = await service.MoveAsync(department, request.ParentId, context.CancellationToken).ConfigureAwait(false);
        if (moved.IsFailure)
        {
            return moved.Error!;
        }

        // 部门的上下级变了，缓存失效
        if (scope.TryGetValue(out var tenantId))
        {
            await snapshots.InvalidateAsync(tenantId, context.CancellationToken).ConfigureAwait(false);
        }

        return DepartmentResponse.From(department);
    }
}
