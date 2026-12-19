// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Realtime.Handlers;
using XiHan.Framework.Messaging.Abstractions.Envelopes;
using XiHan.Framework.Messaging.Abstractions.Publishing;

namespace XiHan.BasicApp.Realtime.Infrastructure;

/// <summary>
/// 发布用户的上线与离线（单例）
/// </summary>
/// <remarks>
/// 用户在某一侧的第一条连接到了、最后一条连接断了，各发一条 <see cref="Topics.RealtimePresenceChanged"/>（信封带侧），订阅的包据此把在线状态推给相关的人
/// 离线留一段宽限（<see cref="RealtimePresenceOptions.OfflineGrace"/>）：宽限之内又连上的（刷新页面、断线重连）不发离线，别人看到的不闪
/// 回来的那一下照发一条：没有连接的这段空档里读状态的人读到的是离线，靠它纠正；一直显示在线的人收到的还是在线
/// 只看本实例的连接：同一个人还连着别的实例时这里照样发，消息不带「上线还是离线」、订阅方读当时的状态，多发一条也不会让状态出错
/// 发布尽力而为：失败只记日志，各处读到的在线状态以 <see cref="IRealtimePresence"/> 为准；停机时还在宽限里的离线不再发
/// </remarks>
/// <param name="options">发布参数</param>
/// <param name="node">本实例的标识</param>
/// <param name="scopes">服务作用域工厂（取发布者）</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
internal sealed partial class PresenceAnnouncer(RealtimePresenceOptions options, RealtimeNode node, IServiceScopeFactory scopes, TimeProvider clock, ILogger<PresenceAnnouncer> logger)
{
    // 还在宽限里的离线：值是那一次离开的票号，回来即拿掉（那一次的离线不再发），宽限到了还在且票号没变才发
    private readonly ConcurrentDictionary<(string Side, Guid UserId), long> _leaving = new();
    private long _tickets;

    /// <summary>
    /// 用户在这一侧的第一条连接到了
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">用户</param>
    public Task ArrivedAsync(string side, Guid userId)
    {
        // 还在宽限里的那次离开作废，上线照发
        _leaving.TryRemove((side, userId), out _);
        return PublishAsync(side, userId);
    }

    /// <summary>
    /// 用户在这一侧的最后一条连接断了
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">用户</param>
    public void Left(string side, Guid userId)
    {
        // 每次离开领一个新票号：宽限里回来又走的，前一次的票号就对不上了
        var ticket = Interlocked.Increment(ref _tickets);
        _leaving[(side, userId)] = ticket;
        _ = ConfirmAsync(side, userId, ticket);
    }

    /// <summary>
    /// 宽限过后还没回来就发布离线
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">用户</param>
    /// <param name="ticket">这一次离开的票号</param>
    private async Task ConfirmAsync(string side, Guid userId, long ticket)
    {
        await Task.Delay(options.OfflineGrace, clock).ConfigureAwait(false);
        // 票号还在且没变，说明宽限里没有回来过
        if (_leaving.TryRemove(new KeyValuePair<(string Side, Guid UserId), long>((side, userId), ticket)))
        {
            await PublishAsync(side, userId).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 发布一个用户在某一侧的在线状态变了
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="userId">用户</param>
    private async Task PublishAsync(string side, Guid userId)
    {
        try
        {
            var envelope = new MessageEnvelope
            {
                Id = Guid.NewGuid().ToString("N"),
                Source = DisconnectHandler.SourceOf(node),
                Type = Topics.RealtimePresenceChanged,
                Data = JsonSerializer.SerializeToUtf8Bytes(new PresenceChanged(userId), RealtimeJsonContext.Default.PresenceChanged),
            };
            // 租户一侧在信封上带租户，平台一侧不带
            if (!string.Equals(side, TenantIds.Platform, StringComparison.Ordinal))
            {
                envelope = envelope.WithExtension(EnvelopeExtensions.Tenant, side);
            }

            await using var scope = scopes.CreateAsyncScope();
            var published = await scope.ServiceProvider.GetRequiredService<IMessagePublisher>().PublishAsync(Topics.RealtimePresenceChanged, envelope, CancellationToken.None).ConfigureAwait(false);
            if (published.IsFailure)
            {
                LogPublishFailed(logger, published.Error!.Code, null);
            }
        }
#pragma warning disable CA1031 // 上下线的发布尽力而为：它跑在连接的建立与断开上，失败不能连累连接本身
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogPublishFailed(logger, exception.GetType().Name, exception);
        }
    }

    /// <summary>
    /// 记下上线或离线没发布出去
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="reason">错误码，或异常的类型名</param>
    /// <param name="exception">抛出的异常，发布返回失败时为空</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Publishing the realtime presence change failed ({Reason}); readers still get the current presence.")]
    private static partial void LogPublishFailed(ILogger logger, string reason, Exception? exception);
}
