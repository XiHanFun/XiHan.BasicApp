// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Security;

/// <summary>
/// 开放接口凭证的调用额度
/// </summary>
/// <remarks>
/// 每 <see cref="PeriodSeconds"/> 秒最多 <see cref="Permits"/> 次，按凭证分区、多实例共用（框架的分区限流存储）；<see cref="Permits"/> 为 0 即不限
/// </remarks>
/// <param name="Permits">周期内的次数，0 表示不限，最多 <see cref="MaxPermits"/></param>
/// <param name="PeriodSeconds">周期（秒），1 到 <see cref="MaxPeriodSeconds"/></param>
public sealed record ApiCredentialRateLimit(int Permits, int PeriodSeconds)
{
    /// <summary>
    /// 周期内次数的上限
    /// </summary>
    public const int MaxPermits = 1_000_000;

    /// <summary>
    /// 周期的上限（一天）
    /// </summary>
    public const int MaxPeriodSeconds = 86_400;

    /// <summary>
    /// 不限
    /// </summary>
    public static ApiCredentialRateLimit Unlimited { get; } = new(0, 60);

    /// <summary>
    /// 是否不限
    /// </summary>
    public bool IsUnlimited => Permits == 0;

    /// <summary>
    /// 取值是否在范围内
    /// </summary>
    public bool IsValid => Permits is >= 0 and <= MaxPermits && PeriodSeconds is >= 1 and <= MaxPeriodSeconds;
}
