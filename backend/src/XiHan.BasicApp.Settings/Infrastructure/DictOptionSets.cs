// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Operations.Dicts;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Settings.Infrastructure;

/// <summary>
/// 字典项的读穿缓存（单例）
/// </summary>
/// <remarks>
/// 按（侧、编码）各存这一侧那本字典的项，租户读时先看自己的、再看平台的：平台字典改了只失效平台那一份
/// 停用的字典连项一起存、标上停用，这一侧没有这本字典存空串。放在共享缓存里 10 分钟，字典与字典项写入即失效
/// 下拉选项（<c>dicts.options</c>）与 <see cref="IDictItemReader"/> 都从这里取，选项不带附加值
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂（缓存未命中时用只读工作单元查主库）</param>
public sealed class DictOptionSets(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 一侧一本字典的选项
    /// </summary>
    /// <param name="owner">所属一侧：平台或租户 ID</param>
    /// <param name="code">字典编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这一侧没有这个编码的字典即 <c>null</c></returns>
    public async Task<DictOptionsResponse?> OfAsync(string owner, string code, CancellationToken cancellationToken)
    {
        var items = await ItemsOfAsync(owner, code, cancellationToken).ConfigureAwait(false);
        return items is null
            ? null
            : new DictOptionsResponse(items.Select(static i => new DictOption(i.Code, i.Name, i.ParentCode, i.IsDefault, i.Disabled)).ToList());
    }

    /// <summary>
    /// 一侧一本字典的项
    /// </summary>
    /// <param name="owner">所属一侧：平台或租户 ID</param>
    /// <param name="code">字典编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>停用的字典没有项，为空列表；这一侧没有这个编码的字典即 <c>null</c></returns>
    public async Task<IReadOnlyList<DictItemValue>?> ItemsOfAsync(string owner, string code, CancellationToken cancellationToken)
    {
        var content = await ContentOfAsync(owner, code, cancellationToken).ConfigureAwait(false);
        return content is { Disabled: true } ? [] : content?.Items;
    }

    /// <summary>
    /// 一侧一本字典的状态与项
    /// </summary>
    /// <param name="owner">所属一侧：平台或租户 ID</param>
    /// <param name="code">字典编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>停用的字典也带着项；这一侧没有这个编码的字典即 <c>null</c></returns>
    public async Task<DictContent?> ContentOfAsync(string owner, string code, CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(KeyOf(owner, code), ct => LoadAsync(owner, code, ct), CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        return raw.Length == 0 ? null : JsonSerializer.Deserialize(raw, SettingsJsonContext.Default.DictContent);
    }

    /// <summary>
    /// 一侧一本字典的项失效
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除（<see cref="CacheInvalidation"/>），提交前的旧数据不会被回填进缓存
    /// </remarks>
    /// <param name="owner">所属一侧：平台或租户 ID</param>
    /// <param name="code">字典编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task InvalidateAsync(string owner, string code, CancellationToken cancellationToken)
        => await CacheInvalidation.RemoveAsync(cache, KeyOf(owner, code), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 一侧一本字典的缓存键
    /// </summary>
    /// <param name="owner">所属一侧：平台或租户 ID</param>
    /// <param name="code">字典编码</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(string owner, string code) => new($"settings:dict-contents:{owner}:{code}");

    /// <summary>
    /// 缓存未命中时从主库读字典的项
    /// </summary>
    /// <param name="owner">所属一侧：平台或租户 ID</param>
    /// <param name="code">字典编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>序列化的状态与项；这一侧没有这本字典为空串</returns>
    private async ValueTask<string> LoadAsync(string owner, string code, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var dicts = await services.GetRequiredService<IRepository<SysDict, Guid>>()
                .ListAsync(EntityQuery.All<SysDict>().Where(new Specification<SysDict>(d => d.OwnerTenantId == owner && d.Code == code)).Page(0, 1), ct)
                .ConfigureAwait(false);
            // 没有这本字典记成空串，租户据此接着看平台的
            if (dicts.Count == 0)
            {
                return string.Empty;
            }

            var dict = dicts[0];
            // 按树深度优先排好，上级主键换成编码；停用的项也带上，只标出停用
            var all = await services.GetRequiredService<DictService>().ItemsOfAsync(dict.Id, ct).ConfigureAwait(false);
            var codes = all.ToDictionary(static i => i.Id, static i => i.Code);
            var items = DictService.Flatten(all)
                .Select(entry => new DictItemValue(
                    entry.Item.Code,
                    entry.Item.Name,
                    entry.Item.Value,
                    entry.Item.ParentId is { } parentId && codes.TryGetValue(parentId, out var parentCode) ? parentCode : null,
                    entry.Item.IsDefault,
                    entry.Item.Status != SettingStatus.Active))
                .ToList();
            return JsonSerializer.Serialize(new DictContent(dict.Status != SettingStatus.Active, items), SettingsJsonContext.Default.DictContent);
        }, cancellationToken).ConfigureAwait(false);
}
