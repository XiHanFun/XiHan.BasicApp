// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 批量锁定用户
/// </summary>
/// <remarks>
/// <c>POST /api/users:lock</c>。状态置为 <c>Locked</c>、吊销全部会话；不能锁自己，租户的所有者要先转移所有权
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="memberships">成员关系（Tenancy 实现：租户的所有者逐项拒绝）</param>
/// <param name="clock">时间源（事件的发生时间）</param>
/// <param name="devices">登录过的设备与可信设备</param>
/// <param name="notices">发给本人的安全通知</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersLock)]
public sealed class LockUsers(IRepository<SysUser, Guid> users, UserAccountService accounts, IEnumerable<ITenantMembershipResolver> memberships, TimeProvider clock, UserDevices devices, SecurityNotices notices) : IOperation<UserIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.lock";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(UserIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var (targets, failed) = await UserBatch.ResolveAsync(users, request.Ids, context, rejectSelf: true).ConfigureAwait(false);
        UserBatch.ExcludeSystemAccounts(targets, failed);
        await UserBatch.ExcludeOwnersAsync(targets, failed, memberships, context.CancellationToken).ConfigureAwait(false);
        if (targets.Count == 0)
        {
            return new BatchResult([], failed);
        }

        foreach (var user in targets)
        {
            user.ChangeStatus(UserStatus.Locked, clock.GetUtcNow());
            var revoked = await accounts.RevokeSessionsAsync(user.Id, "locked", context.CancellationToken).ConfigureAwait(false);
            if (revoked.IsFailure)
            {
                return revoked.Error!;
            }
        }

        var outcomes = await users.UpdateRangeAsync(targets, context.CancellationToken).ConfigureAwait(false);
        var result = UserBatch.Combine(targets, outcomes, failed);
        foreach (var user in targets.Where(u => result.Succeeded.Contains(u.Id)))
        {
            // 可信设备显式取消：账号恢复后也要重新过第二步
            var untrusted = await devices.UntrustAsync(user.Id, null, context.CancellationToken).ConfigureAwait(false);
            if (untrusted.IsFailure)
            {
                return untrusted.Error!;
            }

            await notices.AdminActionAsync(user, AdminAction.Locked, context).ConfigureAwait(false);
        }

        return result;
    }
}
