// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 二次验证规则的读取（单例）
/// </summary>
/// <remarks>
/// 全部规则按操作 ID 缓存成一张表（JSON 文本），60 秒，写入后由写入方失效
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂（在独立的只读作用域里读仓储）</param>
public sealed class StepUpRules(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromSeconds(60);

    private static readonly CacheKey _key = new("access:step-up-rules");

    /// <summary>
    /// 操作配置的有效期（秒）
    /// </summary>
    /// <param name="operationId">操作 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>没有规则为 <see langword="null"/></returns>
    public async Task<int?> MaxAgeOfAsync(string operationId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationId);
        var raw = await cache.GetOrCreateAsync(_key, LoadAsync, CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        var rules = JsonSerializer.Deserialize(raw, AccessJsonContext.Default.DictionaryStringInt32) ?? [];
        return rules.TryGetValue(operationId, out var maxAge) ? maxAge : null;
    }

    /// <summary>
    /// 规则有变：失效缓存
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除（<see cref="CacheInvalidation"/>），提交前的旧数据不会被回填进缓存
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task InvalidateAsync(CancellationToken cancellationToken)
        => await CacheInvalidation.RemoveAsync(cache, _key, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 从主库读全部规则
    /// </summary>
    /// <remarks>
    /// 缓存没命中时调用。规则决定要不要重新验证，配了从库也读主库
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作 ID → 有效期（秒）的 JSON 文本</returns>
    private async ValueTask<string> LoadAsync(CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var rows = await services.GetRequiredService<IRepository<SysStepUpRule, Guid>>()
                .ListAllAsync(EntityQuery.All<SysStepUpRule>(), ct)
                .ConfigureAwait(false);
            var rules = rows.ToDictionary(static r => r.OperationId, static r => r.MaxAge, StringComparer.Ordinal);
            return JsonSerializer.Serialize(rules, AccessJsonContext.Default.DictionaryStringInt32);
        }, cancellationToken).ConfigureAwait(false);
}
