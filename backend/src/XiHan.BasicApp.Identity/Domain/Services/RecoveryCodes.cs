// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 双因素的一次性恢复码
/// </summary>
/// <remarks>
/// 一次生成 <see cref="Count"/> 个，每个是 10 位、按 5 位一组以连字符连接的 Base32 文本（去掉了易混的 0、1、8、9，约 50 比特），明文只在生成时返回一次
/// 库里只存规范化之后的 SHA-256 散列（<see cref="SysUserSecurity.RecoveryCodeHashes"/>）；比对不区分大小写、忽略连字符与空白，用掉一个删一个，重新生成即作废旧的
/// </remarks>
public static class RecoveryCodes
{
    /// <summary>
    /// 一次生成的个数
    /// </summary>
    public const int Count = 10;

    /// <summary>
    /// 每个码的字符数（不含连字符）
    /// </summary>
    public const int Length = 10;

    private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    /// <summary>
    /// 生成一组新码并写进账号安全行
    /// </summary>
    /// <remarks>
    /// 旧码一并作废；调用方负责保存这一行
    /// </remarks>
    /// <param name="security">账号安全行</param>
    /// <param name="now">生成时间</param>
    /// <returns>明文，按生成顺序</returns>
    public static IReadOnlyList<string> Regenerate(SysUserSecurity security, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(security);
        var codes = Enumerable.Range(0, Count).Select(static _ => NewCode()).ToList();
        security.RecoveryCodeHashes = Serialize([.. codes.Select(HashOf)]);
        security.RecoveryCodesGeneratedAt = now;
        return codes;
    }

    /// <summary>
    /// 还剩几个没用过的码
    /// </summary>
    /// <param name="security">账号安全行</param>
    /// <returns>个数，没生成过为 0</returns>
    public static int RemainingOf(SysUserSecurity security)
    {
        ArgumentNullException.ThrowIfNull(security);
        return HashesOf(security).Count;
    }

    /// <summary>
    /// 用掉一个码
    /// </summary>
    /// <remarks>
    /// 码对得上即从行里删掉，调用方负责保存这一行；对不上不改行
    /// </remarks>
    /// <param name="security">账号安全行</param>
    /// <param name="code">用户输入的码</param>
    /// <returns>对得上为真</returns>
    public static bool TryConsume(SysUserSecurity security, string code)
    {
        ArgumentNullException.ThrowIfNull(security);
        // 形状就不像恢复码的，不必去比
        if (Normalize(code) is not { } normalized)
        {
            return false;
        }

        // 库里只有散列，拿输入的散列逐个去比；固定时间比较，不从耗时透露对了多少
        var hashes = HashesOf(security);
        var hash = Hash(normalized);
        var index = hashes.FindIndex(h => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(h), Encoding.ASCII.GetBytes(hash)));
        if (index < 0)
        {
            return false;
        }

        // 一个码只能用一次，用掉即从行里删
        hashes.RemoveAt(index);
        security.RecoveryCodeHashes = hashes.Count == 0 ? null : Serialize(hashes);
        return true;
    }

    /// <summary>
    /// 清掉全部码
    /// </summary>
    /// <remarks>
    /// 关闭双因素、管理员重置双因素时调用；调用方负责保存这一行
    /// </remarks>
    /// <param name="security">账号安全行</param>
    public static void Clear(SysUserSecurity security)
    {
        ArgumentNullException.ThrowIfNull(security);
        security.RecoveryCodeHashes = null;
        security.RecoveryCodesGeneratedAt = null;
    }

    /// <summary>
    /// 生成一个码
    /// </summary>
    /// <returns>明文，前后各 5 位、中间一个连字符</returns>
    private static string NewCode()
    {
        Span<char> chars = stackalloc char[Length + 1];
        for (int i = 0, j = 0; i < Length; i++, j++)
        {
            // 写到一半插入连字符，后面的字符都往后错一格
            if (i == Length / 2)
            {
                chars[j++] = '-';
            }

            chars[j] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    /// <summary>
    /// 新生成的码对应的散列
    /// </summary>
    /// <param name="code">明文，带连字符</param>
    /// <returns>散列</returns>
    private static string HashOf(string code) => Hash(Normalize(code)!);

    /// <summary>
    /// 规范写法的散列
    /// </summary>
    /// <param name="normalized">规范化之后的码</param>
    /// <returns>小写十六进制的 SHA-256</returns>
    private static string Hash(string normalized) => Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(normalized)));

    /// <summary>
    /// 把输入规范成散列前的写法
    /// </summary>
    /// <remarks>
    /// 去掉连字符与空白、转大写；长度不对或含字母表以外的字符为空
    /// </remarks>
    /// <param name="code">用户输入的码</param>
    /// <returns>规范写法，不可能是恢复码时为空</returns>
    private static string? Normalize(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        var builder = new StringBuilder(Length);
        foreach (var c in code)
        {
            if (c == '-' || char.IsWhiteSpace(c))
            {
                continue;
            }

            var upper = char.ToUpperInvariant(c);
            // 有字母表以外的字符，或者多出一位，都不可能是恢复码
            if (!Alphabet.Contains(upper, StringComparison.Ordinal) || builder.Length == Length)
            {
                return null;
            }

            builder.Append(upper);
        }

        return builder.Length == Length ? builder.ToString() : null;
    }

    /// <summary>
    /// 行里还没用过的码的散列
    /// </summary>
    /// <param name="security">账号安全行</param>
    /// <returns>散列，没有时为空列表</returns>
    private static List<string> HashesOf(SysUserSecurity security)
        => string.IsNullOrEmpty(security.RecoveryCodeHashes) ? [] : JsonSerializer.Deserialize(security.RecoveryCodeHashes, IdentityJsonContext.Default.ListString) ?? [];

    /// <summary>
    /// 散列写成存库的 JSON 文本
    /// </summary>
    /// <param name="hashes">散列</param>
    /// <returns>JSON 数组</returns>
    private static string Serialize(List<string> hashes) => JsonSerializer.Serialize(hashes, IdentityJsonContext.Default.ListString);
}
