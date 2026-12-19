// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 账号登录过的设备与可信设备（作用域）
/// </summary>
/// <remarks>
/// 按本次请求的设备 Cookie（<see cref="DeviceCookie"/>）认出设备：登录前查（新设备提醒、可信设备免第二步），登录成功后登记并写回 Cookie
/// 没带 Cookie 的请求即新设备，登记时发一个新的；一台浏览器登过几个账号就有几行，账号之间互不相干
/// </remarks>
/// <param name="devices">设备仓储</param>
/// <param name="cookie">本次请求的设备 Cookie</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
public sealed class UserDevices(IRepository<SysUserDevice, Guid> devices, DeviceCookie cookie, IIdGenerator<Guid> ids, TimeProvider clock)
{
    /// <summary>
    /// 每个账号最多留几台设备
    /// </summary>
    public const int MaxDevices = 50;

    /// <summary>
    /// 每个账号最多信任几台设备
    /// </summary>
    public const int MaxTrusted = 20;

    /// <summary>
    /// 本次请求的设备在库里的散列
    /// </summary>
    /// <remarks>
    /// 没带设备 Cookie 为 <see langword="null"/>
    /// </remarks>
    public string? CurrentHash => cookie.Incoming is { } token ? RefreshTokens.Hash(token) : null;

    /// <summary>
    /// 查本次请求的设备
    /// </summary>
    /// <remarks>
    /// 只读，新会话写入之前调用
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次请求的设备与账号登记过的全部设备</returns>
    public async Task<DeviceLookup> LookupAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await ListAsync(userId, cancellationToken).ConfigureAwait(false);
        var hash = CurrentHash;
        return new DeviceLookup(hash is null ? null : rows.FirstOrDefault(d => string.Equals(d.TokenHash, hash, StringComparison.Ordinal)), rows);
    }

    /// <summary>
    /// 开了双因素的账号这次登录要不要第二步
    /// </summary>
    /// <remarks>
    /// 本次请求的设备在信任期内（天数按系统参数 <see cref="TwoFactorPolicy.ConfigKey"/> 的现值算、安全戳对得上）即免第二步，否则要，并告诉前端能记住几天
    /// </remarks>
    /// <param name="security">账号安全（已开双因素）</param>
    /// <param name="context">调用上下文</param>
    /// <returns>参数读不出即失败</returns>
    public async Task<Result<SecondStep>> SecondStepAsync(SysUserSecurity security, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(security);
        ArgumentNullException.ThrowIfNull(context);
        var policy = await TwoFactorPolicy.ReadAsync(context).ConfigureAwait(false);
        if (!policy.TryGetValue(out var read))
        {
            return policy.Error!;
        }

        // 没带设备 Cookie 不可能是可信设备；带了就看它还在不在信任期内
        if (CurrentHash is not null)
        {
            var lookup = await LookupAsync(security.UserId, context.CancellationToken).ConfigureAwait(false);
            if (lookup.Current?.IsTrusted(security, read.RememberDeviceDays, clock.GetUtcNow()) == true)
            {
                return new SecondStep(Trusted: true, read.RememberDeviceDays);
            }
        }

        return new SecondStep(Trusted: false, read.RememberDeviceDays);
    }

    /// <summary>
    /// 登录成功后登记这台设备并写回设备 Cookie
    /// </summary>
    /// <remarks>
    /// 记下这次的浏览器、系统、IP、地点与时间；<paramref name="rememberDays"/> 大于 0 即从此刻起信任这么多天、记下账号当前的安全戳
    /// 超过 <see cref="MaxDevices"/> 删最久没登录的，信任中的超过 <see cref="MaxTrusted"/> 取消最早的信任
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="lookup">登录前查到的（<see cref="LookupAsync"/>）</param>
    /// <param name="session">新会话（取客户端信息）</param>
    /// <param name="security">账号安全（取安全戳）</param>
    /// <param name="rememberDays">信任的天数；0 即不改这台设备的信任</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪台设备写入失败就返回那个失败</returns>
    public async Task<Result> RecordAsync(Guid userId, DeviceLookup lookup, SysUserSession session, SysUserSecurity security, int rememberDays, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(lookup);
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(security);
        var now = clock.GetUtcNow();
        // 浏览器已有 Cookie 就沿用（它可能登录过别的账号），没有才发新的；这个账号没登记过它就新建一行
        var token = cookie.Incoming ?? RefreshTokens.Generate();
        var device = lookup.Current ?? new SysUserDevice { Id = ids.NewId(), UserId = userId, TokenHash = RefreshTokens.Hash(token) };
        device.Browser = session.Browser;
        device.Os = session.Os;
        device.Device = session.Device;
        device.IpAddress = session.IpAddress;
        device.Location = session.Location;
        device.LastSeenAt = now;
        // 本人勾了记住：从现在起信任这么多天，连同当前的安全戳，改密之后信任自动作废
        if (rememberDays > 0)
        {
            device.TrustedAt = now;
            device.TrustedUntil = now.AddDays(rememberDays);
            device.TrustStamp = security.SecurityStamp;
        }

        var saved = lookup.Current is null
            ? await devices.AddAsync(device, cancellationToken).ConfigureAwait(false)
            : await devices.UpdateAsync(device, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        // 每次登录都写回 Cookie，常用的设备不会过期
        cookie.Issue(token);
        var others = lookup.All.Where(d => d.Id != device.Id).ToList();
        // 这台设备占一个名额，其余按最近登录留够上限，更早的删掉
        foreach (var stale in others.OrderByDescending(static d => d.LastSeenAt).Skip(MaxDevices - 1))
        {
            var removed = await devices.RemoveAsync(stale, cancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            others.Remove(stale);
        }

        // 这次多信任了一台，再看信任的台数：超出的取消最早的信任，设备本身留着
        if (rememberDays > 0)
        {
            foreach (var oldest in others.Where(static d => d.TrustedAt.HasValue).OrderByDescending(static d => d.TrustedAt).Skip(MaxTrusted - 1).ToList())
            {
                oldest.Untrust();
                var updated = await devices.UpdateAsync(oldest, cancellationToken).ConfigureAwait(false);
                if (updated.IsFailure)
                {
                    return updated.Error!;
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 账号此刻信任的设备
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <param name="security">账号安全（取当前的安全戳）</param>
    /// <param name="days">系统参数里记住设备的天数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>信任中的设备，最近信任的在前</returns>
    public async Task<IReadOnlyList<SysUserDevice>> TrustedOfAsync(Guid userId, SysUserSecurity security, int days, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var rows = await ListAsync(userId, cancellationToken).ConfigureAwait(false);
        return [.. rows.Where(d => d.IsTrusted(security, days, now)).OrderByDescending(static d => d.TrustedAt)];
    }

    /// <summary>
    /// 取消账号对一些设备的信任
    /// </summary>
    /// <remarks>
    /// 只动打着信任标记的行（过期、戳已失效的也清掉）；设备本身留着，新设备提醒照旧认得它
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="ids">设备 ID；<see langword="null"/> 即全部</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>取消了信任的设备</returns>
    public async Task<Result<IReadOnlyList<SysUserDevice>>> UntrustAsync(Guid userId, IReadOnlySet<Guid>? ids, CancellationToken cancellationToken)
    {
        var rows = await ListAsync(userId, cancellationToken).ConfigureAwait(false);
        var targets = rows.Where(d => d.TrustedAt.HasValue && (ids is null || ids.Contains(d.Id))).ToList();
        foreach (var device in targets)
        {
            device.Untrust();
        }

        if (targets.Count > 0)
        {
            foreach (var outcome in await devices.UpdateRangeAsync(targets, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome.Error!;
                }
            }
        }

        return targets;
    }

    /// <summary>
    /// 账号登记过的全部设备
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>设备行，不分先后</returns>
    private ValueTask<IReadOnlyList<SysUserDevice>> ListAsync(Guid userId, CancellationToken cancellationToken)
        => devices.ListAsync(EntityQuery.All<SysUserDevice>().Where(new Specification<SysUserDevice>(d => d.UserId == userId)), cancellationToken);
}

/// <summary>
/// 开了双因素的账号这次登录的第二步
/// </summary>
/// <param name="Trusted">本次请求的设备可信，免第二步</param>
/// <param name="RememberDeviceDays">过完第二步能记住这台设备几天；0 即不提供</param>
public sealed record SecondStep(bool Trusted, int RememberDeviceDays)
{
    /// <summary>
    /// 免第二步时登录日志的说明
    /// </summary>
    public const string TrustedDeviceDetail = "TrustedDevice";

    /// <summary>
    /// 在登录日志的说明里记下凭可信设备免了第二步
    /// </summary>
    /// <param name="log">本次调用登记的登录日志</param>
    /// <returns>总为 <see langword="true"/>，赋给登录时的可信设备标记</returns>
    public static bool MarkTrusted(LoginLogEntry log)
    {
        ArgumentNullException.ThrowIfNull(log);
        // 说明里已经有内容（如第三方登录的提供商）就接在后面，不覆盖
        log.Detail = log.Detail is { Length: > 0 } detail ? detail + "," + TrustedDeviceDetail : TrustedDeviceDetail;
        return true;
    }
}

/// <summary>
/// 登录前查到的设备
/// </summary>
/// <param name="Current">本次请求的设备；新设备为 <see langword="null"/></param>
/// <param name="All">账号登记过的全部设备</param>
public sealed record DeviceLookup(SysUserDevice? Current, IReadOnlyList<SysUserDevice> All)
{
    /// <summary>
    /// 是不是这个账号没登录过的新设备（账号第一次登记设备不算）
    /// </summary>
    public bool IsNewDevice => Current is null && All.Count > 0;
}
