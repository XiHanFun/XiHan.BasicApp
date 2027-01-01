// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 登录节流
/// </summary>
/// <remarks>
/// 单例服务。按固定窗口（<see cref="IdentityOptions.LoginThrottleWindow"/>）数失败，两个计数——账号 × 地址（同一账号在同一地址上）与地址（跨账号累计）
/// 达到上限后本窗口内的登录尝试直接拒绝（不核对验证码与密码），下个窗口自动恢复。只数失败：验证码错误、账号或密码错误、双因素码错误
/// 计数在共享缓存里先读后写，不是原子的，并发下可能少数几次；节流只是减速，不当作安全边界（账号锁定另有 <see cref="LoginAttempts"/>）
/// 账号进入锁定时清掉它在这个地址上的计数（<see cref="ReleaseAccountAsync"/>）：之后由锁定回答还要等多久，不被本窗口更短的秒数盖住
/// 内部调用没有远端地址，只数账号
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="options">身份配置</param>
/// <param name="clock">时间源</param>
public sealed class LoginThrottle(ISharedCache cache, IdentityOptions options, TimeProvider clock)
{
    /// <summary>
    /// 检查本窗口是否还允许尝试
    /// </summary>
    /// <param name="account">账号键（注册地租户与登录名）</param>
    /// <param name="address">远端地址；没有为 <see langword="null"/></param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>超限返回 <see cref="IdentityErrors.LoginThrottled"/>（带 <c>retryAfter</c> 秒数）</returns>
    public async Task<Result> CheckAsync(string account, string? address, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        var (window, retryAfter) = CurrentWindow();
        // 先看这个账号在这个地址上失败了几次，再看这个地址跨账号累计的次数
        if (await CountAsync(AccountKey(window, account, address), cancellationToken).ConfigureAwait(false) >= options.LoginThrottleAccountLimit)
        {
            return Throttled(retryAfter);
        }

        if (address is not null && await CountAsync(AddressKey(window, address), cancellationToken).ConfigureAwait(false) >= options.LoginThrottleIpLimit)
        {
            return Throttled(retryAfter);
        }

        return Result.Success();
    }

    /// <summary>
    /// 记一次失败（两个计数各加一）
    /// </summary>
    /// <param name="account">账号键</param>
    /// <param name="address">远端地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task RecordFailureAsync(string account, string? address, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        var (window, retryAfter) = CurrentWindow();
        // 计数比窗口多活一秒：窗口末尾写入的计数不会在判定之前先过期
        var entry = CacheEntryOptions.Expires(TimeSpan.FromSeconds(retryAfter + 1));
        await IncrementAsync(AccountKey(window, account, address), entry, cancellationToken).ConfigureAwait(false);
        if (address is not null)
        {
            await IncrementAsync(AddressKey(window, address), entry, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 账号进入锁定后清掉它的节流计数
    /// </summary>
    /// <remarks>
    /// 只清账号 × 地址的计数，地址跨账号累计的那一个照旧
    /// 锁定比本窗口先结束时不清：解锁之后本窗口的上限还要接着拦，要等的也是窗口的秒数
    /// </remarks>
    /// <param name="account">账号键</param>
    /// <param name="address">远端地址；没有为 <see langword="null"/></param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task ReleaseAccountAsync(string account, string? address, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(account);
        var (window, retryAfter) = CurrentWindow();
        // 锁定盖得住本窗口剩下的时间才清，否则等于让节流提前放行
        if (options.LockoutDuration >= TimeSpan.FromSeconds(retryAfter))
        {
            await cache.RemoveAsync(AccountKey(window, account, address), cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 当前所在的固定窗口
    /// </summary>
    /// <returns>窗口序号，以及还有几秒进入下一个窗口</returns>
    private (long Window, int RetryAfter) CurrentWindow()
    {
        var seconds = Math.Max(1, (long)options.LoginThrottleWindow.TotalSeconds);
        var now = clock.GetUtcNow().ToUnixTimeSeconds();
        var window = now / seconds;
        return (window, (int)(((window + 1) * seconds) - now));
    }

    /// <summary>
    /// 读一个计数
    /// </summary>
    /// <param name="key">缓存键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>计数；还没有或读不懂为 0</returns>
    private async Task<int> CountAsync(CacheKey key, CancellationToken cancellationToken)
        => (await cache.GetAsync<string>(key, cancellationToken).ConfigureAwait(false)).TryGetValue(out var raw) && int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;

    /// <summary>
    /// 给一个计数加一
    /// </summary>
    /// <param name="key">缓存键</param>
    /// <param name="entry">计数的过期时间</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task IncrementAsync(CacheKey key, CacheEntryOptions entry, CancellationToken cancellationToken)
    {
        var next = await CountAsync(key, cancellationToken).ConfigureAwait(false) + 1;
        await cache.SetAsync(key, next.ToString(CultureInfo.InvariantCulture), entry, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 账号计数的缓存键
    /// </summary>
    /// <remarks>
    /// 账号键里有用户输入：散列后再进缓存键，长度与字符都受控
    /// </remarks>
    /// <param name="window">窗口序号</param>
    /// <param name="account">账号键</param>
    /// <param name="address">远端地址；没有为 <see langword="null"/></param>
    /// <returns>缓存键</returns>
    private static CacheKey AccountKey(long window, string account, string? address)
        => new(string.Create(CultureInfo.InvariantCulture, $"identity:throttle:account:{window}:{Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(account + "\n" + address)))}"));

    /// <summary>
    /// 地址计数的缓存键
    /// </summary>
    /// <param name="window">窗口序号</param>
    /// <param name="address">远端地址</param>
    /// <returns>缓存键</returns>
    private static CacheKey AddressKey(long window, string address)
        => new(string.Create(CultureInfo.InvariantCulture, $"identity:throttle:address:{window}:{address}"));

    /// <summary>
    /// 超限的错误
    /// </summary>
    /// <param name="retryAfter">几秒之后可以再试</param>
    /// <returns>错误，带着 <c>retryAfter</c></returns>
    private static Error Throttled(int retryAfter)
        => Error.Unavailable(IdentityErrors.LoginThrottled, IdentityMessages.LoginThrottled, MessageArguments.Of(("retryAfter", retryAfter)));
}
