// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 用户批量操作的共同骨架
/// </summary>
/// <remarks>
/// 一次主键 <c>IN</c> 取回目标行，逐项判租户归属与「不能对自己操作」，剩下的一次写入，逐项结果进 <see cref="BatchResult"/>
/// </remarks>
internal static class UserBatch
{
    /// <summary>
    /// 取回目标用户并逐项校验
    /// </summary>
    /// <param name="users">用户仓储</param>
    /// <param name="ids">要操作的用户 ID，重复的只算一次</param>
    /// <param name="context">调用上下文</param>
    /// <param name="rejectSelf">是否不许对自己操作；为真时自己记为失败</param>
    /// <returns>可操作的用户与已判失败的项</returns>
    public static async Task<(List<SysUser> Targets, List<BatchFailure> Failed)> ResolveAsync(IRepository<SysUser, Guid> users, IReadOnlyList<Guid> ids, InvocationContext context, bool rejectSelf)
    {
        var security = context.GetSecurity();
        var tenantId = security.Tenant?.Id;
        // 外部签发的令牌 sub 不一定是 GUID：解析失败即不是本应用用户，不会与任何目标相等
        var selfId = Guid.TryParse(security.Principal.Id, out var parsed) ? parsed : Guid.Empty;
        var found = (await users.FindManyAsync(ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static u => u.Id);
        var scope = await DataScopeQuery.ResolveAsync(context).ConfigureAwait(false);
        var targets = new List<SysUser>(ids.Count);
        var failed = new List<BatchFailure>();
        foreach (var id in ids.Distinct())
        {
            // 租户只能操作注册在本租户的用户；不存在、别处注册、不在数据范围里的都按不存在记失败
            if (!found.TryGetValue(id, out var user) || (tenantId is not null && !string.Equals(user.HomeTenantId, tenantId, StringComparison.Ordinal)) || !scope.Allows(id))
            {
                failed.Add(new BatchFailure(id, IdentityErrors.UserNotFound, IdentityMessages.UserNotFound.L(("id", id))));
            }
            else if (rejectSelf && id == selfId)
            {
                failed.Add(new BatchFailure(id, IdentityErrors.SelfOperation, IdentityMessages.SelfOperation.L()));
            }
            else
            {
                targets.Add(user);
            }
        }

        return (targets, failed);
    }

    /// <summary>
    /// 把租户的所有者从目标里剔出、记为失败
    /// </summary>
    /// <remarks>
    /// 所有者不能被删除或锁定，要先转移所有权（<see cref="IdentityErrors.TenantOwner"/>）；没有成员关系实现时没有所有者
    /// </remarks>
    /// <param name="targets">目标用户，所有者会从中移除</param>
    /// <param name="failed">已判失败的项，所有者补进来</param>
    /// <param name="memberships">成员关系（Tenancy 实现）</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static async Task ExcludeOwnersAsync(List<SysUser> targets, List<BatchFailure> failed, IEnumerable<ITenantMembershipResolver> memberships, CancellationToken cancellationToken)
    {
        // 一次问清这批人里哪些是某个租户的所有者
        var owners = new HashSet<Guid>();
        foreach (var resolver in memberships)
        {
            owners.UnionWith(await resolver.OwnersAmongAsync(targets.Select(static u => u.Id).ToList(), cancellationToken).ConfigureAwait(false));
        }

        // 边遍历边移除，所以先取成一份列表
        foreach (var owner in targets.Where(u => owners.Contains(u.Id)).ToList())
        {
            targets.Remove(owner);
            failed.Add(new BatchFailure(owner.Id, IdentityErrors.TenantOwner, IdentityMessages.TenantOwner.L()));
        }
    }

    /// <summary>
    /// 把系统内置账号从目标里剔出、记为失败
    /// </summary>
    /// <param name="targets">目标用户，系统内置账号会从中移除</param>
    /// <param name="failed">已判失败的项，系统内置账号补进来</param>
    public static void ExcludeSystemAccounts(List<SysUser> targets, List<BatchFailure> failed)
    {
        // 边遍历边移除，所以先取成一份列表
        foreach (var user in targets.Where(static u => u.IsSystemAccount).ToList())
        {
            targets.Remove(user);
            failed.Add(new BatchFailure(user.Id, IdentityErrors.SystemAccount, IdentityMessages.SystemAccount.L()));
        }
    }

    /// <summary>
    /// 把仓储的逐项结果并进批量结果
    /// </summary>
    /// <param name="targets">写入的用户</param>
    /// <param name="outcomes">仓储的逐项结果，与 <paramref name="targets"/> 等长、同序</param>
    /// <param name="failed">写入之前已判失败的项，写入失败的补进来</param>
    /// <returns>写成功的用户与全部失败的项</returns>
    public static BatchResult Combine(IReadOnlyList<SysUser> targets, IReadOnlyList<Result> outcomes, List<BatchFailure> failed)
    {
        // 结果与用户按位置一一对应
        var succeeded = new List<Guid>(targets.Count);
        for (var i = 0; i < targets.Count; i++)
        {
            if (outcomes[i].IsSuccess)
            {
                succeeded.Add(targets[i].Id);
            }
            else
            {
                failed.Add(BatchFailure.From(targets[i].Id, outcomes[i].Error!));
            }
        }

        return new BatchResult(succeeded, failed);
    }
}
