// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Users;

/// <summary>
/// 批量停用用户
/// </summary>
/// <remarks>
/// <c>POST /api/users:disable</c>。状态置为 <c>Disabled</c>、吊销全部会话，之后登录给 <c>IDENTITY_DENIED_018</c>；
/// 不能停用自己，租户的所有者要先转移所有权。锁定中的用户停用后也是停用（解锁不再适用，要启用）
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="administration">停用（改状态、下线会话、取消可信设备、通知本人）</param>
/// <param name="memberships">租户成员解析（找出所有者）</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersDisable)]
public sealed class DisableUsers(IRepository<SysUser, Guid> users, UserAdministrationService administration, IEnumerable<ITenantMembershipResolver> memberships) : IOperation<UserIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.disable";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(UserIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 不能停用自己、系统内置账号与租户的所有者，逐项记为失败，其余照常
        var (targets, failed) = await UserBatch.ResolveAsync(users, request.Ids, context, rejectSelf: true).ConfigureAwait(false);
        UserBatch.ExcludeSystemAccounts(targets, failed);
        await UserBatch.ExcludeOwnersAsync(targets, failed, memberships, context.CancellationToken).ConfigureAwait(false);
        if (targets.Count == 0)
        {
            return new BatchResult([], failed);
        }

        // 剩下的停用，某一个写不成只记它失败；会话吊销不掉则整次失败、随事务回滚
        var disabled = await administration.DisableAsync(targets, context).ConfigureAwait(false);
        return disabled.TryGetValue(out var outcomes) ? UserBatch.Combine(targets, outcomes, failed) : disabled.Error!;
    }
}

/// <summary>
/// 批量启用用户
/// </summary>
/// <remarks>
/// <c>POST /api/users:enable</c>。状态由 <c>Disabled</c> 回到 <c>Active</c>；本来就是正常的用户视为已启用、算成功，锁定中的不动（要解锁）
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="clock">时间源（事件的发生时间）</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.UsersDisable)]
public sealed class EnableUsers(IRepository<SysUser, Guid> users, TimeProvider clock) : IOperation<UserIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "users.enable";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(UserIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 按现在的状态分三类：停用的要启用，正常的算已启用，锁定的要走解锁、记为失败
        var (targets, failed) = await UserBatch.ResolveAsync(users, request.Ids, context, rejectSelf: false).ConfigureAwait(false);
        var disabled = targets.Where(static u => u.Status == UserStatus.Disabled).ToList();
        var untouched = targets.Where(static u => u.Status == UserStatus.Active).Select(static u => u.Id).ToList();
        var locked = targets.Where(static u => u.Status == UserStatus.Locked)
            .Select(static u => new BatchFailure(u.Id, IdentityErrors.UserLocked, IdentityMessages.UserLocked.L(("name", u.UserName))))
            .ToList();
        // 停用 → 正常
        foreach (var user in disabled)
        {
            user.ChangeStatus(UserStatus.Active, clock.GetUtcNow());
        }

        // 没有要启用的就不写库，本来就正常的并进成功里
        var outcomes = disabled.Count == 0 ? [] : await users.UpdateRangeAsync(disabled, context.CancellationToken).ConfigureAwait(false);
        var result = UserBatch.Combine(disabled, outcomes, [.. failed, .. locked]);
        return result with { Succeeded = [.. result.Succeeded, .. untouched] };
    }
}
