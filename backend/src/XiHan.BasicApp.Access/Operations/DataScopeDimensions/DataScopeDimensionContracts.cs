// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Access.Operations.DataScopeDimensions;

/// <summary>
/// 一个维度上允许的键
/// </summary>
/// <param name="Dimension">维度编码</param>
/// <param name="Keys">允许的键；空即这个维度不受限</param>
public sealed record DataScopeDimensionValuesRequest(
    [Required, StringLength(DataScopeDimensionServiceCollectionExtensions.MaxCodeLength, MinimumLength = 1)] string Dimension,
    [Required] IReadOnlyList<string> Keys);

/// <summary>
/// 一个登记了的业务维度
/// </summary>
/// <param name="Code">维度编码</param>
/// <param name="Label">维度名称（按当前语言）</param>
public sealed record DataScopeDimensionResponse(string Code, string Label);

/// <summary>
/// 列出业务维度的请求
/// </summary>
public sealed record ListDataScopeDimensionsRequest;

/// <summary>
/// 查维度取值的请求
/// </summary>
/// <param name="Dimension">维度编码</param>
/// <param name="Keyword">关键字</param>
/// <param name="Keys">要回显的键；给了即只按它查</param>
public sealed record SearchDataScopeDimensionOptionsRequest(
    [Required, StringLength(DataScopeDimensionServiceCollectionExtensions.MaxCodeLength, MinimumLength = 1)] string Dimension,
    [StringLength(64)] string? Keyword = null,
    [MaxLength(200)] IReadOnlyList<string>? Keys = null);

/// <summary>
/// 维度的一个取值
/// </summary>
/// <param name="Key">键</param>
/// <param name="Label">显示名</param>
public sealed record DataScopeDimensionOptionResponse(string Key, string Label);
