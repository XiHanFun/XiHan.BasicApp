// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// 读穿缓存的失效，在调用里推到工作单元结束之后
/// </summary>
/// <remarks>
/// 读穿缓存未命中时经 <see cref="StoreScope"/> 在独立工作单元里读库，看不到调用里还没提交的写入
/// 写入方若在提交之前失效，同一请求或并发的请求在失效与提交之间再读一次，就把提交前的旧数据写回缓存，直到缓存过期
/// 所以调用里的失效只记下，由 <see cref="Middleware.CacheInvalidationMiddleware"/> 在工作单元提交或回滚之后执行；
/// 回滚了照样失效（多失效一次只是多读一次库）。不在调用里（管道之外的种子、作业）即刻失效
/// </remarks>
public static class CacheInvalidation
{
    private static readonly AsyncLocal<Batch?> _current = new();

    /// <summary>
    /// 失效一个缓存键
    /// </summary>
    /// <remarks>
    /// 在调用里只记下，调用的工作单元结束之后才从缓存删除；不在调用里立即删除
    /// </remarks>
    /// <param name="cache">共享缓存</param>
    /// <param name="key">缓存键</param>
    /// <param name="cancellationToken">取消令牌（只用于立即删除）</param>
    public static async ValueTask RemoveAsync(ISharedCache cache, CacheKey key, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cache);
        // 在调用里先记下：现在就删的话，提交之前别的读取会把旧数据写回缓存
        if (_current.Value is { } batch)
        {
            batch.Add(cache, key);
            return;
        }

        // 不在调用里，没有工作单元可等，立即删除
        await cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 失效一批缓存键
    /// </summary>
    /// <remarks>
    /// 与 <see cref="RemoveAsync"/> 一样在调用里只记下；不在调用里一次往返批量删除
    /// </remarks>
    /// <param name="cache">共享缓存</param>
    /// <param name="keys">缓存键</param>
    /// <param name="cancellationToken">取消令牌（只用于立即删除）</param>
    public static async ValueTask RemoveManyAsync(ISharedCache cache, IReadOnlyList<CacheKey> keys, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(keys);
        if (keys.Count == 0)
        {
            return;
        }

        // 与删单个键一样：在调用里先记下，否则立即删除
        if (_current.Value is { } batch)
        {
            batch.AddRange(cache, keys);
            return;
        }

        await cache.RemoveManyAsync(keys, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 失效一份进程内的缓存
    /// </summary>
    /// <remarks>
    /// 与 <see cref="RemoveAsync"/> 一样在调用里只记下，调用的工作单元结束之后才执行；不在调用里立即执行
    /// </remarks>
    /// <param name="invalidate">丢掉缓存的动作，不应抛出</param>
    public static void Run(Action invalidate)
    {
        ArgumentNullException.ThrowIfNull(invalidate);
        if (_current.Value is { } batch)
        {
            batch.Add(invalidate);
            return;
        }

        invalidate();
    }

    /// <summary>
    /// 开一段推迟失效的范围
    /// </summary>
    /// <remarks>
    /// 范围里经 <see cref="RemoveAsync"/>、<see cref="RemoveManyAsync"/> 与 <see cref="Run"/> 的失效都记下；释放时先还原外层范围，再丢掉进程内的缓存、按缓存一次往返删除记下的键
    /// 嵌套的调用各有自己的工作单元，各自的范围在各自结束时执行，不并入外层
    /// </remarks>
    /// <returns>范围句柄</returns>
    public static IAsyncDisposable Defer()
    {
        var batch = new Batch(_current.Value);
        _current.Value = batch;
        return batch;
    }

    /// <summary>
    /// 一段范围里记下的失效
    /// </summary>
    /// <param name="outer">外层范围</param>
    private sealed class Batch(Batch? outer) : IAsyncDisposable
    {
        private readonly Lock _gate = new();

        private readonly List<(ISharedCache Cache, CacheKey Key)> _pending = [];

        private readonly List<Action> _local = [];

        /// <summary>
        /// 记下一个要失效的键
        /// </summary>
        /// <param name="cache">共享缓存</param>
        /// <param name="key">缓存键</param>
        public void Add(ISharedCache cache, CacheKey key)
        {
            lock (_gate)
            {
                _pending.Add((cache, key));
            }
        }

        /// <summary>
        /// 记下一份要失效的进程内缓存
        /// </summary>
        /// <param name="invalidate">丢掉缓存的动作</param>
        public void Add(Action invalidate)
        {
            lock (_gate)
            {
                _local.Add(invalidate);
            }
        }

        /// <summary>
        /// 记下一批要失效的键
        /// </summary>
        /// <param name="cache">共享缓存</param>
        /// <param name="keys">缓存键</param>
        public void AddRange(ISharedCache cache, IEnumerable<CacheKey> keys)
        {
            lock (_gate)
            {
                _pending.AddRange(keys.Select(key => (cache, key)));
            }
        }

        /// <inheritdoc />
        public ValueTask DisposeAsync()
        {
            // 同步还原：异步方法里改的异步本地值传不回调用方
            _current.Value = outer;
            return FlushAsync();
        }

        /// <summary>
        /// 执行记下的全部失效
        /// </summary>
        private async ValueTask FlushAsync()
        {
            // 锁里只取走去重后的清单并清空，删除在锁外做
            (ISharedCache Cache, CacheKey Key)[] pending;
            Action[] local;
            lock (_gate)
            {
                pending = [.. _pending.Distinct()];
                _pending.Clear();
                local = [.. _local];
                _local.Clear();
            }

            // 进程内的先做：共享缓存删除失败会抛出，不能连累它们
            foreach (var invalidate in local)
            {
                invalidate();
            }

            // 工作单元已经结束，调用的取消令牌可能已触发，失效仍要做完；同一缓存的键一次往返删除，删除失败照常抛出
            foreach (var group in pending.GroupBy(static p => p.Cache))
            {
                await group.Key.RemoveManyAsync([.. group.Select(static p => p.Key)], CancellationToken.None).ConfigureAwait(false);
            }
        }
    }
}
