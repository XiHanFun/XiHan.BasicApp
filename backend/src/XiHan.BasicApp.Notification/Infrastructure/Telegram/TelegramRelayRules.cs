// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 一条启用的中转规则
/// </summary>
/// <param name="Id">规则 ID</param>
/// <param name="BotId">机器人 ID</param>
/// <param name="SourceChatId">来源群</param>
/// <param name="SourceSenders">来源群里听谁的（小写用户名或用户 ID）</param>
/// <param name="Pattern">只转哪些（正则），为空即全转</param>
/// <param name="TargetChatId">目标群</param>
/// <param name="TargetSenders">目标群里等谁回（小写用户名或用户 ID）</param>
/// <param name="Template">发过去的写法</param>
/// <param name="WaitMinutes">等回复的分钟数</param>
/// <param name="NotifyOnTimeout">没等到时是否在来源群里回一句</param>
/// <param name="AcceptUnquoted">没引用的回复是否也算</param>
public sealed record TelegramRelayRule(Guid Id, Guid BotId, long SourceChatId, IReadOnlyList<string> SourceSenders, string? Pattern, long TargetChatId, IReadOnlyList<string> TargetSenders, string Template, int WaitMinutes, bool NotifyOnTimeout, bool AcceptUnquoted)
{
    /// <summary>
    /// 从实体转出
    /// </summary>
    /// <param name="rule">规则</param>
    /// <returns>规则</returns>
    public static TelegramRelayRule From(SysTelegramRelayRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return new(rule.Id, rule.BotId, rule.SourceChatId, TelegramBotService.Split(rule.SourceSenders), rule.Pattern, rule.TargetChatId, TelegramBotService.Split(rule.TargetSenders), rule.Template, rule.WaitMinutes, rule.NotifyOnTimeout, rule.AcceptUnquoted);
    }
}

/// <summary>
/// 启用的中转规则，读穿共享缓存（单例）
/// </summary>
/// <remarks>
/// 处理每条群消息时读；全部规则存成一份，放 10 分钟，增删改即失效
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂（缓存未命中时用只读工作单元查主库）</param>
public sealed class TelegramRelayRules(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly CacheKey _key = new("notification:telegram:relay-rules");
    private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 全部启用的规则
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>规则</returns>
    public async Task<IReadOnlyList<TelegramRelayRule>> EnabledAsync(CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(_key, LoadAsync, CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        return JsonSerializer.Deserialize(raw, NotificationJsonContext.Default.IReadOnlyListTelegramRelayRule) ?? [];
    }

    /// <summary>
    /// 规则改动后让缓存失效
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除，提交前的旧规则不会被回填进缓存
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>失效</returns>
    public async Task InvalidateAsync(CancellationToken cancellationToken)
        => await CacheInvalidation.RemoveAsync(cache, _key, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 缓存未命中时从库里取启用的规则
    /// </summary>
    /// <remarks>
    /// 读主库：从库落后会把刚停用的规则放进缓存
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>规则的 JSON</returns>
    private async ValueTask<string> LoadAsync(CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var rows = await services.GetRequiredService<IRepository<SysTelegramRelayRule, Guid>>().ListAllAsync(static r => r.IsEnabled, ct).ConfigureAwait(false);
            return JsonSerializer.Serialize(rows.Select(TelegramRelayRule.From).ToList(), NotificationJsonContext.Default.IReadOnlyListTelegramRelayRule);
        }, cancellationToken).ConfigureAwait(false);
}
