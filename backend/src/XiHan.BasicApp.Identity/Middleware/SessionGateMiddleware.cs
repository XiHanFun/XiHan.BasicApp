// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Middleware;

/// <summary>
/// 会话门禁中间件：核对令牌的会话仍然有效
/// </summary>
/// <remarks>
/// Authenticate 阶段、排在框架 JWT 认证之后
/// 令牌带 <c>sid</c> 声明时核对会话仍有效，已吊销 / 已过期 / 用户非正常即以 <c>IDENTITY_DENIED_001</c> 拒绝（前端据此登出）
/// 来源地址不在账号的登录 IP 白名单里即以 <c>IDENTITY_DENIED_030</c> 拒绝，只放行 <c>auth.logout</c>
/// 没有 <c>sid</c> 的令牌（非本应用签发）不经门禁，由授权阶段按授予判定
/// 锁定的会话（<c>IDENTITY_DENIED_002</c>）只放行 <c>auth.unlock</c> 与 <c>auth.logout</c>，强制改密锁另放行 <c>profile.change-password</c>（解开它的办法就是改密），强制双因素锁另放行读个人资料与开启双因素那几步；刷新是匿名调用，本来就不经门禁
/// </remarks>
public sealed class SessionGateMiddleware : IPipelineMiddleware
{
    private readonly SessionGate _gate;

    /// <summary>
    /// 构造中间件
    /// </summary>
    /// <param name="gate">会话门禁</param>
    public SessionGateMiddleware(SessionGate gate)
    {
        _gate = gate ?? throw new ArgumentNullException(nameof(gate));
    }

    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        // 令牌带着会话才核对：匿名调用与别处签发的令牌没有会话，直接往下走
        var principal = context.GetSecurity().Principal;
        if (principal.IsAuthenticated && principal.ClaimValues(IdentityClaims.Session).FirstOrDefault() is { } sid && Guid.TryParse(sid, out var sessionId))
        {
            var checkedSession = await _gate.ValidateAsync(sessionId, context).ConfigureAwait(false);
            // 会话失效、地址不在名单里，或锁定着又不是解锁要用的操作，到这里就结束
            if (checkedSession.IsFailure && !AllowedAnyway(checkedSession.Error!, context))
            {
                context.SetOutcome(checkedSession);
                return;
            }
        }

        await nextStep(context).ConfigureAwait(false);
    }

    /// <summary>
    /// 强制双因素锁放行的操作
    /// </summary>
    /// <remarks>
    /// 读个人资料（看哪些联系方式已验证）、绑定认证器、给已验证的联系方式发码与开启
    /// </remarks>
    private static readonly HashSet<string> _enrollmentOperations = new(StringComparer.Ordinal)
    {
        Operations.Profile.GetProfile.Id,
        Operations.Profile.SetupTotp.Id,
        Operations.Profile.SendTwoFactorSetupCode.Id,
        Operations.Profile.EnableTwoFactor.Id,
    };

    /// <summary>
    /// 门禁拒绝了的会话能不能照样调用这个操作
    /// </summary>
    /// <param name="error">门禁返回的错误</param>
    /// <param name="context">调用上下文</param>
    /// <returns>能放行为真</returns>
    private static bool AllowedAnyway(Error error, InvocationContext context)
    {
        // 认不出是哪个操作的不放行
        if (!context.FindOperation().TryGetValue(out var operation))
        {
            return false;
        }

        // 地址不在登录 IP 白名单里：只许注销，人在哪里都能退出
        if (string.Equals(error.Code, IdentityErrors.LoginIpNotAllowed, StringComparison.Ordinal))
        {
            return operation.Id is Operations.Auth.Logout.Id;
        }

        // 不是锁定（已吊销、过期、用户停用）一律不放行
        if (!string.Equals(error.Code, IdentityErrors.SessionLocked, StringComparison.Ordinal))
        {
            return false;
        }

        // 解锁与注销在哪种锁下都放行；改密与开启双因素只在对应的那把锁下放行，它们正是解开这把锁的办法
        return operation.Id is Operations.Auth.Unlock.Id or Operations.Auth.Logout.Id
            || (string.Equals(operation.Id, Operations.Profile.ChangePassword.Id, StringComparison.Ordinal) && SessionGate.IsPasswordChangeLock(error))
            || (_enrollmentOperations.Contains(operation.Id) && SessionGate.IsTwoFactorEnrollmentLock(error));
    }
}
