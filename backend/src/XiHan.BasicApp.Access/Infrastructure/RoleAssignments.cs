// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 一条指派的判定视图
/// </summary>
/// <param name="RoleId">角色</param>
/// <param name="EffectiveAt">生效时间</param>
/// <param name="ExpiresAt">到期时间（不含）</param>
/// <param name="RoleActive">角色是否启用</param>
public sealed record RoleAssignmentView(Guid RoleId, DateTimeOffset? EffectiveAt, DateTimeOffset? ExpiresAt, bool RoleActive)
{
    /// <summary>
    /// 此刻这条指派是否算数：角色启用且在有效期内
    /// </summary>
    /// <param name="now">判定时刻</param>
    /// <returns>算数为真</returns>
    public bool HoldsAt(DateTimeOffset now) => RoleActive && (EffectiveAt is null || EffectiveAt <= now) && (ExpiresAt is null || ExpiresAt > now);
}

/// <summary>
/// 用户在一侧的角色指派（单例）
/// </summary>
/// <remarks>
/// 按（侧、用户）缓存在共享缓存里，指派变化时由写入方失效；角色停用经缓存存活期（一分钟）传到判定
/// 令牌里的角色声明是签发那一刻的快照：权限过滤器拿它与这里的指派求交，到期、被解除或停用的角色立即不再算数
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="scopes">作用域工厂</param>
public sealed class RoleAssignments(ISharedCache cache, IServiceScopeFactory scopes)
{
    private static readonly TimeSpan _timeToLive = TimeSpan.FromSeconds(60);

    /// <summary>
    /// 用户在一侧的全部指派
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="userId">用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>指派，含不在有效期内与角色已停用的，由调用方按 <see cref="RoleAssignmentView.HoldsAt"/> 挑出算数的</returns>
    public async Task<IReadOnlyList<RoleAssignmentView>> OfAsync(string owner, Guid userId, CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(KeyOf(owner, userId), ct => LoadAsync(owner, userId, ct), CacheEntryOptions.Expires(_timeToLive), cancellationToken).ConfigureAwait(false);
        if (raw.Length == 0)
        {
            return [];
        }

        // 一行一条、制表符分列：角色、生效时间、到期时间、角色是否启用
        return raw.Split('\n').Select(static line => line.Split('\t')).Select(static parts => new RoleAssignmentView(
            Guid.ParseExact(parts[0], "N"),
            DecodeTime(parts[1]),
            DecodeTime(parts[2]),
            parts[3] == "1")).ToList();
    }

    /// <summary>
    /// 用户的指派有变：失效缓存
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除（<see cref="CacheInvalidation"/>），提交前的旧数据不会被回填进缓存
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="userId">用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task InvalidateAsync(string owner, Guid userId, CancellationToken cancellationToken)
        => await CacheInvalidation.RemoveAsync(cache, KeyOf(owner, userId), cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 一个用户的缓存键
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="userId">用户</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(string owner, Guid userId) => new($"access:assignments:{owner}:{userId:N}");

    /// <summary>
    /// 从主库读用户在一侧的指派
    /// </summary>
    /// <remarks>
    /// 缓存没命中时调用。指派决定持有哪些权限，配了从库也读主库
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="userId">用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>每行一条指派的文本，没有指派为空文本</returns>
    private async ValueTask<string> LoadAsync(string owner, Guid userId, CancellationToken cancellationToken)
        => await StoreScope.ReadPrimaryAsync(scopes, async (services, ct) =>
        {
            var rows = await services.GetRequiredService<IRepository<SysUserRole, Guid>>()
                .ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(a => a.UserId == userId && a.OwnerTenantId == owner)), ct)
                .ConfigureAwait(false);
            if (rows.Count == 0)
            {
                return string.Empty;
            }

            // 连同角色此刻是否启用一起记下：角色停用后指派还在，只是不算数
            var active = (await services.GetRequiredService<IRepository<SysRole, Guid>>().FindManyAsync(rows.Select(static a => a.RoleId).Distinct().ToList(), ct).ConfigureAwait(false))
                .Where(static r => r.Status == RoleStatus.Active)
                .Select(static r => r.Id)
                .ToHashSet();
            return string.Join('\n', rows.Select(a => string.Join('\t', a.RoleId.ToString("N"), Encode(a.EffectiveAt), Encode(a.ExpiresAt), active.Contains(a.RoleId) ? "1" : "0")));
        }, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 时间写成 UTC 刻度文本
    /// </summary>
    /// <param name="value">时间</param>
    /// <returns>刻度文本，没有时间为空文本</returns>
    private static string Encode(DateTimeOffset? value) => value is { } at ? at.UtcTicks.ToString(CultureInfo.InvariantCulture) : string.Empty;

    /// <summary>
    /// 从 UTC 刻度文本读回时间
    /// </summary>
    /// <param name="value">刻度文本</param>
    /// <returns>时间，空文本为空</returns>
    private static DateTimeOffset? DecodeTime(string value)
        => value.Length == 0 ? null : new DateTimeOffset(long.Parse(value, NumberStyles.None, CultureInfo.InvariantCulture), TimeSpan.Zero);
}
