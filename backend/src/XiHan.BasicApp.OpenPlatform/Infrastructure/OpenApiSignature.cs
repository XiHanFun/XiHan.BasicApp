// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure;

/// <summary>
/// 签名开放接口的协议
/// </summary>
/// <remarks>
/// 规范串为「方法大写 \n 路径 \n 规范查询串 \n 内容签名 \n X-Timestamp 原文 \n X-Nonce」，用凭证密钥（UTF-8）做 HMAC，签名写十六进制或 Base64
/// 规范查询串：键按序数排序、同键的值也排序，键与值都做 <see cref="Uri.EscapeDataString(string)"/>，<c>&amp;</c> 连接，没有值写 <c>key=</c>
/// 内容签名是请求体明文（加密的先解密）的 SHA256 / SHA512 小写十六进制，空体即空串的散列，GET 也要带
/// 成功的响应同样签名，写在响应头 <c>X-Timestamp</c> 与 <c>X-Signature</c>，规范串见 <see cref="SignResponse"/>
/// 加密为 AES-CBC + PKCS7：密钥是凭证密钥的 UTF-8 字节（正好 16 / 24 / 32 字节直接用，否则取 SHA256），IV 依次取 <c>X-Encrypt-Iv</c>、信封的 <c>iv</c>、SHA256(随机串) 的前 16 字节
/// </remarks>
public static class OpenApiSignature
{
    /// <summary>
    /// AppKey
    /// </summary>
    public const string AccessKeyHeader = "X-Access-Key";

    /// <summary>
    /// Unix 秒，请求与成功的响应都带
    /// </summary>
    public const string TimestampHeader = "X-Timestamp";

    /// <summary>
    /// 随机串
    /// </summary>
    public const string NonceHeader = "X-Nonce";

    /// <summary>
    /// 签名，请求与成功的响应都带
    /// </summary>
    public const string SignatureHeader = "X-Signature";

    /// <summary>
    /// 内容签名
    /// </summary>
    public const string ContentSignHeader = "X-Content-Sign";

    /// <summary>
    /// 签名算法（可选，须与凭证的一致）
    /// </summary>
    public const string SignAlgorithmHeader = "X-Sign-Algorithm";

    /// <summary>
    /// 内容签名算法（可选，<c>SHA256</c> 缺省或 <c>SHA512</c>）
    /// </summary>
    public const string ContentSignAlgorithmHeader = "X-Content-Sign-Algorithm";

    /// <summary>
    /// 请求体加密算法（可选）
    /// </summary>
    /// <remarks>
    /// <c>AES-CBC</c> 或 <c>NONE</c>；不带即明文
    /// </remarks>
    public const string EncryptAlgorithmHeader = "X-Encrypt-Algorithm";

    /// <summary>
    /// 加密 IV（Base64，可选）
    /// </summary>
    public const string EncryptIvHeader = "X-Encrypt-Iv";

    /// <summary>
    /// 要求加密响应
    /// </summary>
    /// <remarks>
    /// 值为 <c>1</c> / <c>true</c> / <c>yes</c>；请求本身加密了也加密响应
    /// </remarks>
    public const string EncryptResponseHeader = "X-Encrypt-Response";

    /// <summary>
    /// 响应已加密的标记头（值 <c>1</c>）
    /// </summary>
    public const string SecureResponseHeader = "X-Secure-Response";

    /// <summary>
    /// 加密算法名
    /// </summary>
    public const string AesCbc = "AES-CBC";

    /// <summary>
    /// 不加密
    /// </summary>
    public const string None = "NONE";

    /// <summary>
    /// 内容签名 SHA256
    /// </summary>
    public const string Sha256 = "SHA256";

    /// <summary>
    /// 内容签名 SHA512
    /// </summary>
    public const string Sha512 = "SHA512";

    /// <summary>
    /// 规范查询串
    /// </summary>
    /// <param name="query">请求的查询参数</param>
    /// <returns>规范查询串；没有参数为空串</returns>
    public static string CanonicalQuery(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var pairs = new List<string>();
        // 键与同键的值都排序，参数书写的先后不影响签名
        foreach (var key in query.Keys.Order(StringComparer.Ordinal))
        {
            var values = query[key].Select(static v => v ?? string.Empty).Order(StringComparer.Ordinal).ToList();
            // 只有键没有值的也要参与签名
            if (values.Count == 0)
            {
                pairs.Add(Uri.EscapeDataString(key) + "=");
                continue;
            }

            pairs.AddRange(values.Select(value => Uri.EscapeDataString(key) + "=" + Uri.EscapeDataString(value)));
        }

        return string.Join('&', pairs);
    }

    /// <summary>
    /// 规范串
    /// </summary>
    /// <param name="method">请求方法</param>
    /// <param name="path">请求路径</param>
    /// <param name="canonicalQuery">规范查询串</param>
    /// <param name="contentSign">内容签名</param>
    /// <param name="timestamp"><c>X-Timestamp</c> 原文</param>
    /// <param name="nonce"><c>X-Nonce</c></param>
    /// <returns>各段用换行拼成的串</returns>
    public static string CanonicalString(string method, string path, string canonicalQuery, string contentSign, string timestamp, string nonce)
        => string.Join('\n', method.ToUpperInvariant(), path, canonicalQuery, contentSign, timestamp, nonce);

    /// <summary>
    /// 规整内容签名算法
    /// </summary>
    /// <param name="value">请求头的值；不带即 SHA256</param>
    /// <returns>规整后的算法；不认识的为 <see langword="null"/></returns>
    public static string? NormalizeContentAlgorithm(string? value)
        => string.IsNullOrWhiteSpace(value) ? Sha256
            : value.Trim().Replace("-", string.Empty, StringComparison.Ordinal).ToUpperInvariant() switch
            {
                Sha256 => Sha256,
                Sha512 => Sha512,
                _ => null,
            };

    /// <summary>
    /// 内容签名（小写十六进制）
    /// </summary>
    /// <param name="body">请求体或响应体的明文</param>
    /// <param name="algorithm">规整后的算法</param>
    /// <returns>小写十六进制的散列</returns>
    public static string ContentHash(ReadOnlySpan<byte> body, string algorithm)
        => Convert.ToHexStringLower(algorithm == Sha512 ? SHA512.HashData(body) : SHA256.HashData(body));

    /// <summary>
    /// 按凭证的算法算签名
    /// </summary>
    /// <param name="secret">凭证密钥</param>
    /// <param name="canonical">规范串</param>
    /// <param name="algorithm">凭证的签名算法；不是 HMAC-SHA512 的都按 HMAC-SHA256</param>
    /// <returns>签名字节</returns>
    public static byte[] Sign(string secret, string canonical, string algorithm)
    {
        var key = Encoding.UTF8.GetBytes(secret);
        var data = Encoding.UTF8.GetBytes(canonical);
        return algorithm == ApiSignatureAlgorithms.HmacSha512 ? HMACSHA512.HashData(key, data) : HMACSHA256.HashData(key, data);
    }

    /// <summary>
    /// 给响应算签名（小写十六进制）
    /// </summary>
    /// <remarks>
    /// 规范串为「响应的 X-Timestamp \n 请求的 X-Nonce \n 响应体明文」，带上请求的随机串，旧响应不能拿来冒充这次的
    /// </remarks>
    /// <param name="secret">凭证密钥</param>
    /// <param name="timestamp">响应的 <c>X-Timestamp</c></param>
    /// <param name="nonce">请求的 <c>X-Nonce</c></param>
    /// <param name="body">响应体明文（UTF-8 JSON）</param>
    /// <param name="algorithm">凭证的签名算法</param>
    /// <returns>响应的签名</returns>
    public static string SignResponse(string secret, string timestamp, string nonce, ReadOnlySpan<byte> body, string algorithm)
        => Convert.ToHexStringLower(Sign(secret, string.Join('\n', timestamp, nonce, Encoding.UTF8.GetString(body)), algorithm));

    /// <summary>
    /// 判定请求带的签名与算出的是否一致
    /// </summary>
    /// <remarks>
    /// 签名写十六进制（不区分大小写）或 Base64，恒定时间比较
    /// </remarks>
    /// <param name="presented">请求带来的签名</param>
    /// <param name="expected">算出的签名字节</param>
    /// <returns>一致为真</returns>
    public static bool Matches(string presented, byte[] expected)
    {
        ArgumentNullException.ThrowIfNull(expected);
        var text = presented.Trim();
        byte[]? bytes = null;
        // 长度正好是字节数的两倍，先当十六进制解
        if (text.Length == expected.Length * 2)
        {
            try
            {
                bytes = Convert.FromHexString(text);
            }
            catch (FormatException)
            {
                bytes = null;
            }
        }

        // 不是十六进制就当 Base64 解；还是解不开按空签名去比，结果一定不一致
        if (bytes is null)
        {
            var buffer = new byte[expected.Length + 3];
            bytes = Convert.TryFromBase64String(text, buffer, out var written) ? buffer[..written] : [];
        }

        return CryptographicOperations.FixedTimeEquals(bytes, expected);
    }

    /// <summary>
    /// 内容签名是否一致（十六进制不区分大小写，恒定时间比较）
    /// </summary>
    /// <param name="presented">请求带来的内容签名</param>
    /// <param name="expected">算出的内容签名（小写十六进制）</param>
    /// <returns>一致为真</returns>
    public static bool ContentMatches(string presented, string expected)
        => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(presented.Trim().ToLowerInvariant()), Encoding.ASCII.GetBytes(expected));

    /// <summary>
    /// 规整加密算法
    /// </summary>
    /// <param name="value">请求头的值</param>
    /// <returns>不带或 <c>NONE</c> 即不加密（<see cref="None"/>），<c>AES</c> / <c>AES-CBC</c> 即 <see cref="AesCbc"/>，其余为 <see langword="null"/></returns>
    public static string? NormalizeEncryption(string? value)
        => string.IsNullOrWhiteSpace(value) ? None
            : value.Trim().ToUpperInvariant() switch
            {
                None => None,
                "AES" or "AES-CBC" or "AESCBC" => AesCbc,
                _ => null,
            };

    /// <summary>
    /// 是否要求加密响应
    /// </summary>
    /// <param name="value">请求头的值</param>
    /// <returns>值为 1、true 或 yes（不区分大小写）为真</returns>
    public static bool IsTruthy(string? value)
        => value?.Trim().ToUpperInvariant() is "1" or "TRUE" or "YES";

    /// <summary>
    /// 随机串导出的缺省 IV
    /// </summary>
    /// <param name="nonce">请求的随机串</param>
    /// <returns>16 字节的 IV</returns>
    public static byte[] DefaultIv(string nonce) => SHA256.HashData(Encoding.UTF8.GetBytes(nonce))[..16];

    /// <summary>
    /// 解密
    /// </summary>
    /// <param name="secret">凭证密钥</param>
    /// <param name="cipher">密文</param>
    /// <param name="iv">16 字节的 IV</param>
    /// <returns>明文</returns>
    public static byte[] Decrypt(string secret, byte[] cipher, byte[] iv)
    {
        using var aes = Aes.Create();
        aes.Key = KeyOf(secret);
        return aes.DecryptCbc(cipher, iv, PaddingMode.PKCS7);
    }

    /// <summary>
    /// 加密
    /// </summary>
    /// <param name="secret">凭证密钥</param>
    /// <param name="plain">明文</param>
    /// <param name="iv">16 字节的 IV</param>
    /// <returns>密文</returns>
    public static byte[] Encrypt(string secret, byte[] plain, byte[] iv)
    {
        using var aes = Aes.Create();
        aes.Key = KeyOf(secret);
        return aes.EncryptCbc(plain, iv, PaddingMode.PKCS7);
    }

    /// <summary>
    /// 由凭证密钥得出 AES 密钥
    /// </summary>
    /// <remarks>
    /// 正好 16、24、32 字节的直接用，其余长度取 SHA256 凑成 32 字节
    /// </remarks>
    /// <param name="secret">凭证密钥</param>
    /// <returns>AES 密钥</returns>
    private static byte[] KeyOf(string secret)
    {
        var bytes = Encoding.UTF8.GetBytes(secret);
        return bytes.Length is 16 or 24 or 32 ? bytes : SHA256.HashData(bytes);
    }
}
