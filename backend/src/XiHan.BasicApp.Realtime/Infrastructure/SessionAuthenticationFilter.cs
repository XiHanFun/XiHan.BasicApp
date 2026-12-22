// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.AspNetCore.Http;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Hosting.AspNetCore.Authentication;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Realtime.Infrastructure;

/// <summary>
/// Hub 认证的会话门禁
/// </summary>
/// <remarks>
/// 认证方案 <c>XiHan</c> 认过令牌之后，按令牌的 <c>sid</c> 经 <see cref="ISessionStatus"/> 核对会话仍有效（Hub 绕过内核管道，HTTP 调用的会话门禁管不到这里）；
/// 没有会话或会话已吊销、过期即认证失败（401），连接建立不起来
/// 长轮询每次取消息都是一个新请求，都要过这里；WebSocket 只在建立时过一次。会话失效后，已经建立的长轮询连接在断开前的宽限里还能来取消息，
/// 不然吊销落在两次轮询之间，先发出的 <c>ForceLogout</c> 就取不到了。放行的只有这一种请求，发消息与新建连接照样拒绝
/// </remarks>
/// <param name="sessions">会话状态</param>
/// <param name="registry">本实例的连接登记</param>
/// <param name="http">取当前请求的方法与查询串</param>
internal sealed class SessionAuthenticationFilter(ISessionStatus sessions, ConnectionRegistry registry, IHttpContextAccessor http) : IInvocationAuthenticationFilter
{
    // Identity 签发的访问令牌声明（方案 5.8）
    private const string SessionClaim = "sid";

    /// <inheritdoc />
    public async ValueTask<Result> AuthenticatedAsync(Principal principal, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (Guid.TryParse(principal.ClaimValues(SessionClaim).FirstOrDefault(), out var sessionId))
        {
            if (await sessions.IsActiveAsync(sessionId, context.CancellationToken).ConfigureAwait(false))
            {
                return Result.Success();
            }

            // 会话刚失效、连接还没断：这次轮询放行，同时开始计时断开，不论失效的原因是什么都不会一直轮询下去
            if (PollingConnectionOf(sessionId) is { } connection)
            {
                ConnectionCloser.CloseLater([connection]);
                return Result.Success();
            }
        }

        return Error.Denied(SecurityErrors.InvalidCredential, SecurityMessages.InvalidToken);
    }

    /// <summary>
    /// 当前请求是在替哪条长轮询连接取消息
    /// </summary>
    /// <param name="sessionId">令牌里的会话</param>
    /// <returns>这个会话登记着的连接；不是轮询请求或标识对不上为空</returns>
    private RealtimeConnection? PollingConnectionOf(Guid sessionId)
    {
        // 轮询是带着标识的 GET，协商与发消息是 POST
        return http.HttpContext?.Request is { } request && HttpMethods.IsGet(request.Method) && request.Query["id"].ToString() is { Length: > 0 } pollId
            ? registry.FindPolling(sessionId, pollId)
            : null;
    }
}
