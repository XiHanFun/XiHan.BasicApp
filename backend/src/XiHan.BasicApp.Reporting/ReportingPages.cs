// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Pages;

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块的页面登记
/// </summary>
/// <remarks>
/// 三页都挂在「平台管理 › 报表开发」下、两侧都有：报表设计（管理与设计）、报表中心（查看）与数据大屏（看板报表全屏播放）
/// </remarks>
public static class ReportingPages
{
    /// <summary>
    /// 报表设计页
    /// </summary>
    public static PageDescriptor Reports { get; } = new("reporting.reports", "/reporting/reports", "reporting.reports.title", "lucide:chart-no-axes-combined", 830, ReportingPermissions.ReportsRead, directory: MenuDirectories.ReportDevelopment);

    /// <summary>
    /// 报表中心页
    /// </summary>
    public static PageDescriptor ReportCenter { get; } = new("reporting.report-center", "/reporting/report-center", "reporting.report_center.title", "lucide:file-chart-column", 840, ReportingPermissions.ReportsView, directory: MenuDirectories.ReportDevelopment);

    /// <summary>
    /// 数据大屏页
    /// </summary>
    public static PageDescriptor Screens { get; } = new("reporting.screens", "/reporting/screens", "reporting.screens.title", "lucide:monitor-play", 850, ReportingPermissions.ReportsView, directory: MenuDirectories.ReportDevelopment);

    /// <summary>
    /// 全部顶层页面
    /// </summary>
    public static IReadOnlyList<PageDescriptor> All { get; } = [Reports, ReportCenter, Screens];
}
