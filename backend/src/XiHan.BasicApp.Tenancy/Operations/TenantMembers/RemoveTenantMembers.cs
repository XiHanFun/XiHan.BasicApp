// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.TenantMembers;

/// <summary>
/// 批量移除成员
/// </summary>
/// <remarks>
/// <c>tenant-members.delete</c>（平台侧）。移除后该用户不能再切换进该租户；留在该租户里的会话到续签时被拒（<c>IDENTITY_DENIED_006</c>）
/// 租户的所有者逐项拒绝（<c>TENANCY_CONFLICT_012</c>），要先转移所有权
/// 移出即解除他在这个租户的角色，归属与直授留着，人不在这一侧就用不上
/// </remarks>
/// <param name="members">成员仓储</param>
/// <param name="tenants">租户仓储（所有者不能移出）</param>
/// <param name="users">用户仓储（拒绝时提示所有者的显示名）</param>
/// <param name="initializers">上层包的扩展点（Access 解除角色）</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantMembersDelete)]
public sealed class RemoveTenantMembers(IRepository<SysTenantMember, Guid> members, IRepository<SysTenant, Guid> tenants, IRepository<SysUser, Guid> users, IEnumerable<ITenantInitializer> initializers) : IOperation<TenantMemberIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenant-members.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(TenantMemberIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (TenantService.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        var found = (await members.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static m => m.Id);
        // 所有者要先转移所有权才能移出
        var tenantIds = found.Values.Select(static m => m.TenantId).Distinct().ToList();
        var owners = (await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => tenantIds.Contains(t.TenantId))), context.CancellationToken).ConfigureAwait(false))
            .Where(static t => t.AdminUserId is not null).ToDictionary(static t => t.TenantId, static t => t.AdminUserId!.Value, StringComparer.Ordinal);
        // 拒绝时要提示所有者是谁，先取他们的显示名
        var ownerIds = found.Values.Where(m => owners.TryGetValue(m.TenantId, out var ownerId) && ownerId == m.UserId).Select(static m => m.UserId).Distinct().ToList();
        var ownerNames = ownerIds.Count == 0
            ? new Dictionary<Guid, string>()
            : (await users.FindManyAsync(ownerIds, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static u => u.Id, static u => u.DisplayName);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 找不到的、是所有者的记为逐项失败，其余照移；写库失败则整批失败
        foreach (var id in request.Ids.Distinct())
        {
            if (!found.TryGetValue(id, out var member))
            {
                failed.Add(new BatchFailure(id, TenancyErrors.MemberNotFound, TenancyMessages.MemberNotFound.L(("id", id))));
                continue;
            }

            if (owners.TryGetValue(member.TenantId, out var ownerId) && ownerId == member.UserId)
            {
                failed.Add(new BatchFailure(id, TenancyErrors.OwnerRemoval, TenancyMessages.OwnerRemoval.L(("user", ownerNames.GetValueOrDefault(member.UserId) ?? member.UserId.ToString("D")), ("tenantId", member.TenantId))));
                continue;
            }

            var removed = await members.RemoveAsync(member, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            // 让上层包解除他在这个租户的角色，以后再被加回来也不带旧角色
            foreach (var initializer in initializers)
            {
                var left = await initializer.RemoveMemberAsync(member.TenantId, member.UserId, context).ConfigureAwait(false);
                if (left.IsFailure)
                {
                    return left.Error!;
                }
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
