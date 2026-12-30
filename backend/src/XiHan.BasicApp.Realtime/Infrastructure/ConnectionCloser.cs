// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Realtime.Infrastructure;

/// <summary>
/// 本实例的标识（单例，每次启动不同）
/// </summary>
/// <param name="Id">标识</param>
internal sealed record RealtimeNode(string Id)
{
    /// <summary>
    /// 造一个本次启动用的标识
    /// </summary>
    /// <returns>本实例的标识</returns>
    public static RealtimeNode Create() => new(Guid.NewGuid().ToString("N"));
}

/// <summary>
/// 移出与断开连接（单例）
/// </summary>
/// <remarks>
/// 先把连接移出会话组以外的组（之后给用户、给这一侧的推送不再送到它），宽限之后再断开，会话组随断开离开：先发出的 <c>ForceLogout</c> 按会话组送达，见 <see cref="RealtimeGroups.BesidesSession"/>
/// 宽限是因为 <c>ForceLogout</c> 还在连接的发送缓冲里（长轮询要等下一次轮询取走，宽限里由 <see cref="SessionAuthenticationFilter"/> 放行），立即断开会把它丢掉
/// 移出组走 Hub 的组管理，配了 Redis 时经背板对别的实例上的连接同样生效；断开只能断本实例上的连接
/// </remarks>
/// <param name="registry">本实例的连接登记</param>
/// <param name="hubs">Hub 登记表</param>
/// <param name="services">根服务（取 Hub 的发送面）</param>
internal sealed class ConnectionCloser(ConnectionRegistry registry, RealtimeHubCatalog hubs, IServiceProvider services)
{
    /// <summary>
    /// 断开前的宽限
    /// </summary>
    private static readonly TimeSpan _disconnectGrace = TimeSpan.FromSeconds(2);

    /// <summary>
    /// 把一条连接移出若干组
    /// </summary>
    /// <param name="hub">Hub 路径</param>
    /// <param name="connectionId">连接 ID，可以是别的实例上的</param>
    /// <param name="groups">要移出的组</param>
    public async Task RemoveFromGroupsAsync(string hub, string connectionId, IEnumerable<string> groups)
    {
        // 走 Hub 的组管理，接了背板时别的实例上的连接也移得出去
        var context = hubs.ContextOf(hub, services);
        foreach (var group in groups)
        {
            await context.Groups.RemoveFromGroupAsync(connectionId, group, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 移出并断开一批会话在本实例上的连接
    /// </summary>
    /// <param name="sessionIds">要断开的会话</param>
    public async Task CloseLocalAsync(IReadOnlyCollection<Guid> sessionIds)
    {
        var connections = registry.OfSessions(sessionIds);
        // 先移出会话组以外的组，之后的推送就送不到它们了；会话组留着，强制下线通知可能还没处理到
        foreach (var connection in connections)
        {
            await RemoveFromGroupsAsync(connection.Hub, connection.ConnectionId, connection.GroupsBesidesSession).ConfigureAwait(false);
        }

        CloseLater(connections);
    }

    /// <summary>
    /// 让一批连接在宽限之后断开
    /// </summary>
    /// <remarks>
    /// 断开在后台做，调用方不等。已经在等断开的不重新计时，宽限从头一次算起
    /// </remarks>
    /// <param name="connections">要断开的连接</param>
    public static void CloseLater(IReadOnlyList<RealtimeConnection> connections)
    {
        // 会话门禁与吊销都会走到这里，同一条连接只计时一次
        var closing = connections.Where(static c => c.BeginClosing()).ToList();
        if (closing.Count > 0)
        {
            _ = AbortLaterAsync(closing);
        }
    }

    /// <summary>
    /// 等宽限过去再断开一批连接
    /// </summary>
    /// <remarks>
    /// 先发出的强制下线通知可能还在发送缓冲里，马上断开会把它丢掉
    /// </remarks>
    /// <param name="connections">刚记下要断开的连接</param>
    private static async Task AbortLaterAsync(IReadOnlyList<RealtimeConnection> connections)
    {
        await Task.Delay(_disconnectGrace).ConfigureAwait(false);
        foreach (var connection in connections)
        {
            connection.Caller.Abort();
        }
    }
}
