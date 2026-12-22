// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;

namespace XiHan.BasicApp.Contracts;

/// <summary>
/// 写入前对文本的整理
/// </summary>
/// <remarks>
/// 选填的文本落库前用 <see cref="Trimmed(string?)"/>：没填与只填了空格存成同一个样子；写进定长列的外部文本用 <see cref="Clip"/>
/// </remarks>
public static class Texts
{
    /// <summary>
    /// 去掉首尾空白，空白即空
    /// </summary>
    /// <param name="value">原文</param>
    /// <returns>去掉首尾空白的文本，没填或全是空白为 <see langword="null"/></returns>
    public static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// 去掉首尾空白并截到指定长度，空白即空
    /// </summary>
    /// <param name="value">原文</param>
    /// <param name="maxLength">最多留多少个字符</param>
    /// <returns>整理后的文本，没填或全是空白为 <see langword="null"/></returns>
    public static string? Trimmed(string? value, int maxLength) => Clip(Trimmed(value), maxLength);

    /// <summary>
    /// 超长时截到指定长度
    /// </summary>
    /// <param name="value">原文</param>
    /// <param name="maxLength">最多留多少个字符</param>
    /// <returns>没超长原样返回，为空仍为空</returns>
    [return: NotNullIfNotNull(nameof(value))]
    public static string? Clip(string? value, int maxLength) => value is null || value.Length <= maxLength ? value : value[..maxLength];
}
