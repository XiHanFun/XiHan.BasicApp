// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块的参数
/// </summary>
/// <remarks>
/// 来自配置节 <see cref="ConfigurationSection"/>。取数一次交回的明细行不超过 <see cref="MaxRows"/>，超过即报错、不截断（数据集可以声明更小的上限）；导出中心逐页取明细，不受它限制
/// 写错启动即失败：不是整数或不在 1 到 <see cref="MaxRowsLimit"/> 之间
/// </remarks>
public sealed record ReportingOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:Reporting";

    /// <summary>
    /// 行数上限能配的最大值
    /// </summary>
    public const int MaxRowsLimit = 200_000;

    /// <summary>
    /// 取数一次交回的明细行上限
    /// </summary>
    public int MaxRows { get; init; } = 20_000;

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <param name="configuration">配置</param>
    /// <returns>参数</returns>
    public static ReportingOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var raw = configuration.GetSection(ConfigurationSection)[nameof(MaxRows)];
        // 没配就用缺省上限
        if (raw is null)
        {
            return new ReportingOptions();
        }

        // 配了就得是范围内的整数，写错直接抛出，不退回缺省
        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var rows) && rows is >= 1 and <= MaxRowsLimit
            ? new ReportingOptions { MaxRows = rows }
            : throw new ArgumentException($"'{ConfigurationSection}:{nameof(MaxRows)}' must be an integer between 1 and {MaxRowsLimit}.");
    }
}
