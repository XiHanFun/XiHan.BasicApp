// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using System.Text.Json;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Maintenance.Operations.Jobs;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Serialization;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Maintenance.Operations.Caches;

/// <summary>
/// 列出开放的缓存键命名空间
/// </summary>
/// <remarks>
/// <c>GET /api/caches:namespaces</c>（平台侧）。只有各包登记过的命名空间（<see cref="CacheNamespace"/>），框架自己的键不开放
/// </remarks>
/// <param name="namespaces">各包登记的命名空间</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = MaintenancePermissions.CachesRead)]
public sealed class ListCacheNamespaces(IEnumerable<CacheNamespace> namespaces) : IOperation<CacheNamespacesRequest, CacheNamespacesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "caches.namespaces";

    /// <inheritdoc />
    public ValueTask<Result<CacheNamespacesResponse>> HandleAsync(CacheNamespacesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (JobViews.RequirePlatform(context) is { } denied)
        {
            return ValueTask.FromResult(Result.Failure<CacheNamespacesResponse>(denied));
        }

        // 只列各包登记过的，按前缀排
        var items = namespaces.OrderBy(static n => n.Prefix, StringComparer.Ordinal).Select(static n => new CacheNamespaceResponse(n.Package, n.Prefix, n.Values)).ToList();
        return ValueTask.FromResult(Result.Success(new CacheNamespacesResponse(items)));
    }
}

/// <summary>
/// 按前缀分页列出缓存键
/// </summary>
/// <remarks>
/// <c>GET /api/caches:keys</c>（平台侧）。前缀须落在开放的命名空间里；两层合起来列：先对象缓存、再字节存储，对象缓存列完而本页没满时接着从字节存储取，每个键标出所在的层
/// 按续页标记往下翻（标记里带着所在的层，认不出即 <c>MAINTENANCE_VALIDATION_006</c>；Redis 是 SCAN 游标，同一个键可能出现在两页，同一页内去重）
/// 本页没满且还有续页时在操作里接着列，攒满、列完或往返 100 次才返回（Redis 的 SCAN 一次可能一个都没有，直接返回的话第一页常是空的）
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="namespaces">各包登记的命名空间</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = MaintenancePermissions.CachesRead)]
public sealed class ListCacheKeys(ISharedCache cache, IEnumerable<CacheNamespace> namespaces) : IOperation<CacheKeysRequest, CacheKeysResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "caches.keys";

    private const string ObjectCursor = "o:";
    private const string StoreCursor = "s:";

    /// <inheritdoc />
    public async ValueTask<Result<CacheKeysResponse>> HandleAsync(CacheKeysRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var checkedScope = CacheAccess.Check(context, cache, namespaces, request.Prefix);
        if (!checkedScope.TryGetValue(out var scope))
        {
            return checkedScope.Error!;
        }

        // 没带续页标记从头列；带了就看开头是哪一层的标记，从那一层接着列，认不出的报错
        CacheLayer layer;
        string? cursor;
        if (request.Continuation is not { } continuation)
        {
            layer = scope.Objects is null ? CacheLayer.Store : CacheLayer.Objects;
            cursor = null;
        }
        else if (continuation.StartsWith(ObjectCursor, StringComparison.Ordinal) && scope.Objects is not null)
        {
            layer = CacheLayer.Objects;
            cursor = continuation[ObjectCursor.Length..];
        }
        else if (continuation.StartsWith(StoreCursor, StringComparison.Ordinal) && scope.Store is not null)
        {
            layer = CacheLayer.Store;

            // 对象缓存列完时给的是只有层的标记：字节存储从头列
            cursor = continuation.Length == StoreCursor.Length ? null : continuation[StoreCursor.Length..];
        }
        else
        {
            return Error.Validation(MaintenanceErrors.CacheContinuationInvalid, MaintenanceMessages.CacheContinuationInvalid);
        }

        var page = new PageFill(request.Prefix, request.Limit);
        // 先列对象缓存，它列完而本页没满，再接着列字节存储
        if (layer == CacheLayer.Objects)
        {
            var objects = await page.FillAsync(scope.Objects!.ListKeysAsync, CacheLayer.Objects, cursor, context.CancellationToken).ConfigureAwait(false);
            if (objects.IsFailure)
            {
                return objects.Error!;
            }

            if (page.Continuation is { } next)
            {
                return page.Response(ObjectCursor + next);
            }

            if (scope.Store is null)
            {
                return page.Response(null);
            }

            // 攒满了，或往返次数用完：字节存储留给下一页从头列
            if (!page.CanContinue)
            {
                return page.Response(StoreCursor);
            }

            cursor = null;
        }

        var store = await page.FillAsync(scope.Store!.ListKeysAsync, CacheLayer.Store, cursor, context.CancellationToken).ConfigureAwait(false);
        if (store.IsFailure)
        {
            return store.Error!;
        }

        return page.Response(page.Continuation is { } more ? StoreCursor + more : null);
    }

    /// <summary>
    /// 攒一页缓存键
    /// </summary>
    /// <remarks>
    /// Redis 的列键是 SCAN：每次只扫一段、页大小只是提示值，前缀稀疏时一次可能一个都没有。本页没满且这一层还有续页就接着列，
    /// 提示值取还差的个数、扫空一段就加倍（上限 <see cref="CacheKeyQuery.MaxPageSize"/>），直到攒满、列完或往返次数到 <see cref="MaxRounds"/>
    /// （到了仍没满就带着续页标记返回，标记的写法不变）；进程内的存储一次就按页大小给满
    /// 同一批不拆开，所以 Redis 下一页仍可能比请求的多几个；同一页内按键与层去重。列键失败（如每页上限越界 <c>CACHING_VALIDATION_003</c>）原样返回，已攒的不作数
    /// </remarks>
    /// <param name="prefix">前缀</param>
    /// <param name="limit">本页要几个键</param>
    private sealed class PageFill(string prefix, int limit)
    {
        /// <summary>
        /// 一页最多向缓存发起的列键次数
        /// </summary>
        public const int MaxRounds = 100;

        private readonly List<CacheKeyItem> _items = [];
        private readonly HashSet<CacheKeyItem> _seen = [];
        private int _rounds;

        /// <summary>
        /// 本页是否已经攒满
        /// </summary>
        public bool IsFull => _items.Count >= limit;

        /// <summary>
        /// 本页是否还能接着列
        /// </summary>
        /// <remarks>
        /// 没攒满且往返次数没用完
        /// </remarks>
        public bool CanContinue => !IsFull && _rounds < MaxRounds;

        /// <summary>
        /// 刚列过的那一层的续页游标
        /// </summary>
        /// <remarks>
        /// 由 <see cref="FillAsync"/> 设置；这一层列完为空
        /// </remarks>
        public string? Continuation { get; private set; }

        /// <summary>
        /// 从一层里接着列，这一层的续页游标记到 <see cref="Continuation"/>
        /// </summary>
        /// <param name="list">这一层的列键方法</param>
        /// <param name="layer">所在的层</param>
        /// <param name="cursor">这一层的游标，从头列为空</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>成功；列键失败时为那次的错误</returns>
        public async ValueTask<Result> FillAsync(Func<CacheKeyQuery, CancellationToken, ValueTask<Result<CacheKeyPage>>> list, CacheLayer layer, string? cursor, CancellationToken cancellationToken)
        {
            var hint = 0;
            Continuation = cursor;
            while (CanContinue)
            {
                _rounds++;
                hint = Math.Max(limit - _items.Count, hint);
                var listed = await list(new CacheKeyQuery { Prefix = prefix, PageSize = hint, ContinuationToken = Continuation }, cancellationToken).ConfigureAwait(false);
                if (!listed.TryGetValue(out var page))
                {
                    return Result.Failure(listed.Error!);
                }

                var added = 0;
                foreach (var key in page.Items)
                {
                    var item = new CacheKeyItem(key.Value, layer);
                    if (_seen.Add(item))
                    {
                        _items.Add(item);
                        added++;
                    }
                }

                // 前缀稀疏时 SCAN 一段可能一个都没有：扫空了下一段加倍；键在散列表里分布均匀，加倍后一段的命中数仍是个位数
                if (added == 0)
                {
                    hint = Math.Min(hint * 2, CacheKeyQuery.MaxPageSize);
                }

                Continuation = page.ContinuationToken;
                if (Continuation is null)
                {
                    break;
                }
            }

            return Result.Success();
        }

        /// <summary>
        /// 生成本页的响应
        /// </summary>
        /// <param name="continuation">下一页的续页标记，没有下一页为空</param>
        public CacheKeysResponse Response(string? continuation) => new([.. _items], continuation);
    }
}

/// <summary>
/// 查看一个缓存项
/// </summary>
/// <remarks>
/// <c>GET /api/caches:inspect</c>（平台侧）。先找对象缓存：给出值的类型、剩余存活与滑动过期，值按 JSON 写出（写不出即不给文本），不能改写；
/// 再找字节存储：大小、剩余存活与滑动过期取自存储，值按 UTF-8 解出文本（不是合法 UTF-8 即不给文本、也不能改写）
/// 登记为不回显的命名空间（身份）两层都不给值，只给类型、大小与过期
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="namespaces">各包登记的命名空间</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = MaintenancePermissions.CachesRead)]
public sealed class InspectCacheEntry(ISharedCache cache, IEnumerable<CacheNamespace> namespaces) : IOperation<CacheKeyRequest, CacheEntryResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "caches.inspect";

    /// <inheritdoc />
    public async ValueTask<Result<CacheEntryResponse>> HandleAsync(CacheKeyRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var checkedScope = CacheAccess.Check(context, cache, namespaces, request.Key);
        if (!checkedScope.TryGetValue(out var scope))
        {
            return checkedScope.Error!;
        }

        var key = new CacheKey(request.Key);
        // 先找对象缓存：值按 JSON 给出，不回显的命名空间只给类型与过期
        if (scope.Objects is { } objects && (await objects.InspectAsync(key, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var info))
        {
            string? json = null;
            if (!scope.Namespace.Hidden)
            {
                var value = await cache.GetAsync<object>(key, context.CancellationToken).ConfigureAwait(false);
                json = value.TryGetValue(out var item) ? CacheAccess.JsonOf(item) : null;
            }

            return new CacheEntryResponse(request.Key, CacheLayer.Objects, info.TypeName, null, CacheAccess.Seconds(info.TimeToLive), CacheAccess.Seconds(info.SlidingExpiration), json, false, scope.Namespace.Hidden);
        }

        // 对象缓存里没有，再找字节存储
        if (scope.Store is not { } store)
        {
            return CacheAccess.NotFound(request.Key);
        }

        // 信息与内容分两次读，中间可能刚好过期，少一样就按不存在回答
        var entry = await store.InspectAsync(key, context.CancellationToken).ConfigureAwait(false);
        var bytes = await cache.Store.GetAsync(key, context.CancellationToken).ConfigureAwait(false);
        if (!entry.TryGetValue(out var stored) || !bytes.TryGetValue(out var payload))
        {
            return CacheAccess.NotFound(request.Key);
        }

        // 不是文本的内容不给值；能不能改写要命名空间允许、内容又是文本
        var text = scope.Namespace.Hidden ? null : CacheAccess.TextOf(payload);
        return new CacheEntryResponse(request.Key, CacheLayer.Store, null, stored.Size, CacheAccess.Seconds(stored.TimeToLive), CacheAccess.Seconds(stored.SlidingExpiration), text, scope.Namespace.Editable && text is not null, scope.Namespace.Hidden);
    }
}

/// <summary>
/// 改写一个缓存项的值
/// </summary>
/// <remarks>
/// <c>PUT /api/caches</c>（平台侧）。只能改可改写的命名空间里、字节存储中已存在且原值是文本的项（对象缓存的值不是文本，<c>MAINTENANCE_VALIDATION_003</c>）；新值按 UTF-8 存，剩余存活或滑动过期沿用原项
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="namespaces">各包登记的命名空间</param>
[Operation(Id, Expose = Expose.Http, Permission = MaintenancePermissions.CachesUpdate)]
public sealed class UpdateCacheEntry(ISharedCache cache, IEnumerable<CacheNamespace> namespaces) : IOperation<UpdateCacheRequest, CacheEntryResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "caches.update";

    /// <inheritdoc />
    public async ValueTask<Result<CacheEntryResponse>> HandleAsync(UpdateCacheRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var checkedScope = CacheAccess.Check(context, cache, namespaces, request.Key);
        if (!checkedScope.TryGetValue(out var scope))
        {
            return checkedScope.Error!;
        }

        // 只有登记为可改写的命名空间才能改
        if (!scope.Namespace.Editable)
        {
            return Error.Denied(MaintenanceErrors.CacheReadOnly, MaintenanceMessages.CacheReadOnly, MessageArguments.Of(("prefix", scope.Namespace.Prefix)));
        }

        var key = new CacheKey(request.Key);
        // 对象缓存里存的是对象，不能拿一段文本顶替
        if (scope.Objects is { } objects && (await objects.InspectAsync(key, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.Validation(MaintenanceErrors.CacheValueNotText, MaintenanceMessages.CacheValueNotText, MessageArguments.Of(("key", request.Key)));
        }

        if (scope.Store is not { } store)
        {
            return CacheAccess.NotFound(request.Key);
        }

        var info = await store.InspectAsync(key, context.CancellationToken).ConfigureAwait(false);
        var current = await cache.Store.GetAsync(key, context.CancellationToken).ConfigureAwait(false);
        if (!info.TryGetValue(out var entry) || !current.TryGetValue(out var bytes))
        {
            return CacheAccess.NotFound(request.Key);
        }

        // 原来的内容不是文本，写进文本会让读它的代码解不开
        if (CacheAccess.TextOf(bytes) is null)
        {
            return Error.Validation(MaintenanceErrors.CacheValueNotText, MaintenanceMessages.CacheValueNotText, MessageArguments.Of(("key", request.Key)));
        }

        // 过期照旧：滑动过期沿用原时长，绝对过期只给剩下的时长，不因改写而续命
        var options = entry.SlidingExpiration is { } sliding ? CacheEntryOptions.Sliding(sliding)
            : entry.TimeToLive is { } remaining ? CacheEntryOptions.Expires(remaining)
            : CacheEntryOptions.Default;
        var value = Encoding.UTF8.GetBytes(request.Value);
        await cache.Store.SetAsync(key, value, options, context.CancellationToken).ConfigureAwait(false);
        return new CacheEntryResponse(request.Key, CacheLayer.Store, null, value.Length, CacheAccess.Seconds(entry.TimeToLive), CacheAccess.Seconds(entry.SlidingExpiration), request.Value, true, false);
    }
}

/// <summary>
/// 批量删除缓存项
/// </summary>
/// <remarks>
/// <c>DELETE /api/caches</c>（平台侧）。每个键须在开放的命名空间里（不在的逐项报 <c>MAINTENANCE_DENIED_002</c>），只读的命名空间也能删（删了缓存按需重建）；
/// 对象缓存与字节存储里的都删，本来就没有的键不算删掉
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="namespaces">各包登记的命名空间</param>
[Operation(Id, Expose = Expose.Http, Permission = MaintenancePermissions.CachesDelete)]
public sealed class DeleteCacheEntries(ISharedCache cache, IEnumerable<CacheNamespace> namespaces) : IOperation<CacheKeysDeleteRequest, CacheDeleteResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "caches.delete";

    /// <inheritdoc />
    public async ValueTask<Result<CacheDeleteResult>> HandleAsync(CacheKeysDeleteRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (JobViews.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        var removed = new List<string>();
        var failed = new List<CacheDeleteFailure>();
        foreach (var key in request.Keys.Distinct(StringComparer.Ordinal))
        {
            if (!CacheKey.IsValid(key) || CacheAccess.NamespaceOf(namespaces, key) is null)
            {
                failed.Add(new CacheDeleteFailure(key, MaintenanceErrors.CacheNamespaceDenied, MaintenanceMessages.CacheNamespaceDenied.L(("key", key))));
                continue;
            }

            // 对象缓存的条目经缓存本身删除（ADR-0058），字节存储的经存储删除；序列化缓存两者是同一处，第二次删不到
            var cacheKey = new CacheKey(key);
            var fromObjects = cache is ICacheInspector && await cache.RemoveAsync(cacheKey, context.CancellationToken).ConfigureAwait(false);
            var fromStore = await cache.Store.RemoveAsync(cacheKey, context.CancellationToken).ConfigureAwait(false);
            if (fromObjects || fromStore)
            {
                removed.Add(key);
            }
        }

        return new CacheDeleteResult(removed, failed);
    }
}

/// <summary>
/// 按前缀删除缓存项
/// </summary>
/// <remarks>
/// <c>POST /api/caches:delete-by-prefix</c>（平台侧）。前缀须落在开放的命名空间里（只按前缀，不支持通配）；对象缓存与字节存储里的都删，删除数是两层之和
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="namespaces">各包登记的命名空间</param>
[Operation(Id, Expose = Expose.Http, Permission = MaintenancePermissions.CachesDelete)]
public sealed class DeleteCacheByPrefix(ISharedCache cache, IEnumerable<CacheNamespace> namespaces) : IOperation<CachePrefixRequest, CachePrefixDeleteResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "caches.delete-by-prefix";

    /// <inheritdoc />
    public async ValueTask<Result<CachePrefixDeleteResult>> HandleAsync(CachePrefixRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var checkedScope = CacheAccess.Check(context, cache, namespaces, request.Prefix);
        if (!checkedScope.TryGetValue(out var scope))
        {
            return checkedScope.Error!;
        }

        // 对象缓存与字节存储各删一遍，删除数相加
        var removed = 0L;
        if (scope.Objects is { } objects)
        {
            var objectsRemoved = await objects.RemoveByPrefixAsync(request.Prefix, context.CancellationToken).ConfigureAwait(false);
            if (!objectsRemoved.TryGetValue(out var count))
            {
                return objectsRemoved.Error!;
            }

            removed += count;
        }

        if (scope.Store is { } store)
        {
            var storeRemoved = await store.RemoveByPrefixAsync(request.Prefix, context.CancellationToken).ConfigureAwait(false);
            if (!storeRemoved.TryGetValue(out var count))
            {
                return storeRemoved.Error!;
            }

            removed += count;
        }

        return new CachePrefixDeleteResult(removed);
    }
}

/// <summary>
/// 缓存管理能看到的两层
/// </summary>
/// <param name="Namespace">键或前缀所在的开放命名空间</param>
/// <param name="Objects">对象缓存的键管理；序列化缓存没有</param>
/// <param name="Store">字节存储的键管理；存储不支持时没有</param>
internal sealed record CacheScope(CacheNamespace Namespace, ICacheInspector? Objects, ICacheStoreInspector? Store);

/// <summary>
/// 缓存管理的公共校验
/// </summary>
internal static class CacheAccess
{
    /// <summary>
    /// 平台侧、至少一层支持键管理、键或前缀落在开放的命名空间里
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="cache">共享缓存</param>
    /// <param name="namespaces">各包登记的命名空间</param>
    /// <param name="keyOrPrefix">缓存键或前缀</param>
    /// <returns>所在的命名空间与两层的键管理；有一条不满足时为失败</returns>
    public static Result<CacheScope> Check(InvocationContext context, ISharedCache cache, IEnumerable<CacheNamespace> namespaces, string keyOrPrefix)
    {
        if (JobViews.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        // 没登记的键（如框架自己的）一律不开放
        if (!CacheKey.IsValid(keyOrPrefix) || NamespaceOf(namespaces, keyOrPrefix) is not { } owner)
        {
            return Error.Denied(MaintenanceErrors.CacheNamespaceDenied, MaintenanceMessages.CacheNamespaceDenied, MessageArguments.Of(("key", keyOrPrefix)));
        }

        // 键管理是可选能力，用的实现两层都不支持就没法管理
        var objects = cache as ICacheInspector;
        var store = cache.Store as ICacheStoreInspector;
        return objects is null && store is null
            ? Error.Unavailable(MaintenanceErrors.CacheInspectorUnavailable, MaintenanceMessages.CacheInspectorUnavailable)
            : new CacheScope(owner, objects, store);
    }

    /// <summary>
    /// 键或前缀所在的开放命名空间
    /// </summary>
    /// <param name="namespaces">各包登记的命名空间</param>
    /// <param name="keyOrPrefix">缓存键或前缀</param>
    /// <returns>所在的命名空间；不在任何一个里为空</returns>
    public static CacheNamespace? NamespaceOf(IEnumerable<CacheNamespace> namespaces, string keyOrPrefix)
        => namespaces.FirstOrDefault(n => keyOrPrefix.StartsWith(n.Prefix, StringComparison.Ordinal));

    /// <summary>
    /// 缓存项不存在
    /// </summary>
    /// <param name="key">缓存键</param>
    /// <returns>带着这个键的未找到失败</returns>
    public static Error NotFound(string key) => Error.NotFound(MaintenanceErrors.CacheEntryNotFound, MaintenanceMessages.CacheEntryNotFound, MessageArguments.Of(("key", key)));

    /// <summary>
    /// 时长的整秒数
    /// </summary>
    /// <remarks>
    /// 不足一秒按一秒，没有为空
    /// </remarks>
    /// <param name="span">时长</param>
    /// <returns>整秒数</returns>
    public static long? Seconds(TimeSpan? span) => span is { } value ? (long)Math.Ceiling(value.TotalSeconds) : null;

    /// <summary>
    /// 载荷按 UTF-8 解出的文本
    /// </summary>
    /// <remarks>
    /// 不是合法 UTF-8 为空
    /// </remarks>
    /// <param name="bytes">载荷</param>
    /// <returns>文本</returns>
    public static string? TextOf(ReadOnlyMemory<byte> bytes)
    {
        try
        {
            return _strict.GetString(bytes.Span);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// 对象缓存的值按 JSON 写出的文本
    /// </summary>
    /// <remarks>
    /// 与序列化缓存（Redis）写进存储的同一种写法（反射、Web 缺省）；类型写不出 JSON（如有环引用）时为空
    /// </remarks>
    /// <param name="value">缓存的对象</param>
    /// <returns>JSON 文本</returns>
    public static string? JsonOf(object value)
    {
        try
        {
            return Encoding.UTF8.GetString(_json.Serialize(value).Span);
        }
        catch (Exception exception) when (exception is NotSupportedException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private static readonly UTF8Encoding _strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private static readonly JsonCacheSerializer _json = JsonCacheSerializer.CreateReflectionBased();
}
