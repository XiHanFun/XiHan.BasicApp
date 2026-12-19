// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Identity.Domain.Entities;

/// <summary>
/// 账号登录过的设备
/// </summary>
/// <remarks>
/// 设备由服务端签发的设备 Cookie 认出（一台浏览器一个随机值，只存 SHA-256），不靠前端指纹：每次登录成功都登记，账号加设备唯一；新设备提醒按它判断
/// 「记住此设备」只是给这一行打上信任期：期内这台设备登录免第二步。信任连同当时账号的安全戳（<see cref="TrustStamp"/>）记下，改密、开关或重置双因素、本人停用之后戳换新，信任随之作废，不必逐处清
/// 跟着账号走、落平台库：同一台设备进平台与各租户共用，只按用户读，没有租户列
/// 不软删除、不进数据变更日志（每次登录都写）：每个账号最多留 50 台，超过即删最久没登录过的；信任中的最多 20 台，超过即取消最早的信任
/// </remarks>
[SugarTable(TableName = "sys_user_device", TableDescription = "账号登录过的设备")]
[SugarIndex("ux_sys_user_device_user_id_token_hash", nameof(UserId), OrderByType.Asc, nameof(TokenHash), OrderByType.Asc, true)]
[DiffLogIgnored]
public sealed class SysUserDevice : AppRecord
{
    /// <summary>
    /// 用户 ID
    /// </summary>
    [SugarColumn(ColumnName = "user_id", IsNullable = false, ColumnDescription = "用户 ID")]
    public Guid UserId { get; set; }

    /// <summary>
    /// 设备 Cookie 的 SHA-256（小写十六进制）
    /// </summary>
    [SugarColumn(ColumnName = "token_hash", Length = 64, IsNullable = false, ColumnDescription = "设备 Cookie 的 SHA-256（小写十六进制）")]
    public string TokenHash { get; set; } = string.Empty;

    /// <summary>
    /// 浏览器（最近一次登录时由 User-Agent 粗分）
    /// </summary>
    [SugarColumn(ColumnName = "browser", Length = 64, IsNullable = true, ColumnDescription = "浏览器（最近一次登录时由 User-Agent 粗分）")]
    public string? Browser { get; set; }

    /// <summary>
    /// 操作系统（同上）
    /// </summary>
    [SugarColumn(ColumnName = "os", Length = 64, IsNullable = true, ColumnDescription = "操作系统（同上）")]
    public string? Os { get; set; }

    /// <summary>
    /// 设备类型：Desktop、Mobile、Tablet、Bot（同上）
    /// </summary>
    [SugarColumn(ColumnName = "device", Length = 32, IsNullable = true, ColumnDescription = "设备类型：Desktop、Mobile、Tablet、Bot（同上）")]
    public string? Device { get; set; }

    /// <summary>
    /// 最近一次登录的 IP
    /// </summary>
    [SugarColumn(ColumnName = "ip_address", Length = 512, IsNullable = true, ColumnDescription = "最近一次登录的 IP")]
    public string? IpAddress { get; set; }

    /// <summary>
    /// 最近一次登录的地点
    /// </summary>
    [SugarColumn(ColumnName = "location", Length = 128, IsNullable = true, ColumnDescription = "最近一次登录的地点")]
    public string? Location { get; set; }

    /// <summary>
    /// 最近一次登录时间
    /// </summary>
    [SugarColumn(ColumnName = "last_seen_at", IsNullable = false, ColumnDescription = "最近一次登录时间")]
    public DateTimeOffset LastSeenAt { get; set; }

    /// <summary>
    /// 开始信任的时间
    /// </summary>
    /// <remarks>
    /// 没信任为 <see langword="null"/>
    /// </remarks>
    [SugarColumn(ColumnName = "trusted_at", IsNullable = true, ColumnDescription = "开始信任的时间")]
    public DateTimeOffset? TrustedAt { get; set; }

    /// <summary>
    /// 信任到期时间
    /// </summary>
    /// <remarks>
    /// 没信任为 <see langword="null"/>。系统参数把天数调短时按调短后的算，不必改行
    /// </remarks>
    [SugarColumn(ColumnName = "trusted_until", IsNullable = true, ColumnDescription = "信任到期时间")]
    public DateTimeOffset? TrustedUntil { get; set; }

    /// <summary>
    /// 开始信任时账号的安全戳
    /// </summary>
    /// <remarks>
    /// 与账号当前的对不上即不再信任
    /// </remarks>
    [SugarColumn(ColumnName = "trust_stamp", Length = 32, IsNullable = true, ColumnDescription = "开始信任时账号的安全戳")]
    public string? TrustStamp { get; set; }

    /// <summary>
    /// 此刻是否信任
    /// </summary>
    /// <param name="security">账号安全（取当前的安全戳）</param>
    /// <param name="days">系统参数里记住设备的天数；0 即不再信任任何设备</param>
    /// <param name="now">现在</param>
    /// <returns>没开始信任、过期或安全戳已换新都为假</returns>
    public bool IsTrusted(SysUserSecurity security, int days, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(security);
        return days > 0
            // 按现在的天数再算一遍：天数调短后，早先定下的信任随之提前到期
            && TrustedAt is { } trustedAt && trustedAt.AddDays(days) > now
            && TrustedUntil is { } until && until > now
            // 改过密码、动过双因素或被停用过，安全戳已经换新，信任作废
            && string.Equals(TrustStamp, security.SecurityStamp, StringComparison.Ordinal);
    }

    /// <summary>
    /// 取消信任
    /// </summary>
    public void Untrust()
    {
        TrustedAt = null;
        TrustedUntil = null;
        TrustStamp = null;
    }
}
