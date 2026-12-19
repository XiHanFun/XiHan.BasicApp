// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// <see cref="IUserDirectory"/> 的实现
/// </summary>
/// <remarks>
/// 在调用的工作单元里直接查用户表；按 ID 取摘要含已删除的（限一侧时只含注册在这一侧的），判断可见与搜索都不含（取在用账号的另外不含停用的）
/// 租户一侧的普通成员来自 <see cref="ITenantMembershipResolver"/>（Tenancy 实现，没装即只有注册在该租户的账号）
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="memberships">租户成员</param>
public sealed class UserDirectory(SqlSugarUnitOfWork unitOfWork, IEnumerable<ITenantMembershipResolver> memberships) : IUserDirectory
{
    /// <summary>
    /// 搜索一次最多返回的账号数
    /// </summary>
    public const int MaxSearchLimit = 200;

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> FindAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, UserSummary>();
        }

        var rows = await unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.ToDictionary(static u => u.Id, static u => new UserSummary(u.Id, u.UserName, u.DisplayName, u.Email, u.PhoneNumber));
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, UserSummary>> FindInSideAsync(string side, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = userIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, UserSummary>();
        }

        var rows = await unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>().Where(u => ids.Contains(u.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var visible = await InSideAsync(side, ids, cancellationToken).ConfigureAwait(false);
        // 注册在这一侧的连已删除的也要，历史记录要显示名字；注册在别处的，要是这一侧的成员才看得见
        return rows
            .Where(u => string.Equals(u.HomeTenantId, side, StringComparison.Ordinal) || visible.Contains(u.Id))
            .ToDictionary(static u => u.Id, static u => new UserSummary(u.Id, u.UserName, u.DisplayName, u.Email, u.PhoneNumber));
    }

    /// <inheritdoc />
    public Task<IReadOnlySet<Guid>> ActiveInSideAsync(string side, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => VisibleInSideAsync(side, userIds, activeOnly: true, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlySet<Guid>> InSideAsync(string side, IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken)
        => VisibleInSideAsync(side, userIds, activeOnly: false, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<UserSummary>> SearchActiveInSideAsync(string side, string? keyword, int limit, CancellationToken cancellationToken)
        => SearchAsync(side, keyword, limit, activeOnly: true, cancellationToken);

    /// <inheritdoc />
    public Task<IReadOnlyList<UserSummary>> SearchInSideAsync(string side, string? keyword, int limit, CancellationToken cancellationToken)
        => SearchAsync(side, keyword, limit, activeOnly: false, cancellationToken);

    /// <summary>
    /// 搜一侧可见的账号
    /// </summary>
    /// <param name="side">一侧：平台为 <c>platform</c>，否则是租户 ID</param>
    /// <param name="keyword">关键字，匹配登录名或显示名；为空即不筛</param>
    /// <param name="limit">最多返回几个</param>
    /// <param name="activeOnly">为真时只要在用的，否则停用的也算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>账号摘要，按登录名排序</returns>
    private async Task<IReadOnlyList<UserSummary>> SearchAsync(string side, string? keyword, int limit, bool activeOnly, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(limit, MaxSearchLimit);
        // 可见的是注册在这一侧的账号，加上注册在别处、以普通成员身份加入的
        var members = (await MembersAsync(side, cancellationToken).ConfigureAwait(false)).ToList();
        var query = unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>().Where(u => !u.IsDeleted);
        if (activeOnly)
        {
            query = query.Where(static u => u.Status == UserStatus.Active);
        }

        query = members.Count == 0 ? query.Where(u => u.HomeTenantId == side) : query.Where(u => u.HomeTenantId == side || members.Contains(u.Id));
        if (!string.IsNullOrWhiteSpace(keyword))
        {
            var term = keyword.Trim();
            query = query.Where(u => u.UserName.Contains(term) || u.DisplayName.Contains(term));
        }

        var rows = await query.OrderBy(static u => u.UserName).Take(limit).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(static u => new UserSummary(u.Id, u.UserName, u.DisplayName, u.Email, u.PhoneNumber)).ToList();
    }

    /// <summary>
    /// 候选用户里一侧可见的
    /// </summary>
    /// <param name="side">一侧：平台为 <c>platform</c>，否则是租户 ID</param>
    /// <param name="userIds">候选用户 ID</param>
    /// <param name="activeOnly">为真时只要在用的，否则停用的也算</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可见的用户 ID</returns>
    private async Task<IReadOnlySet<Guid>> VisibleInSideAsync(string side, IReadOnlyCollection<Guid> userIds, bool activeOnly, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        ArgumentNullException.ThrowIfNull(userIds);
        var ids = userIds.Where(static id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return new HashSet<Guid>();
        }

        // 先按候选查出没删除的账号，再留下注册在这一侧的与这一侧的普通成员
        var members = await MembersAsync(side, cancellationToken).ConfigureAwait(false);
        var query = unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>().Where(u => ids.Contains(u.Id) && !u.IsDeleted);
        if (activeOnly)
        {
            query = query.Where(static u => u.Status == UserStatus.Active);
        }

        var rows = await query
            .Select(static u => new { u.Id, u.HomeTenantId })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return rows.Where(u => string.Equals(u.HomeTenantId, side, StringComparison.Ordinal) || members.Contains(u.Id)).Select(static u => u.Id).ToHashSet();
    }

    /// <summary>
    /// 取一侧的普通成员
    /// </summary>
    /// <param name="side">一侧：平台为 <c>platform</c>，否则是租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成员的用户 ID；平台没有成员，总为空</returns>
    private async Task<HashSet<Guid>> MembersAsync(string side, CancellationToken cancellationToken)
    {
        var members = new HashSet<Guid>();
        if (string.Equals(side, TenantIds.Platform, StringComparison.Ordinal))
        {
            return members;
        }

        foreach (var resolver in memberships)
        {
            members.UnionWith(await resolver.MembersOfAsync(side, cancellationToken).ConfigureAwait(false));
        }

        return members;
    }
}
