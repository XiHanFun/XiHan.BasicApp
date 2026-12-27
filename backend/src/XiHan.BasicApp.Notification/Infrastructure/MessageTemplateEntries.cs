// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 发送时用的模板
/// </summary>
/// <param name="Code">编码</param>
/// <param name="Subject">主题</param>
/// <param name="Content">正文</param>
/// <param name="ContentFormat">正文格式</param>
/// <param name="Language">语言；不分语言的渠道为空串</param>
public sealed record ResolvedTemplate(string Code, string? Subject, string Content, NotificationContentFormat ContentFormat, string Language = "");

/// <summary>
/// 消息模板的读穿缓存（单例）
/// </summary>
/// <remarks>
/// 按（侧、渠道、编码）各存这一侧启用的各语言版本，发送时先看本侧的、再看平台的：平台模板改了只失效平台那一份
/// 放在共享缓存里 10 分钟，模板写入即失效
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂（缓存未命中时用只读工作单元查主库）</param>
public sealed class MessageTemplateEntries(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 一侧启用的模板，各语言一份
    /// </summary>
    /// <remarks>
    /// 不分语言的渠道最多一份
    /// </remarks>
    /// <param name="owner">侧</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">模板编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按排序排好的各语言版本；这一侧没有启用的这个模板为空</returns>
    public async Task<IReadOnlyList<ResolvedTemplate>> OfAsync(string owner, TemplateChannel channel, string code, CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(KeyOf(owner, channel, code), ct => LoadAsync(owner, channel, code, ct), CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        // 这一侧没有的存成空列表，同样进缓存，不必每次发送都查库
        return JsonSerializer.Deserialize(raw, NotificationJsonContext.Default.ListResolvedTemplate) ?? [];
    }

    /// <summary>
    /// 一侧一个模板失效，连同它的各语言版本
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除（<see cref="CacheInvalidation"/>），提交前的旧数据不会被回填进缓存
    /// </remarks>
    /// <param name="owner">侧</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">模板编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task InvalidateAsync(string owner, TemplateChannel channel, string code, CancellationToken cancellationToken)
        => await CacheInvalidation.RemoveAsync(cache, KeyOf(owner, channel, code), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 一侧一个模板的缓存键
    /// </summary>
    /// <param name="owner">侧</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">模板编码</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(string owner, TemplateChannel channel, string code) => new($"notification:template-versions:{owner}:{channel}:{code}");

    /// <summary>
    /// 缓存未命中时从库里取一侧启用的模板
    /// </summary>
    /// <remarks>
    /// 读主库：从库落后时会把旧模板放进缓存，要等过期才更新
    /// </remarks>
    /// <param name="owner">侧</param>
    /// <param name="channel">渠道</param>
    /// <param name="code">模板编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>各语言版本的 JSON</returns>
    private async ValueTask<string> LoadAsync(string owner, TemplateChannel channel, string code, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var rows = await services.GetRequiredService<IRepository<SysMessageTemplate, Guid>>()
                .ListAsync(EntityQuery.All<SysMessageTemplate>().Where(new Specification<SysMessageTemplate>(t => t.OwnerTenantId == owner && t.Channel == channel && t.Code == code && t.IsEnabled)), ct)
                .ConfigureAwait(false);
            var versions = rows.OrderBy(static t => t.Order).ThenBy(static t => t.Language, StringComparer.Ordinal)
                .Select(static t => new ResolvedTemplate(t.Code, t.Subject, t.Content, t.ContentFormat, t.Language))
                .ToList();
            return JsonSerializer.Serialize(versions, NotificationJsonContext.Default.ListResolvedTemplate);
        }, cancellationToken).ConfigureAwait(false);
}
