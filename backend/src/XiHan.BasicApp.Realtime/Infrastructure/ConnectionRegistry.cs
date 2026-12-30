// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using Microsoft.AspNetCore.SignalR;

namespace XiHan.BasicApp.Realtime.Infrastructure;

/// <summary>
/// 一条实时连接
/// </summary>
/// <remarks>
/// 连接 ID、所在 Hub、访问令牌里的会话与用户、连接时所在的侧，用来断开它的调用方上下文，以及 Hub 自己让它加入的组（如聊天的会话组）
/// </remarks>
/// <param name="ConnectionId">SignalR 连接 ID</param>
/// <param name="Hub">Hub 路径</param>
/// <param name="SessionId">会话（令牌的 <c>sid</c>）</param>
/// <param name="UserId">用户（令牌的 <c>sub</c>）</param>
/// <param name="Side">侧（令牌的 <c>tenant</c>，平台账号为 <c>platform</c>）</param>
/// <param name="Caller">调用方上下文</param>
public sealed record RealtimeConnection(string ConnectionId, string Hub, Guid SessionId, Guid UserId, string Side, HubCallerContext Caller)
{
    private readonly ConcurrentDictionary<string, byte> _groups = new(StringComparer.Ordinal);
    private int _closing;

    /// <summary>
    /// 长轮询取消息时在查询串里带的标识
    /// </summary>
    /// <remarks>
    /// 协商时只发给这个客户端，与对外的连接 ID 不同，不公开以免随记录的文本进日志。别的传输方式建立之后不再来取消息，为空
    /// </remarks>
    internal string? PollId { get; init; }

    /// <summary>
    /// Hub 另外让它加入的组
    /// </summary>
    public IReadOnlyCollection<string> ExtraGroups => [.. _groups.Keys];

    /// <summary>
    /// 会话组以外它所在的组：用户、用户在当前侧、当前侧，再加 Hub 另外加入的组
    /// </summary>
    public IReadOnlyList<string> GroupsBesidesSession => [.. RealtimeGroups.BesidesSession(UserId, Side), .. _groups.Keys];

    /// <summary>
    /// 记下 Hub 另外让它加入的一个组
    /// </summary>
    /// <param name="group">组名</param>
    /// <returns>原来不在这个组里为真</returns>
    internal bool AddGroup(string group) => _groups.TryAdd(group, 0);

    /// <summary>
    /// 去掉 Hub 另外让它加入的一个组
    /// </summary>
    /// <param name="group">组名</param>
    /// <returns>原来在这个组里为真</returns>
    internal bool RemoveGroup(string group) => _groups.TryRemove(group, out _);

    /// <summary>
    /// 记下它要断开了
    /// </summary>
    /// <returns>头一次记下为真，已经在等断开为假</returns>
    internal bool BeginClosing() => Interlocked.Exchange(ref _closing, 1) == 0;
}

/// <summary>
/// 本实例的连接登记（单例）
/// </summary>
/// <remarks>
/// 断开本实例上的连接都查它；在线状态不配 Redis 时直接查它，配了 Redis 时由 <see cref="PresenceBoard"/> 把它写进共享缓存。变化时触发 <see cref="Changed"/>
/// 另按（侧, 用户）记连接数：登记与拿掉时说出这是不是那个人在这一侧的第一条、最后一条连接，上下线的发布据此判断
/// </remarks>
internal sealed class ConnectionRegistry
{
    private readonly ConcurrentDictionary<string, RealtimeConnection> _connections = new(StringComparer.Ordinal);
    private readonly Dictionary<(string Side, Guid UserId), int> _users = [];
    private readonly Lock _gate = new();

    /// <summary>
    /// 登记有变化（连接、断开、加组、退组）
    /// </summary>
    public event Func<CancellationToken, Task>? Changed;

    /// <summary>
    /// 本实例的全部连接
    /// </summary>
    public IReadOnlyList<RealtimeConnection> All => [.. _connections.Values];

    /// <summary>
    /// 登记一条连接
    /// </summary>
    /// <param name="connection">连接</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>它是不是这个用户在这一侧的第一条连接</returns>
    public async Task<bool> AddAsync(RealtimeConnection connection, CancellationToken cancellationToken)
    {
        bool first;
        lock (_gate)
        {
            // 新连接让这个用户在这一侧的连接数加一，加完是 1 就是第一条
            if (_connections.TryAdd(connection.ConnectionId, connection))
            {
                var key = (connection.Side, connection.UserId);
                var count = _users.GetValueOrDefault(key) + 1;
                _users[key] = count;
                first = count == 1;
            }
            else
            {
                // 同一连接 ID 又登记了一次：换成新的，不重复计数
                _connections[connection.ConnectionId] = connection;
                first = false;
            }
        }

        // 放开锁再通知：接了共享缓存时这一步要写缓存
        await NotifyAsync(cancellationToken).ConfigureAwait(false);
        return first;
    }

    /// <summary>
    /// 拿掉一条连接
    /// </summary>
    /// <param name="connectionId">连接 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>它是不是这个用户在这一侧的最后一条连接；没登记过为 <see langword="false"/></returns>
    public async Task<bool> RemoveAsync(string connectionId, CancellationToken cancellationToken)
    {
        bool last;
        lock (_gate)
        {
            // 没登记过的（建立时就被拒了）没有可拿掉的
            if (!_connections.TryRemove(connectionId, out var connection))
            {
                return false;
            }

            // 连接数减一，减到 0 就是最后一条，计数也一并去掉
            var key = (connection.Side, connection.UserId);
            var count = _users.GetValueOrDefault(key) - 1;
            last = count <= 0;
            if (last)
            {
                _users.Remove(key);
            }
            else
            {
                _users[key] = count;
            }
        }

        await NotifyAsync(cancellationToken).ConfigureAwait(false);
        return last;
    }

    /// <summary>
    /// 一批用户里此刻在某一侧有连接登记在本实例上的
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userIds">要查的用户</param>
    /// <returns>其中有连接的用户</returns>
    public HashSet<Guid> OnlineIn(string side, IReadOnlyCollection<Guid> userIds)
    {
        var online = new HashSet<Guid>();
        // 按用户的计数不是并发集合，读也要拿锁
        lock (_gate)
        {
            foreach (var userId in userIds)
            {
                if (_users.ContainsKey((side, userId)))
                {
                    online.Add(userId);
                }
            }
        }

        return online;
    }

    /// <summary>
    /// 记下一条连接另外加入的组并通知
    /// </summary>
    /// <remarks>
    /// 连接没登记或已经在组里就没有变化，不通知
    /// </remarks>
    /// <param name="connectionId">连接 ID</param>
    /// <param name="group">组名</param>
    /// <param name="cancellationToken">取消令牌</param>
    public Task AddGroupAsync(string connectionId, string group, CancellationToken cancellationToken)
        => _connections.TryGetValue(connectionId, out var connection) && connection.AddGroup(group) ? NotifyAsync(cancellationToken) : Task.CompletedTask;

    /// <summary>
    /// 去掉一条连接另外加入的组并通知
    /// </summary>
    /// <remarks>
    /// 连接没登记或本来不在组里就没有变化，不通知
    /// </remarks>
    /// <param name="connectionId">连接 ID</param>
    /// <param name="group">组名</param>
    /// <param name="cancellationToken">取消令牌</param>
    public Task RemoveGroupAsync(string connectionId, string group, CancellationToken cancellationToken)
        => _connections.TryGetValue(connectionId, out var connection) && connection.RemoveGroup(group) ? NotifyAsync(cancellationToken) : Task.CompletedTask;

    /// <summary>
    /// 一批会话在本实例上的连接
    /// </summary>
    /// <param name="sessionIds">会话</param>
    /// <returns>这些会话的连接，没有为空列表</returns>
    public IReadOnlyList<RealtimeConnection> OfSessions(IReadOnlyCollection<Guid> sessionIds)
    {
        var wanted = sessionIds.ToHashSet();
        return [.. _connections.Values.Where(c => wanted.Contains(c.SessionId))];
    }

    /// <summary>
    /// 按长轮询的标识找一个会话在本实例上的连接
    /// </summary>
    /// <param name="sessionId">会话</param>
    /// <param name="pollId">请求带来的标识</param>
    /// <returns>对应的连接；标识不对或不是这个会话的为空</returns>
    public RealtimeConnection? FindPolling(Guid sessionId, string pollId)
        => _connections.Values.FirstOrDefault(c => c.SessionId == sessionId && string.Equals(c.PollId, pollId, StringComparison.Ordinal));

    /// <summary>
    /// 通知登记有变化
    /// </summary>
    /// <remarks>
    /// 配了 Redis 时由在线登记板重写本实例的快照，没有人订阅就什么都不做
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    private Task NotifyAsync(CancellationToken cancellationToken) => Changed?.Invoke(cancellationToken) ?? Task.CompletedTask;
}
