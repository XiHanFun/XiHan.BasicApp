// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Locking;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 邮件 / 短信验证码的签发、限频与校验
/// </summary>
/// <remarks>
/// 单例服务，状态都在共享缓存里（多实例共用）。规则：6 位数字、有效期 <see cref="IdentityOptions.VerificationCodeLifetime"/>，
/// 同一用途同一主体再发即覆盖旧码；同一用途同一目标两次发码至少隔 <see cref="IdentityOptions.VerificationCodeInterval"/>，
/// 一个目标（邮箱 / 手机号）与一个客户端地址每个业务日（按业务时区切，见 <see cref="BusinessDay"/>）各有上限、不分用途；输错 <see cref="IdentityOptions.VerificationCodeMaxFailures"/> 次即作废，
/// 这一用途这一主体锁定 <see cref="IdentityOptions.VerificationCodeLockout"/>。校验成功即删（先删再算成功，并发的两次只有一次过）
/// 码连同次数、到期与随码内容经 <see cref="ISecretProtector"/> 加密后才进缓存：6 位码的散列几秒就能穷举，能看缓存的人不能借它代收找回密码与登录的码
/// </remarks>
/// <param name="cache">共享缓存</param>
/// <param name="options">身份配置</param>
/// <param name="codes">码源（与图形验证码共用，测试换成固定码）</param>
/// <param name="clock">时间源</param>
/// <param name="protector">加密缓存里的码</param>
/// <param name="locks">分布式锁（同一个码的核对排队，同一目标与同一地址的签发逐个来）</param>
public sealed class VerificationCodes(ISharedCache cache, IdentityOptions options, ICaptchaCodeSource codes, TimeProvider clock, ISecretProtector protector, IDistributedLock locks)
{
    /// <summary>
    /// 缓存里码的加密用途
    /// </summary>
    public const string Purpose = "XiHan.BasicApp.Identity.VerificationCode";

    /// <summary>
    /// 码的长度
    /// </summary>
    public const int CodeLength = 6;

    /// <summary>
    /// 签发一个验证码
    /// </summary>
    /// <remarks>
    /// 先看锁定、间隔与每日上限，都过了才签发并计数
    /// </remarks>
    /// <param name="purpose">用途（如 <c>contact-verify:email</c>）</param>
    /// <param name="subject">码归属的主体（如用户 ID、登录的账号）</param>
    /// <param name="target">收码的邮箱或手机号（限频与每日上限按它算）</param>
    /// <param name="payload">随码保存、校验成功时取回的内容（如要换成的新邮箱）</param>
    /// <param name="address">客户端地址；没有即不计地址的每日上限</param>
    /// <param name="day">当前业务日（每日上限按它计、到它结束清零）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>验证码与有效秒数；被锁定或超出频率时失败</returns>
    public async Task<Result<(string Code, int ExpiresInSeconds)>> IssueAsync(string purpose, string subject, string target, string payload, string? address, BusinessDay day, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        ArgumentNullException.ThrowIfNull(payload);
        ArgumentNullException.ThrowIfNull(day);
        // 输错次数用完被锁定的，锁定期内不再发码
        if ((await cache.GetAsync<string>(LockKey(purpose, subject), cancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Locked();
        }

        // 间隔与每日上限都是先读后写：同一目标、同一地址的签发逐个来，并发的请求不会一起越过上限；正在签发时让对方一秒后再试
        var targetHash = HashOf(Normalize(target));
        var addressHash = string.IsNullOrWhiteSpace(address) ? null : HashOf(address.Trim());
        if (!(await locks.TryAcquireAsync(new CacheKey($"identity:code-issue:target:{targetHash}"), SignInLocks.Lease, cancellationToken).ConfigureAwait(false)).TryGetValue(out var targetLease))
        {
            return Error.Unavailable(IdentityErrors.CodeTooFrequent, IdentityMessages.CodeTooFrequent, MessageArguments.Of(("seconds", 1)));
        }

        await using var heldTarget = targetLease;
        LockHandle? addressLease = null;
        if (addressHash is not null && !(await locks.TryAcquireAsync(new CacheKey($"identity:code-issue:address:{addressHash}"), SignInLocks.Lease, cancellationToken).ConfigureAwait(false)).TryGetValue(out addressLease))
        {
            return Error.Unavailable(IdentityErrors.CodeTooFrequent, IdentityMessages.CodeTooFrequent, MessageArguments.Of(("seconds", 1)));
        }

        await using var heldAddress = addressLease;
        // 两次发码的间隔按收码的目标算，换个主体也不能对着同一个邮箱或手机号连发
        var intervalKey = new CacheKey($"identity:code-interval:{purpose}:{targetHash}");
        if ((await cache.GetAsync<string>(intervalKey, cancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.Unavailable(IdentityErrors.CodeTooFrequent, IdentityMessages.CodeTooFrequent, MessageArguments.Of(("seconds", (int)options.VerificationCodeInterval.TotalSeconds)));
        }

        // 每日上限：计数键带着业务日的日期，活到这一天结束；目标与客户端地址各计一份，没有地址就只计目标
        var now = clock.GetUtcNow();
        var date = day.Date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var untilTomorrow = day.End > now ? day.End - now : TimeSpan.FromSeconds(1);
        var targetKey = new CacheKey($"identity:code-daily:{date}:target:{targetHash}");
        if (await CountAsync(targetKey, cancellationToken).ConfigureAwait(false) >= options.VerificationCodeDailyPerTarget)
        {
            return Error.Unavailable(IdentityErrors.CodeTargetDailyLimit, IdentityMessages.CodeTargetDailyLimit);
        }

        var addressKey = addressHash is null ? (CacheKey?)null : new CacheKey($"identity:code-daily:{date}:address:{addressHash}");
        if (addressKey is { } byAddress && await CountAsync(byAddress, cancellationToken).ConfigureAwait(false) >= options.VerificationCodeDailyPerAddress)
        {
            return Error.Unavailable(IdentityErrors.CodeAddressDailyLimit, IdentityMessages.CodeAddressDailyLimit);
        }

        // 都过了才签发：同一主体的上一个码被覆盖，再记下间隔与两份计数
        var code = codes.Generate(CodeLength);
        await cache.SetAsync(CodeKey(purpose, subject), Seal(new CodeState(code, 0, now + options.VerificationCodeLifetime, payload)), CacheEntryOptions.Expires(options.VerificationCodeLifetime), cancellationToken).ConfigureAwait(false);
        await cache.SetAsync(intervalKey, "1", CacheEntryOptions.Expires(options.VerificationCodeInterval), cancellationToken).ConfigureAwait(false);
        await IncrementAsync(targetKey, untilTomorrow, cancellationToken).ConfigureAwait(false);
        if (addressKey is { } counted)
        {
            await IncrementAsync(counted, untilTomorrow, cancellationToken).ConfigureAwait(false);
        }

        return (code, (int)options.VerificationCodeLifetime.TotalSeconds);
    }

    /// <summary>
    /// 校验并作废验证码
    /// </summary>
    /// <remarks>
    /// 码对即删并返回签发时保存的内容；码错计一次，用完次数即作废并锁定。没有码、已过期或已用过都是 <c>IDENTITY_VALIDATION_018</c>
    /// </remarks>
    /// <param name="purpose">用途</param>
    /// <param name="subject">主体</param>
    /// <param name="code">输入的码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>签发时保存的内容</returns>
    public async Task<Result<string>> ConsumeAsync(string purpose, string subject, string? code, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        ArgumentException.ThrowIfNullOrWhiteSpace(subject);
        // 锁定期内连码都不核对
        if ((await cache.GetAsync<string>(LockKey(purpose, subject), cancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Locked();
        }

        // 错误次数先读后写：同一个码的核对排队，并发的猜测不会少记；正在核对时这一次不核对、不计数
        if (!(await locks.TryAcquireAsync(new CacheKey($"identity:code-check:{purpose}:{HashOf(subject)}"), SignInLocks.Lease, cancellationToken).ConfigureAwait(false)).TryGetValue(out var lease))
        {
            return Invalid();
        }

        await using var held = lease;
        var key = CodeKey(purpose, subject);
        var now = clock.GetUtcNow();
        if (string.IsNullOrWhiteSpace(code) || !(await cache.GetAsync<string>(key, cancellationToken).ConfigureAwait(false)).TryGetValue(out var raw) || Open(raw) is not { } state || state.ExpiresAt <= now)
        {
            return Invalid();
        }

        // 码错计一次，用完次数就作废这个码并锁定
        if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(state.Code), Encoding.UTF8.GetBytes(code.Trim())))
        {
            var failures = state.Failures + 1;
            if (failures >= options.VerificationCodeMaxFailures)
            {
                await cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false);
                await cache.SetAsync(LockKey(purpose, subject), "1", CacheEntryOptions.Expires(options.VerificationCodeLockout), cancellationToken).ConfigureAwait(false);
                return Locked();
            }

            // 只记次数，不顺延有效期
            await cache.SetAsync(key, Seal(state with { Failures = failures }), CacheEntryOptions.Expires(state.ExpiresAt - now), cancellationToken).ConfigureAwait(false);
            return Invalid();
        }

        // 先删：并发的两次提交只有删成功的那一次算数
        return await cache.RemoveAsync(key, cancellationToken).ConfigureAwait(false) ? state.Payload : Invalid();
    }

    /// <summary>
    /// 验证码无效的错误
    /// </summary>
    /// <remarks>
    /// 没有码、已过期、已用过与输错是同一个回答，不透露是哪一种
    /// </remarks>
    /// <returns>错误</returns>
    private static Error Invalid() => Error.Validation(IdentityErrors.CodeInvalid, IdentityMessages.CodeInvalid);

    /// <summary>
    /// 输错次数用完、暂时锁定的错误
    /// </summary>
    /// <returns>错误，带锁定的分钟数</returns>
    private Error Locked() => Error.Unavailable(IdentityErrors.CodeLocked, IdentityMessages.CodeLocked, MessageArguments.Of(("minutes", (int)options.VerificationCodeLockout.TotalMinutes)));

    /// <summary>
    /// 读一个计数
    /// </summary>
    /// <param name="key">计数的缓存键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>当前次数；还没记过为 0</returns>
    private async Task<int> CountAsync(CacheKey key, CancellationToken cancellationToken)
        => (await cache.GetAsync<string>(key, cancellationToken).ConfigureAwait(false)).TryGetValue(out var raw) && int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;

    /// <summary>
    /// 计数加一
    /// </summary>
    /// <remarks>
    /// 先读后写，不是原子的：并发签发时可能少计一次
    /// </remarks>
    /// <param name="key">计数的缓存键</param>
    /// <param name="lifetime">计数的存活时间，每次写入都按它重设</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task IncrementAsync(CacheKey key, TimeSpan lifetime, CancellationToken cancellationToken)
    {
        var next = await CountAsync(key, cancellationToken).ConfigureAwait(false) + 1;
        await cache.SetAsync(key, next.ToString(CultureInfo.InvariantCulture), CacheEntryOptions.Expires(lifetime), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 验证码的缓存键
    /// </summary>
    /// <remarks>
    /// 主体里可能有用户输入，散列后再进键，长度与字符都受控
    /// </remarks>
    /// <param name="purpose">用途</param>
    /// <param name="subject">主体</param>
    /// <returns>缓存键</returns>
    private static CacheKey CodeKey(string purpose, string subject) => new($"identity:code:{purpose}:{HashOf(subject)}");

    /// <summary>
    /// 锁定标记的缓存键
    /// </summary>
    /// <param name="purpose">用途</param>
    /// <param name="subject">主体</param>
    /// <returns>缓存键</returns>
    private static CacheKey LockKey(string purpose, string subject) => new($"identity:code-lock:{purpose}:{HashOf(subject)}");

    /// <summary>
    /// 收码目标的统一写法
    /// </summary>
    /// <remarks>
    /// 去首尾空白、转小写：大小写不同的同一个邮箱共用限频
    /// </remarks>
    /// <param name="target">邮箱或手机号</param>
    /// <returns>统一写法</returns>
    private static string Normalize(string target) => target.Trim().ToLowerInvariant();

    /// <summary>
    /// 缓存键里用的 SHA-256
    /// </summary>
    /// <param name="value">原文</param>
    /// <returns>大写十六进制</returns>
    private static string HashOf(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    /// <summary>
    /// 把码的状态加密成放进缓存的文本
    /// </summary>
    /// <param name="state">码的状态</param>
    /// <returns>加密后的文本</returns>
    private string Seal(CodeState state) => protector.Protect(Purpose, Encode(state));

    /// <summary>
    /// 解开缓存里的码
    /// </summary>
    /// <remarks>
    /// 密钥环换过、值被改过都解不开，按没有码处理
    /// </remarks>
    /// <param name="sealedState">加密后的文本</param>
    /// <returns>码的状态；解不开为 <see langword="null"/></returns>
    private CodeState? Open(string sealedState) => protector.TryUnprotect(Purpose, sealedState, out var raw) ? Decode(raw) : null;

    /// <summary>
    /// 把码的状态拼成一行文本
    /// </summary>
    /// <remarks>
    /// 依次是码、输错次数、到期的 Unix 秒与随码内容；随码内容里可能有分隔符，用 Base64 编码
    /// </remarks>
    /// <param name="state">码的状态</param>
    /// <returns>用 <c>|</c> 分隔的文本</returns>
    private static string Encode(CodeState state)
        => string.Join('|', state.Code, state.Failures.ToString(CultureInfo.InvariantCulture), state.ExpiresAt.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), Convert.ToBase64String(Encoding.UTF8.GetBytes(state.Payload)));

    /// <summary>
    /// 从一行文本读回码的状态
    /// </summary>
    /// <param name="raw">解密后的文本</param>
    /// <returns>码的状态；形状不对为 <see langword="null"/></returns>
    private static CodeState? Decode(string raw)
    {
        var parts = raw.Split('|');
        return parts.Length == 4 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var failures) && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out var expires)
            ? new CodeState(parts[0], failures, DateTimeOffset.FromUnixTimeSeconds(expires), Encoding.UTF8.GetString(Convert.FromBase64String(parts[3])))
            : null;
    }

    /// <summary>
    /// 一个验证码在缓存里的状态
    /// </summary>
    /// <param name="Code">码</param>
    /// <param name="Failures">已经输错几次</param>
    /// <param name="ExpiresAt">到期时间</param>
    /// <param name="Payload">随码保存的内容</param>
    private sealed record CodeState(string Code, int Failures, DateTimeOffset ExpiresAt, string Payload);
}
