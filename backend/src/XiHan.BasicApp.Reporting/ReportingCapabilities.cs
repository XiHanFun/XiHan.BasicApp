// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块提供的能力
/// </summary>
public static class ReportingCapabilities
{
    /// <summary>
    /// 报表能力：报表管理、按编码解析、数据集目录与取数
    /// </summary>
    public const string Reporting = AppInfo.CapabilityPrefix + "reporting";

    /// <summary>
    /// 能力版本
    /// </summary>
    public const int Version = 1;
}
