// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 会话门禁：核对令牌的会话仍然有效
/// </summary>
/// <remarks>
/// 单例服务。按访问令牌的 <c>sid</c> 核对会话仍有效（未吊销、未过期、用户正常、签发时的安全戳还是账号当前的；模仿会话还要求发起人的原会话仍有效）
/// 在 Authenticate 阶段被调用，那时还没有工作单元，所以经 <see cref="StoreScope"/> 在独立作用域里只读；结果进共享缓存，存活 <see cref="IdentityOptions.SessionCacheTimeToLive"/>，吊销时主动失效（推到工作单元结束之后）
/// </remarks>
public sealed class SessionGate
{
    private const string Valid = "valid";
    private const string Invalid = "invalid";
    private const string LockedPrefix = "locked:";

    private readonly ISharedCache _cache;
    private readonly IServiceScopeFactory _scopes;
    private readonly IdentityOptions _options;
    private readonly TimeProvider _clock;

    /// <summary>
    /// 构造门禁
    /// </summary>
    /// <param name="cache">共享缓存</param>
    /// <param name="scopes">作用域工厂</param>
    /// <param name="options">身份配置（缓存存活时间）</param>
    /// <param name="clock">时间源</param>
    public SessionGate(ISharedCache cache, IServiceScopeFactory scopes, IdentityOptions options, TimeProvider clock)
    {
        _cache = cache ?? throw new ArgumentNullException(nameof(cache));
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>
    /// 检查会话是否仍可用
    /// </summary>
    /// <param name="sessionId">会话 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不可用返回 <c>IDENTITY_DENIED_001</c>，锁定返回 <c>IDENTITY_DENIED_002</c>（参数 <c>reason</c>）</returns>
    public async ValueTask<Result> ValidateAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        // 判定存成一段文本：有效、失效，或「locked:」加锁定原因；缓存里没有才读库
        var state = await _cache.GetOrCreateAsync(KeyOf(sessionId), ct => LoadAsync(sessionId, ct), CacheEntryOptions.Expires(_options.SessionCacheTimeToLive), cancellationToken).ConfigureAwait(false);
        if (string.Equals(state, Valid, StringComparison.Ordinal))
        {
            return Result.Success();
        }

        if (!state.StartsWith(LockedPrefix, StringComparison.Ordinal))
        {
            return Error.Denied(IdentityErrors.SessionInvalid, IdentityMessages.SessionInvalid);
        }

        // 锁定的会话还在，按原因告诉用户该改密、开启双因素还是解锁
        var reason = state[LockedPrefix.Length..];
        var message = reason switch
        {
            SessionLockReasons.PasswordChangeRequired => IdentityMessages.PasswordChangeRequired,
            SessionLockReasons.TwoFactorEnrollmentRequired => IdentityMessages.TwoFactorEnrollmentRequired,
            _ => IdentityMessages.SessionLocked,
        };
        return Error.Denied(IdentityErrors.SessionLocked, message, MessageArguments.Of(("reason", reason)));
    }

    /// <summary>
    /// 这个门禁错误是不是强制改密锁
    /// </summary>
    /// <param name="error">门禁返回的错误</param>
    /// <returns>是强制改密锁为真</returns>
    public static bool IsPasswordChangeLock(Error error) => IsLock(error, SessionLockReasons.PasswordChangeRequired);

    /// <summary>
    /// 这个门禁错误是不是强制双因素锁
    /// </summary>
    /// <param name="error">门禁返回的错误</param>
    /// <returns>是强制双因素锁为真</returns>
    public static bool IsTwoFactorEnrollmentLock(Error error) => IsLock(error, SessionLockReasons.TwoFactorEnrollmentRequired);

    /// <summary>
    /// 吊销、锁屏或解锁后让会话的缓存失效
    /// </summary>
    /// <remarks>
    /// 调用里推到工作单元结束之后再删除（<see cref="CacheInvalidation"/>），提交前的旧判定不会被回填进缓存
    /// 共享缓存是进程内实现时只对本实例生效，其他实例最迟在存活时间后生效
    /// </remarks>
    /// <param name="sessionId">会话 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    public ValueTask InvalidateAsync(Guid sessionId, CancellationToken cancellationToken) => CacheInvalidation.RemoveAsync(_cache, KeyOf(sessionId), cancellationToken);

    /// <summary>
    /// 门禁返回的错误是不是某一种锁
    /// </summary>
    /// <param name="error">门禁返回的错误</param>
    /// <param name="expected">锁定原因</param>
    /// <returns>是这种锁为真</returns>
    private static bool IsLock(Error error, string expected)
    {
        ArgumentNullException.ThrowIfNull(error);
        return string.Equals(error.Code, IdentityErrors.SessionLocked, StringComparison.Ordinal)
            && error.Details?.GetValueOrDefault("reason") is string reason
            && string.Equals(reason, expected, StringComparison.Ordinal);
    }

    /// <summary>
    /// 会话判定的缓存键
    /// </summary>
    /// <param name="sessionId">会话 ID</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(Guid sessionId) => new($"identity:session:{sessionId:N}");

    /// <summary>
    /// 读库判定会话此刻的状态
    /// </summary>
    /// <param name="sessionId">会话 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有效、失效，或「locked:」加锁定原因</returns>
    private async ValueTask<string> LoadAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        return await StoreScope.ReadPrimaryAsync(_scopes, async (services, ct) =>
        {
            var sessions = services.GetRequiredService<IRepository<SysUserSession, Guid>>();
            var session = await sessions.FindAsync(sessionId, ct).ConfigureAwait(false);
            // 会话本身要没吊销、没过期
            if (!session.TryGetValue(out var row) || !row.IsActive(now))
            {
                return Invalid;
            }

            // 模仿会话随发起人的原会话一起失效：发起人注销或被吊销后，被模仿身份的令牌也不能再用
            if (row.ImpersonatorSessionId is { } originId)
            {
                var origin = await sessions.FindAsync(originId, ct).ConfigureAwait(false);
                if (!origin.TryGetValue(out var originRow) || !originRow.IsActive(now))
                {
                    return Invalid;
                }
            }

            // 账号要还在用，停用或锁定的账号所有会话一起失效
            var user = await services.GetRequiredService<IRepository<SysUser, Guid>>().FindAsync(row.UserId, ct).ConfigureAwait(false);
            if (!user.TryGetValue(out var account) || account.Status != UserStatus.Active)
            {
                return Invalid;
            }

            // 外部账号：主体停用、换了一侧或主账号停用（子账号）即会话失效
            if (account.ExternalPartyId is { } partyId
                && ExternalPartyLoginGuard.Check(await ExternalPartyDirectory.ReadAsync(services, partyId, ct).ConfigureAwait(false), account.Id, row.ActiveTenantId ?? TenantIds.Platform).IsFailure)
            {
                return Invalid;
            }

            // 签发之后账号换过安全戳（改密、开关双因素等），旧会话失效
            var userId = row.UserId;
            var security = await services.GetRequiredService<IRepository<SysUserSecurity, Guid>>().ListAsync(EntityQuery.All<SysUserSecurity>().Where(new Specification<SysUserSecurity>(s => s.UserId == userId)).Page(0, 1), ct).ConfigureAwait(false);
            if (security.Count == 0 || !row.MatchesStamp(security[0]))
            {
                return Invalid;
            }

            // 会话有效但可能锁着，带上原因
            return row.LockReason is { } reason ? LockedPrefix + reason : Valid;
        }, cancellationToken).ConfigureAwait(false);
    }
}
