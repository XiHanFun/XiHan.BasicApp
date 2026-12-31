// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 中转记录的读写（单例）
/// </summary>
/// <remarks>
/// 每次读写都在独立的工作单元里做完即提交：库事务不拖过对 Telegram 的网络调用
/// 读都走主库：刚写下的记录马上就要按它找
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时钟</param>
public sealed class TelegramRelayRecords(IServiceScopeFactory scopes, TimeProvider clock) : IDisposable
{
    /// <summary>
    /// 一条规则一分钟最多转几条
    /// </summary>
    /// <remarks>
    /// Telegram 限一个群每分钟 20 条，留一半给机器人的其他消息
    /// </remarks>
    public const int MaxAsksPerMinute = 10;

    // 停机太久、错过这么多的就不再提示没等到
    private static readonly TimeSpan _lateNotice = TimeSpan.FromMinutes(10);

    private readonly SemaphoreSlim _asking = new(1, 1);

    /// <summary>
    /// 占一行，准备把一条消息转过去
    /// </summary>
    /// <param name="rule">规则</param>
    /// <param name="update">收到的消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>记录 ID；这条规则一分钟内已经转满为空</returns>
    public async Task<Guid?> AddAskAsync(TelegramRelayRule rule, TelegramUpdate update, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(update);
        // 数完再占行，一次只放一个进来，同时来几条也不会多转
        await _asking.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await StoreScope.InSideAsync<Guid?>(scopes, null, async (services, ct) =>
            {
                var now = clock.GetUtcNow();
                var since = now.AddMinutes(-1);
                var ruleId = rule.Id;
                var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
                var client = unitOfWork.ConnectionFor(typeof(SysTelegramRelayMessage));
                var recent = await client.Queryable<SysTelegramRelayMessage>()
                    .Where(m => m.RuleId == ruleId && m.Direction == TelegramRelayDirection.Ask && m.CreatedAt > since)
                    .CountAsync(ct).ConfigureAwait(false);
                if (recent >= MaxAsksPerMinute)
                {
                    return null;
                }

                var row = new SysTelegramRelayMessage
                {
                    Id = services.GetRequiredService<IIdGenerator<Guid>>().NewId(),
                    RuleId = ruleId,
                    BotId = rule.BotId,
                    Direction = TelegramRelayDirection.Ask,
                    ChatId = update.ChatId,
                    MessageId = update.MessageId,
                    SentChatId = rule.TargetChatId,
                    IsWaiting = true,
                    ExpiresAt = now.AddMinutes(rule.WaitMinutes),
                    UpdateId = update.UpdateId,
                    CreatedAt = now,
                };
                await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
                await client.Insertable(row).ExecuteCommandAsync(ct).ConfigureAwait(false);
                return row.Id;
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _asking.Release();
        }
    }

    /// <summary>
    /// 占一行，准备把一条回复带回来
    /// </summary>
    /// <remarks>
    /// 对应的提问同时改成不再等
    /// </remarks>
    /// <param name="ask">对应的提问</param>
    /// <param name="update">收到的回复</param>
    /// <param name="onlyIfWaiting">只在提问还在等时才算（没引用的回复用）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>记录；提问已经等到别的回复为空</returns>
    public async Task<SysTelegramRelayMessage?> AddAnswerAsync(SysTelegramRelayMessage ask, TelegramUpdate update, bool onlyIfWaiting, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ask);
        ArgumentNullException.ThrowIfNull(update);
        return await StoreScope.InSideAsync(scopes, null, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            var client = unitOfWork.ConnectionFor(typeof(SysTelegramRelayMessage));
            // 条件里带着原状态：两条没引用的回复同时到，只有一条算数
            var ended = await EndWaitingAsync(client, ask.Id, ct).ConfigureAwait(false);
            if (onlyIfWaiting && !ended)
            {
                return null;
            }

            var row = new SysTelegramRelayMessage
            {
                Id = services.GetRequiredService<IIdGenerator<Guid>>().NewId(),
                RuleId = ask.RuleId,
                BotId = ask.BotId,
                Direction = TelegramRelayDirection.Answer,
                ChatId = update.ChatId,
                MessageId = update.MessageId,
                SentChatId = ask.ChatId,
                QuotedMessageId = ask.MessageId,
                UpdateId = update.UpdateId,
                CreatedAt = clock.GetUtcNow(),
            };
            await client.Insertable(row).ExecuteCommandAsync(ct).ConfigureAwait(false);
            return row;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 补上发出的消息 ID
    /// </summary>
    /// <remarks>
    /// 不跟着取消：消息已经发出去了，记录要跟上
    /// </remarks>
    /// <param name="id">记录 ID</param>
    /// <param name="messageId">发出的消息 ID</param>
    /// <returns>写入</returns>
    public Task SentAsync(Guid id, long messageId)
        => WriteAsync((client, ct) => client.Updateable<SysTelegramRelayMessage>()
            .SetColumns(m => new SysTelegramRelayMessage { SentMessageId = messageId })
            .Where(m => m.Id == id)
            .ExecuteCommandAsync(ct), CancellationToken.None);

    /// <summary>
    /// 认领对方对一条回复的修改
    /// </summary>
    /// <param name="id">带回的记录</param>
    /// <param name="updateId">这次修改的 Update ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>更新的一版已经带回过为假</returns>
    public async Task<bool> ClaimRevisionAsync(Guid id, long updateId, CancellationToken cancellationToken)
        => await WriteAsync((client, ct) => client.Updateable<SysTelegramRelayMessage>()
            .SetColumns(m => new SysTelegramRelayMessage { UpdateId = updateId })
            .Where(m => m.Id == id && m.UpdateId < updateId)
            .ExecuteCommandAsync(ct), cancellationToken).ConfigureAwait(false) == 1;

    /// <summary>
    /// 认领一条没等到回复的提问，好去提示
    /// </summary>
    /// <param name="id">提问的记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>刚等到回复、或别的实例已经提示为假</returns>
    public async Task<bool> ClaimExpiredAsync(Guid id, CancellationToken cancellationToken)
        => await WriteAsync(async (client, ct) => await EndWaitingAsync(client, id, ct).ConfigureAwait(false) ? 1 : 0, cancellationToken).ConfigureAwait(false) == 1;

    /// <summary>
    /// 取一条记录
    /// </summary>
    /// <param name="id">记录 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>记录</returns>
    public Task<SysTelegramRelayMessage?> FindAsync(Guid id, CancellationToken cancellationToken)
        => FirstAsync(query => query.Where(m => m.Id == id), cancellationToken);

    /// <summary>
    /// 一条回复带回时的记录
    /// </summary>
    /// <param name="rules">可能带回它的规则</param>
    /// <param name="chatId">回复所在的群</param>
    /// <param name="messageId">回复的消息 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>记录；还没带回过为空</returns>
    public Task<SysTelegramRelayMessage?> AnswerOfAsync(IReadOnlyList<Guid> rules, long chatId, long messageId, CancellationToken cancellationToken)
        => FirstAsync(query => query.Where(m => rules.Contains(m.RuleId) && m.ChatId == chatId && m.MessageId == messageId && m.Direction == TelegramRelayDirection.Answer), cancellationToken);

    /// <summary>
    /// 被引用的那条是哪个提问转过去的
    /// </summary>
    /// <param name="rules">可能的规则</param>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">群</param>
    /// <param name="messageId">被引用的消息 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>提问的记录；不是转过去的，或已经过了等待时间为空</returns>
    public Task<SysTelegramRelayMessage?> AskOfAsync(IReadOnlyList<Guid> rules, Guid botId, long chatId, long messageId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return FirstAsync(query => query.Where(m => m.BotId == botId && m.SentMessageId == messageId && m.SentChatId == chatId && rules.Contains(m.RuleId) && m.Direction == TelegramRelayDirection.Ask && m.ExpiresAt > now), cancellationToken);
    }

    /// <summary>
    /// 最近一条还在等回复的提问
    /// </summary>
    /// <param name="rules">可能的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>提问的记录；没有在等的为空</returns>
    public Task<SysTelegramRelayMessage?> LatestWaitingAsync(IReadOnlyList<Guid> rules, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return FirstAsync(query => query.Where(m => rules.Contains(m.RuleId) && m.IsWaiting && m.SentMessageId.HasValue && m.ExpiresAt > now).OrderBy(m => m.CreatedAt, OrderByType.Desc), cancellationToken);
    }

    /// <summary>
    /// 有没有刚占了行、消息还在发的提问
    /// </summary>
    /// <param name="rules">可能的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有为真</returns>
    public async Task<bool> IsSendingAsync(IReadOnlyList<Guid> rules, CancellationToken cancellationToken)
    {
        // 一分钟还没补上消息 ID 的是没发出去，不用再等
        var since = clock.GetUtcNow().AddMinutes(-1);
        return await FirstAsync(query => query.Where(m => rules.Contains(m.RuleId) && m.Direction == TelegramRelayDirection.Ask && !m.SentMessageId.HasValue && m.CreatedAt > since), cancellationToken).ConfigureAwait(false) is not null;
    }

    /// <summary>
    /// 过了等待时间还没等到回复的提问
    /// </summary>
    /// <param name="rules">要提示的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>提问的记录，一次最多 50 条</returns>
    public async Task<IReadOnlyList<SysTelegramRelayMessage>> ExpiredAsync(IReadOnlyList<Guid> rules, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var since = now - _lateNotice;

        // 最多等一天，更早转过去的不会在这时到期；带上创建时间才用得上索引
        var earliest = since.AddDays(-1);
        return await StoreScope.ReadPrimaryAsync(scopes, (services, ct) => Records(services)
            .Where(m => rules.Contains(m.RuleId) && m.CreatedAt >= earliest && m.IsWaiting && m.ExpiresAt <= now && m.ExpiresAt > since)
            .OrderBy(m => m.CreatedAt).Take(50).ToListAsync(ct), cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose() => _asking.Dispose();

    /// <summary>
    /// 把提问从在等改成不再等
    /// </summary>
    /// <param name="client">数据库连接</param>
    /// <param name="id">提问的记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>改到了为真；本来就不在等为假</returns>
    private static async Task<bool> EndWaitingAsync(ISqlSugarClient client, Guid id, CancellationToken cancellationToken)
        => await client.Updateable<SysTelegramRelayMessage>()
            .SetColumns(m => new SysTelegramRelayMessage { IsWaiting = false })
            .Where(m => m.Id == id && m.IsWaiting)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false) == 1;

    /// <summary>
    /// 中转记录的查询
    /// </summary>
    /// <param name="services">作用域里的服务</param>
    /// <returns>查询</returns>
    private static ISugarQueryable<SysTelegramRelayMessage> Records(IServiceProvider services)
        => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysTelegramRelayMessage)).Queryable<SysTelegramRelayMessage>();

    /// <summary>
    /// 取符合条件的第一条
    /// </summary>
    /// <param name="filter">条件与排序</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>记录；没有为空</returns>
    private async Task<SysTelegramRelayMessage?> FirstAsync(Func<ISugarQueryable<SysTelegramRelayMessage>, ISugarQueryable<SysTelegramRelayMessage>> filter, CancellationToken cancellationToken)
        => (await StoreScope.ReadPrimaryAsync(scopes, (services, ct) => filter(Records(services)).Take(1).ToListAsync(ct), cancellationToken).ConfigureAwait(false)).FirstOrDefault();

    /// <summary>
    /// 在独立事务里改记录
    /// </summary>
    /// <param name="write">怎么改，返回改到的行数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>改到的行数</returns>
    private Task<int> WriteAsync(Func<ISqlSugarClient, CancellationToken, Task<int>> write, CancellationToken cancellationToken)
        => StoreScope.InSideAsync(scopes, null, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            return await write(unitOfWork.ConnectionFor(typeof(SysTelegramRelayMessage)), ct).ConfigureAwait(false);
        }, cancellationToken);
}
