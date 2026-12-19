// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 刷新令牌的生成与散列
/// </summary>
/// <remarks>
/// 刷新令牌是「家族.密文」：家族是会话第一次签发时生成的 16 字节随机数、之后不变，密文是每次轮换新生成的 32 字节随机数，都是 Base64Url 文本；库里存整枚令牌的 SHA-256 散列与明文家族
/// 家族只用来认出作废的旧令牌属于哪个会话：轮换之后旧令牌再来，说明它被复制过，由 <c>auth.refresh</c> 吊销会话
/// 其他一次性票据（两步验证、通行密钥、第三方登录）直接用 <see cref="Generate"/> 的随机串
/// </remarks>
public static class RefreshTokens
{
    /// <summary>
    /// 家族与密文的分隔符（Base64Url 的字符集里没有它）
    /// </summary>
    private const char Separator = '.';

    /// <summary>
    /// 生成 32 字节随机数的 Base64Url 文本
    /// </summary>
    /// <returns>随机串，可直接放进地址与 Cookie</returns>
    public static string Generate() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    /// <summary>
    /// 明文 → 库里存的散列（小写十六进制）
    /// </summary>
    /// <param name="token">令牌明文</param>
    /// <returns>散列</returns>
    public static string Hash(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    /// <summary>
    /// 给会话签发一枚新的刷新令牌（明文），当前那枚随即作废
    /// </summary>
    /// <remarks>
    /// 会话还没有家族（第一次签发）就生成一个；作废的那枚记为上一枚、连同轮换时刻留着，供宽限期判定
    /// </remarks>
    /// <param name="session">会话，调用方随后保存</param>
    /// <param name="now">当前时间</param>
    /// <returns>新令牌的明文，库里只有散列，之后再也取不回</returns>
    public static string Issue(SysUserSession session, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(session);
        // 家族只在第一次签发时定下，之后每次轮换都沿用
        session.RefreshFamily ??= Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(16));
        var token = session.RefreshFamily + Separator + Generate();
        // 当前那枚降为上一枚：宽限期内再拿来只拒绝，过了宽限期就按令牌被复制处理
        session.PreviousRefreshTokenHash = string.IsNullOrEmpty(session.RefreshTokenHash) ? null : session.RefreshTokenHash;
        session.RefreshTokenHash = Hash(token);
        session.RefreshRotatedAt = now;
        return token;
    }

    /// <summary>
    /// 令牌的家族段
    /// </summary>
    /// <param name="token">令牌明文</param>
    /// <returns>不是「家族.密文」的形状即 <see langword="null"/></returns>
    public static string? FamilyOf(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        var separator = token.IndexOf(Separator, StringComparison.Ordinal);
        return separator > 0 && separator < token.Length - 1 ? token[..separator] : null;
    }
}
