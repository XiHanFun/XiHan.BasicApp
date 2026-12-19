// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Organization.Domain.Services;
using XiHan.BasicApp.Organization.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Organization.Operations.Memberships;

/// <summary>
/// 把用户移出部门
/// </summary>
/// <remarks>
/// <c>DELETE /api/memberships?ids=...</c>。移出的是主部门时，该用户剩下的第一条归属自动成为主部门
/// 移出即发出领域事件 <c>basicapp.organization.membership-changed</c>（Chat 据此把用户移出部门群）
/// </remarks>
/// <param name="memberships">归属仓储</param>
/// <param name="service">归属域服务</param>
/// <param name="clock">时间源</param>
/// <param name="snapshots">部门缓存</param>
[Operation(Id, Expose = Expose.Http, Permission = OrganizationPermissions.MembershipsDelete)]
public sealed class DeleteMemberships(IRepository<SysUserDepartment, Guid> memberships, MembershipService service, TimeProvider clock, DepartmentSnapshots snapshots) : IOperation<MembershipIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "memberships.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(MembershipIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var scope = OrganizationScope.RequireTenant(context);
        if (scope.IsFailure)
        {
            return scope.Error!;
        }

        var found = (await memberships.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static m => m.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 这一批要移出的都不参与接任：否则接任的随后也被移出，主部门就落空了
        var requested = request.Ids.ToHashSet();
        // 逐项移出，已不存在的记进失败清单，不影响其余的
        foreach (var id in request.Ids.Distinct())
        {
            if (!found.TryGetValue(id, out var membership))
            {
                failed.Add(new BatchFailure(id, OrganizationErrors.MembershipNotFound, OrganizationMessages.MembershipNotFound.L(("id", id))));
                continue;
            }

            // 移出事件随删除一起发出，部门群据此移人
            membership.RecordLeft(clock.GetUtcNow());
            var removed = await memberships.RemoveAsync(membership, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            succeeded.Add(id);
            // 移出的是主部门：剩下的归属按排序号、加入先后取第一条接任
            if (membership.IsPrimary)
            {
                var remaining = (await service.OfUserAsync(membership.UserId, context.CancellationToken).ConfigureAwait(false)).Where(m => !requested.Contains(m.Id)).OrderBy(static m => m.Order).ThenBy(static m => m.CreatedAt).ToList();
                if (remaining.Count > 0)
                {
                    remaining[0].IsPrimary = true;
                    var promoted = await memberships.UpdateAsync(remaining[0], context.CancellationToken).ConfigureAwait(false);
                    if (promoted.IsFailure)
                    {
                        return promoted.Error!;
                    }
                }
            }
        }

        // 部门的成员数变了，缓存失效
        if (succeeded.Count > 0 && scope.TryGetValue(out var tenantId))
        {
            await snapshots.InvalidateAsync(tenantId, context.CancellationToken).ConfigureAwait(false);
        }

        return new BatchResult(succeeded, failed);
    }
}
