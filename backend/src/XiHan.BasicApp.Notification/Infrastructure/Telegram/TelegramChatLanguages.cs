// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 会话的语言，读穿共享缓存（单例）
/// </summary>
/// <remarks>
/// 按机器人与会话存一种语言（没设过存空串），放 10 分钟，改动即失效
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂（未命中时查主库，写在独立的工作单元里）</param>
public sealed class TelegramChatLanguages(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 一个会话设过的语言
    /// </summary>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">会话</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>语言；没设过为 <see langword="null"/></returns>
    public async Task<string?> OfAsync(Guid botId, long chatId, CancellationToken cancellationToken)
    {
        var language = await cache.GetOrCreateAsync(KeyOf(botId, chatId), ct => LoadAsync(botId, chatId, ct), CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        return language.Length == 0 ? null : language;
    }

    /// <summary>
    /// 设一个会话的语言
    /// </summary>
    /// <remarks>
    /// 在独立的工作单元里写完即提交，之后才回复：库事务不拖过对 Telegram 的网络调用
    /// </remarks>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">会话</param>
    /// <param name="language">语言；<see langword="null"/> 即清除，回到机器人的缺省语言</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result> SetAsync(Guid botId, long chatId, string? language, CancellationToken cancellationToken)
    {
        var written = await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var chats = services.GetRequiredService<IRepository<SysTelegramChat, Guid>>();
            var rows = await chats.ListAsync(EntityQuery.All<SysTelegramChat>().Where(new Specification<SysTelegramChat>(c => c.BotId == botId && c.ChatId == chatId)).Page(0, 1), ct).ConfigureAwait(false);
            // 清除：有这一行就删掉，没有就已经是缺省语言
            if (language is null)
            {
                return rows.Count == 0 ? Result.Success() : await chats.RemoveAsync(rows[0], ct).ConfigureAwait(false);
            }

            // 头一次设语言，新建这一行
            if (rows.Count == 0)
            {
                var added = await chats.AddAsync(new SysTelegramChat { Id = services.GetRequiredService<IIdGenerator<Guid>>().NewId(), BotId = botId, ChatId = chatId, Language = language }, ct).ConfigureAwait(false);
                return added.IsFailure ? added.Error! : Result.Success();
            }

            rows[0].Language = language;
            return await chats.UpdateAsync(rows[0], ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
        if (written.IsSuccess)
        {
            await CacheInvalidation.RemoveAsync(cache, KeyOf(botId, chatId), cancellationToken).ConfigureAwait(false);
        }

        return written;
    }

    /// <summary>
    /// 一个会话的缓存键
    /// </summary>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">会话</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(Guid botId, long chatId) => new(string.Create(CultureInfo.InvariantCulture, $"notification:telegram:language:{botId:N}:{chatId}"));

    /// <summary>
    /// 缓存未命中时从库里取一个会话的语言
    /// </summary>
    /// <remarks>
    /// 读主库：从库落后会把改之前的语言放进缓存
    /// </remarks>
    /// <param name="botId">机器人 ID</param>
    /// <param name="chatId">会话</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>语言；没设过为空串</returns>
    private async ValueTask<string> LoadAsync(Guid botId, long chatId, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var rows = await services.GetRequiredService<IRepository<SysTelegramChat, Guid>>()
                .ListAsync(EntityQuery.All<SysTelegramChat>().Where(new Specification<SysTelegramChat>(c => c.BotId == botId && c.ChatId == chatId)).Page(0, 1), ct)
                .ConfigureAwait(false);
            return rows.Count == 0 ? string.Empty : rows[0].Language;
        }, cancellationToken).ConfigureAwait(false);
}
