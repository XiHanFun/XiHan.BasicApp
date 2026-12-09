// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Reporting;

/// <summary>
/// 报表模块的权限码
/// </summary>
/// <remarks>
/// 8 个码：前七个两侧都有，全局管理只在平台一侧
/// 平台一侧维护全局报表要同时持有对应的写权限与 <see cref="ReportsGlobalManage"/>，由操作判定
/// 看报表要 <see cref="ReportsView"/> 加上报表里每个数据集声明的权限码；数据集目录与取数不另设权限码，用策略（<see cref="ReportingPolicies"/>）
/// 查看与读取是只读操作，不进操作日志（读操作不标 <c>audited</c>）
/// </remarks>
public static class ReportingPermissions
{
    /// <summary>
    /// 查看报表（管理页）
    /// </summary>
    public const string ReportsRead = "reporting.reports.read";

    /// <summary>
    /// 新建报表
    /// </summary>
    public const string ReportsCreate = "reporting.reports.create";

    /// <summary>
    /// 修改报表（元数据与设计、恢复版本）
    /// </summary>
    public const string ReportsUpdate = "reporting.reports.update";

    /// <summary>
    /// 发布报表
    /// </summary>
    public const string ReportsPublish = "reporting.reports.publish";

    /// <summary>
    /// 启停报表
    /// </summary>
    public const string ReportsStatus = "reporting.reports.status";

    /// <summary>
    /// 删除报表
    /// </summary>
    public const string ReportsDelete = "reporting.reports.delete";

    /// <summary>
    /// 在报表中心与数据大屏查看已发布的报表
    /// </summary>
    public const string ReportsView = "reporting.reports.view";

    /// <summary>
    /// 维护平台全局报表
    /// </summary>
    public const string ReportsGlobalManage = "reporting.reports.global-manage";

    /// <summary>
    /// 全部权限描述
    /// </summary>
    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(ReportsRead, "Read reports", PermissionScope.Both, description: "View the caller's own reports and the global reports open to tenants in the report designer; the platform sees every global report."),
        new(ReportsCreate, "Create reports", PermissionScope.Both, audited: true, description: "Create reports on the caller's side; global reports also need global management."),
        new(ReportsUpdate, "Update reports", PermissionScope.Both, audited: true, description: "Edit the metadata and the draft of reports on the caller's side, and restore a published version into the draft."),
        new(ReportsPublish, "Publish reports", PermissionScope.Both, audited: true, description: "Freeze the draft of a report on the caller's side into a new published version."),
        new(ReportsStatus, "Enable or disable reports", PermissionScope.Both, audited: true, description: "Enable or disable reports on the caller's side."),
        new(ReportsDelete, "Delete reports", PermissionScope.Both, audited: true, description: "Delete disabled reports on the caller's side."),
        new(ReportsView, "View reports", PermissionScope.Both, description: "Open published reports in the report center and on data screens; every dataset of the report also needs its own permissions."),
        new(ReportsGlobalManage, "Manage global reports", PermissionScope.Platform, audited: true, description: "Maintain the platform's global reports, together with the matching create, update, publish, status or delete permission."),
    ];
}
