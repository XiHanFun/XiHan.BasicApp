// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Security.Cryptography;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 密码散列（PBKDF2-SHA256）
/// </summary>
/// <remarks>
/// 16 字节随机盐、32 字节输出；格式 <c>pbkdf2-sha256$迭代$盐$散列</c>（Base64），迭代数写在散列里，提高后旧散列仍可校验
/// </remarks>
public static class PasswordHasher
{
    /// <summary>
    /// 算法标记
    /// </summary>
    public const string Algorithm = "pbkdf2-sha256";

    /// <summary>
    /// 当前迭代次数
    /// </summary>
    public const int Iterations = 600_000;

    private const int SaltSize = 16;
    private const int KeySize = 32;

    /// <summary>
    /// 生成散列
    /// </summary>
    /// <param name="password">密码明文</param>
    /// <returns>算法、迭代数、盐与散列拼成的文本</returns>
    public static string Hash(string password)
    {
        ArgumentException.ThrowIfNullOrEmpty(password);
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var key = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, KeySize);
        return $"{Algorithm}${Iterations.ToString(CultureInfo.InvariantCulture)}${Convert.ToBase64String(salt)}${Convert.ToBase64String(key)}";
    }

    /// <summary>
    /// 校验密码与散列是否匹配
    /// </summary>
    /// <remarks>
    /// 散列为空或格式不对一律不通过（没有密码的账号不能登录）
    /// </remarks>
    /// <param name="password">密码明文</param>
    /// <param name="hash">库里存的散列，没有密码时为空</param>
    /// <returns>匹配为真</returns>
    public static bool Verify(string password, string? hash)
    {
        if (string.IsNullOrEmpty(password) || string.IsNullOrEmpty(hash))
        {
            return false;
        }

        // 四段缺一不可；迭代数以散列里写的为准，缺省调高后旧散列仍能校验
        var parts = hash.Split('$');
        if (parts.Length != 4 || !string.Equals(parts[0], Algorithm, StringComparison.Ordinal) || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var iterations) || iterations <= 0)
        {
            return false;
        }

        byte[] salt;
        byte[] expected;
        try
        {
            salt = Convert.FromBase64String(parts[2]);
            expected = Convert.FromBase64String(parts[3]);
        }
        catch (FormatException)
        {
            return false;
        }

        var actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
        // 固定时间比较，不让人从耗时看出对了多少
        return CryptographicOperations.FixedTimeEquals(actual, expected);
    }
}
