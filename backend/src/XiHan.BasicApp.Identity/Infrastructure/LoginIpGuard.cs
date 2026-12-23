// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 登录 IP 白名单的登录守卫
/// </summary>
/// <remarks>
/// 在密码与双因素都通过之后才核对：先核对名单的话，不知道密码的人也能试出哪些账号设了名单
/// 已有的会话由 <see cref="SessionGate"/> 按每次请求的来源地址核对
/// </remarks>
/// <param name="accounts">账号域服务（取账号安全）</param>
/// <param name="options">身份配置</param>
public sealed class LoginIpGuard(UserAccountService accounts, IdentityOptions options) : ILoginGuard
{
    /// <inheritdoc />
    public async ValueTask<Result> CheckAsync(LoginAttempt attempt, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(attempt);
        ArgumentNullException.ThrowIfNull(context);
        var security = await accounts.SecurityOfAsync(attempt.UserId, context.CancellationToken).ConfigureAwait(false);
        return security.TryGetValue(out var row)
            ? LoginIpAllowListService.Check(LoginIpAllowListService.EffectiveOf(row, options), context)
            : security.Error!;
    }

    /// <inheritdoc />
    public ValueTask RecordFailureAsync(InvocationContext context) => ValueTask.CompletedTask;
}
