// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 替别人管理账号
/// </summary>
/// <remarks>
/// 建账号、重置密码、重置双因素与停用的规则集中在这里：用户管理与主账号管理子账号都经它，规则只有一份
/// 只管怎么做，不管能不能动这个人：目标的归属、数据范围与系统内置账号由调用方先核对
/// </remarks>
/// <param name="users">用户仓储（默认连接）</param>
/// <param name="securities">账号安全仓储</param>
/// <param name="accounts">账号域服务</param>
/// <param name="devices">登录过的设备与可信设备</param>
/// <param name="notices">发给本人的安全通知</param>
/// <param name="quotas">租户配额（租户一侧建用户占一个席位；没装 Tenancy 即不限）</param>
/// <param name="clock">时间源（事件的发生时间）</param>
public sealed class UserAdministrationService(IRepository<SysUser, Guid> users, IRepository<SysUserSecurity, Guid> securities, UserAccountService accounts, UserDevices devices, SecurityNotices notices, IEnumerable<ITenantQuota> quotas, TimeProvider clock)
{
    /// <summary>
    /// 建一个账号
    /// </summary>
    /// <remarks>
    /// 登录名已被占用、席位用完或密码不合策略都是失败，已写入的随调用的工作单元回滚
    /// </remarks>
    /// <param name="user">填好资料的新用户（登录名与注册地已规整）</param>
    /// <param name="password">初始密码；不给则账号在重置密码前不能登录</param>
    /// <param name="context">调用上下文</param>
    /// <returns>新账号的安全行</returns>
    public async Task<Result<SysUserSecurity>> CreateAsync(SysUser user, string? password, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(context);
        if ((await accounts.FindByNameAsync(user.HomeTenantId, user.UserName, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.Conflict(IdentityErrors.UserNameTaken, IdentityMessages.UserNameTaken, MessageArguments.Of(("userName", user.UserName), ("tenant", user.HomeTenantId)));
        }

        user.RecordCreated(clock.GetUtcNow());

        // 席位配额：只约束租户主体的调用，平台代租户建用户不受限
        foreach (var quota in quotas)
        {
            var seat = await quota.EnsureSeatsAsync(context, user.HomeTenantId, 1).ConfigureAwait(false);
            if (seat.IsFailure)
            {
                return seat.Error!;
            }
        }

        // 仓储返回 Result 而不是抛异常：失败直接作为操作结果，工作单元回滚全部写入
        var added = await users.AddAsync(user, context.CancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        if (password is { Length: > 0 })
        {
            // 密码由别人定的：记下来，系统参数 identity.password 打开时登录要先改
            var set = await accounts.SetPasswordAsync(security, password, mustChange: true, context).ConfigureAwait(false);
            if (set.IsFailure)
            {
                return set.Error!;
            }
        }

        return security;
    }

    /// <summary>
    /// 给别人重置密码
    /// </summary>
    /// <remarks>
    /// 设新密码、记下密码由他人设置，吊销这个用户的全部会话并通知本人
    /// </remarks>
    /// <param name="user">目标用户</param>
    /// <param name="newPassword">新密码</param>
    /// <param name="context">调用上下文</param>
    /// <returns>密码不合策略或写入失败为失败</returns>
    public async Task<Result> ResetPasswordAsync(SysUser user, string newPassword, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(context);
        var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
        if (!securityResult.TryGetValue(out var security))
        {
            return securityResult.Error!;
        }

        // 同本人改密一样过密码策略与历史比对，并标记密码由他人设置，登录时要不要逼他改密看系统参数
        var set = await accounts.SetPasswordAsync(security, newPassword, mustChange: true, context).ConfigureAwait(false);
        if (set.IsFailure)
        {
            return set;
        }

        // 已登录着的会话全部下线，要用新密码重新登录
        var revoked = await accounts.RevokeSessionsAsync(user.Id, "password-reset", context.CancellationToken).ConfigureAwait(false);
        if (revoked.IsFailure)
        {
            return revoked;
        }

        // 提醒本人密码被重置了
        await notices.AdminActionAsync(user, AdminAction.PasswordReset, context).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 给一批用户重置双因素
    /// </summary>
    /// <remarks>
    /// 清掉全部方式、认证器密钥与恢复码并换安全戳，吊销他们的会话、通知本人，每人记一条 <see cref="LoginEvent.TwoFactorReset"/> 登录日志
    /// </remarks>
    /// <param name="targets">目标用户</param>
    /// <param name="context">调用上下文</param>
    /// <returns>逐项结果，与 <paramref name="targets"/> 等长、同序；吊销会话失败时整体失败，前面的随事务回滚</returns>
    public async Task<Result<IReadOnlyList<Result>>> ResetTwoFactorAsync(IReadOnlyList<SysUser> targets, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(context);
        var outcomes = new List<Result>(targets.Count);
        foreach (var user in targets)
        {
            var securityResult = await accounts.SecurityOfAsync(user.Id, context.CancellationToken).ConfigureAwait(false);
            if (!securityResult.TryGetValue(out var security))
            {
                outcomes.Add(securityResult.Error!);
                continue;
            }

            // 清掉全部方式、认证器密钥与恢复码，并换安全戳，凭旧戳签发的会话与可信设备随之失效
            security.TwoFactorEnabled = false;
            security.TwoFactorMethods = TwoFactorMethods.None;
            security.TwoFactorSecret = null;
            security.TwoFactorLastStep = null;
            RecoveryCodes.Clear(security);
            security.SecurityStamp = UserAccountService.NewStamp();
            var updated = await securities.UpdateAsync(security, context.CancellationToken).ConfigureAwait(false);
            outcomes.Add(updated);
            if (updated.IsFailure)
            {
                continue;
            }

            // 吊销失败不归到单条：整次调用失败，前面的随事务回滚
            var revoked = await accounts.RevokeSessionsAsync(user.Id, "two-factor-reset", context.CancellationToken).ConfigureAwait(false);
            if (revoked.IsFailure)
            {
                return revoked.Error!;
            }

            // 提醒本人，并在账号注册地那一侧记一条登录日志
            await notices.AdminActionAsync(user, AdminAction.TwoFactorReset, context).ConfigureAwait(false);
            context.AddAuditLog(new LoginLogEntry(LoginEvent.TwoFactorReset) { TenantId = user.HomeTenantId, AccountTenantId = user.HomeTenantId, UserId = user.Id, UserName = user.UserName });
        }

        return outcomes;
    }

    /// <summary>
    /// 停用一批用户
    /// </summary>
    /// <remarks>
    /// 状态改为停用、吊销全部会话、取消可信设备并通知本人
    /// </remarks>
    /// <param name="targets">目标用户</param>
    /// <param name="context">调用上下文</param>
    /// <returns>逐项结果，与 <paramref name="targets"/> 等长、同序；吊销会话或取消可信设备失败时整体失败，随事务回滚</returns>
    public async Task<Result<IReadOnlyList<Result>>> DisableAsync(IReadOnlyList<SysUser> targets, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(context);
        // 状态改为停用，并下线全部会话。吊销失败不归到单条：整次调用失败，随事务回滚
        foreach (var user in targets)
        {
            user.ChangeStatus(UserStatus.Disabled, clock.GetUtcNow());
            var revoked = await accounts.RevokeSessionsAsync(user.Id, "disabled", context.CancellationToken).ConfigureAwait(false);
            if (revoked.IsFailure)
            {
                return revoked.Error!;
            }
        }

        // 写入停用状态，写成了的再取消可信设备、提醒本人
        var outcomes = await users.UpdateRangeAsync(targets, context.CancellationToken).ConfigureAwait(false);
        for (var i = 0; i < targets.Count; i++)
        {
            if (outcomes[i].IsFailure)
            {
                continue;
            }

            // 可信设备显式取消：账号恢复后也要重新过第二步
            var untrusted = await devices.UntrustAsync(targets[i].Id, null, context.CancellationToken).ConfigureAwait(false);
            if (untrusted.IsFailure)
            {
                return untrusted.Error!;
            }

            await notices.AdminActionAsync(targets[i], AdminAction.Disabled, context).ConfigureAwait(false);
        }

        return Result.Success(outcomes);
    }
}
