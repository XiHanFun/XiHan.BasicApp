// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Services;
using XiHan.BasicApp.Organization.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Organization.Operations.Departments;

/// <summary>
/// 修改部门
/// </summary>
/// <remarks>
/// <c>PUT /api/departments/{id}</c>（名称、类型、负责人、排序、联系方式、说明、状态；上级走 <c>departments.move</c>）
/// 名称或负责人真的变了才发领域事件 <c>basicapp.organization.department-changed</c>（Chat 据此对齐部门群的名称与群主）
/// </remarks>
/// <param name="departments">部门仓储</param>
/// <param name="service">部门域服务</param>
/// <param name="members">成员域服务（核对负责人）</param>
/// <param name="snapshots">部门缓存</param>
/// <param name="clock">时间源</param>
[Operation(Id, Expose = Expose.Http, Permission = OrganizationPermissions.DepartmentsUpdate)]
public sealed class UpdateDepartment(IRepository<SysDepartment, Guid> departments, DepartmentService service, MembershipService members, DepartmentSnapshots snapshots, TimeProvider clock) : IOperation<UpdateDepartmentRequest, DepartmentResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "departments.update";

    /// <inheritdoc />
    public async ValueTask<Result<DepartmentResponse>> HandleAsync(UpdateDepartmentRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (!OrganizationScope.RequireTenant(context).TryGetValue(out var tenantId))
        {
            return OrganizationScope.RequireTenant(context).Error!;
        }

        if (!(await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var department))
        {
            return Error.NotFound(OrganizationErrors.DepartmentNotFound, OrganizationMessages.DepartmentNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 负责人要是本租户的用户，外部成员也可以
        if (request.LeaderUserId is { } leaderId && !(await members.FindUserInTenantAsync(leaderId, tenantId, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.Validation(OrganizationErrors.UserNotInTenant, OrganizationMessages.UserNotInTenant, MessageArguments.Of(("userId", leaderId)));
        }

        // 部门群的名称与群主跟着这两项走，真的变了才发事件
        var name = request.Name.Trim();
        if (!string.Equals(department.Name, name, StringComparison.Ordinal) || department.LeaderUserId != request.LeaderUserId)
        {
            department.RecordChanged(clock.GetUtcNow());
        }

        // 按请求整份覆盖，没填的可选项就是清空；编码与上级不在这里改
        department.Name = name;
        department.LeaderUserId = request.LeaderUserId;
        department.DepartmentType = request.DepartmentType;
        department.Order = request.Order;
        department.Phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        department.Email = string.IsNullOrWhiteSpace(request.Email) ? null : request.Email.Trim();
        department.Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();
        department.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        department.Status = request.Status;
        var updated = await departments.UpdateAsync(department, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 部门树按租户整份缓存，写入后失效
        await snapshots.InvalidateAsync(tenantId, context.CancellationToken).ConfigureAwait(false);
        return DepartmentResponse.From(department);
    }
}
