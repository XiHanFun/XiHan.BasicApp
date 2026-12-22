// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 被委托人名下一条未撤销的委托（判定所需的部分）
/// </summary>
/// <param name="DelegatorId">委托人</param>
/// <param name="Permission">委托的权限码</param>
/// <param name="RoleId">委托的角色</param>
/// <param name="EffectiveAt">生效时间</param>
/// <param name="ExpiresAt">到期时间</param>
public sealed record DelegationView(Guid DelegatorId, string? Permission, Guid? RoleId, DateTimeOffset? EffectiveAt, DateTimeOffset ExpiresAt)
{
    /// <summary>
    /// 某一时刻是否在有效期内
    /// </summary>
    /// <param name="now">判定时刻</param>
    /// <returns>已到生效时间且未到到期时间为真，没填生效时间即立即生效</returns>
    public bool IsEffectiveAt(DateTimeOffset now) => EffectivePeriod.Covers(EffectiveAt, ExpiresAt, now);
}

/// <summary>
/// 被委托人名下未撤销、未到期的委托（单例）
/// </summary>
/// <remarks>
/// 按（侧、被委托人）放在共享缓存里 60 秒，新建、撤销与删除时失效；有效期在判定时比较
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂（缓存未命中时用只读工作单元查库）</param>
/// <param name="clock">时间源</param>
public sealed class Delegations(ISharedCache cache, IServiceScopeFactory scopes, TimeProvider clock)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 被委托人名下的委托
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="delegateeId">被委托人</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>委托，可能还没生效或刚到期，由调用方按时刻判定</returns>
    public async Task<IReadOnlyList<DelegationView>> OfAsync(string owner, Guid delegateeId, CancellationToken cancellationToken)
    {
        // 缓存里一行一条、制表符分列，空列即没有值
        var raw = await cache.GetOrCreateAsync(KeyOf(owner, delegateeId), ct => LoadAsync(owner, delegateeId, ct), CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        return raw.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(static line => line.Split('\t')).Select(static parts => new DelegationView(
            Guid.ParseExact(parts[0], "N"),
            parts[1].Length == 0 ? null : parts[1],
            parts[2].Length == 0 ? null : Guid.ParseExact(parts[2], "N"),
            parts[3].Length == 0 ? null : FromTicks(parts[3]),
            FromTicks(parts[4]))).ToList();
    }

    /// <summary>
    /// 被委托人的委托失效
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除（<see cref="CacheInvalidation"/>），提交前的旧数据不会被回填进缓存
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="delegateeId">被委托人</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task InvalidateAsync(string owner, Guid delegateeId, CancellationToken cancellationToken)
        => await CacheInvalidation.RemoveAsync(cache, KeyOf(owner, delegateeId), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 一个被委托人的缓存键
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="delegateeId">被委托人</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(string owner, Guid delegateeId) => new($"access:delegations:{owner}:{delegateeId:N}");

    /// <summary>
    /// 从主库读被委托人名下的委托
    /// </summary>
    /// <remarks>
    /// 缓存没命中时调用。委托决定持有哪些权限，配了从库也读主库
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="delegateeId">被委托人</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>每行一条委托的文本，没有委托为空文本</returns>
    private async ValueTask<string> LoadAsync(string owner, Guid delegateeId, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            // 撤销的与已到期的不读；还没生效的照样缓存，到点由判定认出来
            var now = clock.GetUtcNow();
            var rows = await services.GetRequiredService<IRepository<SysPermissionDelegation, Guid>>()
                .ListAsync(EntityQuery.All<SysPermissionDelegation>().Where(new Specification<SysPermissionDelegation>(d => d.OwnerTenantId == owner && d.DelegateeId == delegateeId && !d.RevokedAt.HasValue && d.ExpiresAt > now)), ct)
                .ConfigureAwait(false);
            // 列的次序与读回时一致：委托人、权限码、角色、生效、到期
            return string.Join('\n', rows.Select(static d => string.Join('\t',
                d.DelegatorId.ToString("N"),
                d.Permission ?? string.Empty,
                d.RoleId is { } roleId ? roleId.ToString("N") : string.Empty,
                d.EffectiveAt is { } from ? Ticks(from) : string.Empty,
                Ticks(d.ExpiresAt))));
        }, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 时间写成 UTC 刻度文本
    /// </summary>
    /// <param name="value">时间</param>
    /// <returns>刻度文本</returns>
    private static string Ticks(DateTimeOffset value) => value.UtcTicks.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// 从 UTC 刻度文本读回时间
    /// </summary>
    /// <param name="value">刻度文本</param>
    /// <returns>时间</returns>
    private static DateTimeOffset FromTicks(string value) => new(long.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture), TimeSpan.Zero);
}
