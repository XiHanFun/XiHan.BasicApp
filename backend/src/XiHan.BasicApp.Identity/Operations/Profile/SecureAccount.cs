// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Profile;

/// <summary>
/// 「不是我」的处置结果
/// </summary>
/// <param name="SessionsRevoked">下线了几个会话</param>
/// <param name="DevicesUntrusted">取消了几台设备的信任</param>
public sealed record SecureAccountResponse(int SessionsRevoked, int DevicesUntrusted);

/// <summary>
/// 「不是我」：下线其他设备并取消全部可信设备
/// </summary>
/// <remarks>
/// <c>POST /api/profile:secure-account</c>。安全提醒的「不是我」链接打开个人中心后由本人确认调用：除当前会话外本人的全部有效会话（连同本人发起、还没结束的模仿会话）下线，
/// 全部可信设备（含这一台）取消信任，下次登录都要过第二步。之后应立即改密。模仿会话不能做
/// </remarks>
/// <param name="users">用户仓储</param>
/// <param name="accounts">账号域服务（吊销与推送）</param>
/// <param name="sessions">会话仓储</param>
/// <param name="devices">登录过的设备与可信设备</param>
/// <param name="clock">时钟</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class SecureAccount(IRepository<SysUser, Guid> users, UserAccountService accounts, IRepository<SysUserSession, Guid> sessions, UserDevices devices, TimeProvider clock) : IOperation<ProfileRequest, SecureAccountResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "profile.secure-account";

    /// <summary>
    /// 吊销会话时记的原因
    /// </summary>
    public const string RevokeReason = "not-me";

    /// <inheritdoc />
    public async ValueTask<Result<SecureAccountResponse>> HandleAsync(ProfileRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 认出本人；模仿者不能替别人处置
        var subject = await ProfileSubject.ResolveAsync(users, accounts, context, rejectImpersonation: true).ConfigureAwait(false);
        if (!subject.TryGetValue(out var found))
        {
            return subject.Error!;
        }

        // 除当前会话外全部下线，连同本人发起、还没结束的模仿会话
        var current = SessionQueries.CurrentSessionOf(context);
        var rows = await MySessions.ActiveAsync(sessions, clock, found.User.Id, context).ConfigureAwait(false);
        var started = await MySessions.ImpersonatingAsync(sessions, clock, found.User.Id, context.CancellationToken).ConfigureAwait(false);
        var targets = rows.Concat(started).Where(s => s.Id != current).DistinctBy(static s => s.Id).ToList();
        // 没有别的会话时跳过，可信设备照样要取消
        if (targets.Count > 0)
        {
            var revoked = await accounts.RevokeAsync(targets, RevokeReason, null, context.CancellationToken).ConfigureAwait(false);
            if (revoked.IsFailure)
            {
                return revoked.Error!;
            }
        }

        // 取消全部可信设备（含这一台），之后在哪台设备登录都要过第二步
        var untrusted = await devices.UntrustAsync(found.User.Id, null, context.CancellationToken).ConfigureAwait(false);
        return untrusted.TryGetValue(out var done) ? new SecureAccountResponse(targets.Count, done.Count) : untrusted.Error!;
    }
}
