// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 一个群已生效的绑定（交给处理器的上下文）
/// </summary>
/// <param name="Id">绑定 ID</param>
/// <param name="OwnerTenantId">所属侧（平台为 <c>platform</c>）</param>
/// <param name="OwnerKind">主体类型</param>
/// <param name="OwnerKey">主体键</param>
/// <param name="OwnerName">主体显示名（生成绑定码时的快照）</param>
public sealed record TelegramChatBinding(Guid Id, string OwnerTenantId, string OwnerKind, string OwnerKey, string OwnerName);

/// <summary>
/// 群绑定的读穿缓存（单例）
/// </summary>
/// <remarks>
/// 按机器人与群存已生效的那条（没有存空串），处理每条群消息时读；放在共享缓存里 10 分钟，确认与解绑即失效
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂（缓存未命中时用只读工作单元查主库）</param>
public sealed class TelegramChatBindingCache(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 一个群已生效的绑定
    /// </summary>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">群的 chat ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>绑定；没有为 <see langword="null"/></returns>
    public async Task<TelegramChatBinding?> ActiveOfAsync(Guid botId, long chatId, CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(KeyOf(botId, chatId), ct => LoadAsync(botId, chatId, ct), CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        return raw.Length == 0 ? null : JsonSerializer.Deserialize(raw, NotificationJsonContext.Default.TelegramChatBinding);
    }

    /// <summary>
    /// 一个群的缓存失效
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除（<see cref="CacheInvalidation"/>），提交前的旧数据不会被回填进缓存
    /// </remarks>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">群的 chat ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>失效</returns>
    public async Task InvalidateAsync(Guid botId, long chatId, CancellationToken cancellationToken)
        => await CacheInvalidation.RemoveAsync(cache, KeyOf(botId, chatId), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 一个群的缓存键
    /// </summary>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">群的 chat ID</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(Guid botId, long chatId) => new(string.Create(CultureInfo.InvariantCulture, $"notification:telegram:binding:{botId:N}:{chatId}"));

    /// <summary>
    /// 缓存未命中时从库里取一个群已生效的绑定
    /// </summary>
    /// <remarks>
    /// 读主库：绑定决定这个群能不能用机器人，从库落后会把解绑前的旧数据放进缓存
    /// </remarks>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">群的 chat ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>绑定的 JSON；没有已生效的为空串</returns>
    private async ValueTask<string> LoadAsync(Guid botId, long chatId, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var rows = await services.GetRequiredService<IRepository<SysTelegramChatBinding, Guid>>()
                .ListAsync(EntityQuery.All<SysTelegramChatBinding>().Where(new Specification<SysTelegramChatBinding>(b => b.BotId == botId && b.ChatId == chatId && b.Status == TelegramChatBindingStatus.Active)).Page(0, 1), ct)
                .ConfigureAwait(false);
            return rows.Count == 0
                ? string.Empty
                : JsonSerializer.Serialize(new TelegramChatBinding(rows[0].Id, rows[0].OwnerTenantId, rows[0].OwnerKind, rows[0].OwnerKey, rows[0].OwnerName), NotificationJsonContext.Default.TelegramChatBinding);
        }, cancellationToken).ConfigureAwait(false);
}
