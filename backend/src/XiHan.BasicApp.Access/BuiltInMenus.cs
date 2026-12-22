// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts.Pages;

namespace XiHan.BasicApp.Access;

/// <summary>
/// 内置的目录、外链与内嵌节点
/// </summary>
/// <remarks>
/// 运营在菜单管理里能改的字段都在这里，每个节点逐项写明首写时的值，没有缺省值
/// </remarks>
/// <param name="Code">节点编码（<c>custom.&lt;名&gt;</c>）</param>
/// <param name="Kind">种类：目录、外链或内嵌</param>
/// <param name="TitleKey">标题文案键（运营没改标题时按语言取）</param>
/// <param name="Icon">图标</param>
/// <param name="Order">排序号</param>
/// <param name="ParentCode">所属目录的节点编码，顶层为空</param>
/// <param name="ExternalUrl">外部地址（外链与内嵌），目录为空</param>
/// <param name="Permission">所需权限码，没有这个权限的看不到它与它的下级；为空即登录可见</param>
/// <param name="IsVisible">是否在导航里显示；隐藏的目录只是自己不显示，下级照常显示</param>
/// <param name="KeepAlive">页面标签是否参与缓存（内嵌才有标签）</param>
/// <param name="IsAffix">是否固定在标签栏（内嵌才有标签）</param>
/// <param name="Status">启停状态；停用的连同下级对所有角色都不下发，菜单管理里照常列出、可再启用</param>
/// <param name="Badge">徽标，为空即不显示</param>
public sealed record BuiltInMenu(string Code, MenuKind Kind, string TitleKey, string Icon, int Order, string? ParentCode, string? ExternalUrl, string? Permission, bool IsVisible, bool KeepAlive, bool IsAffix, MenuStatus Status, MenuBadge? Badge);

/// <summary>
/// 内置的运营节点：页面登记指到的目录与帮助中心的文档和外链
/// </summary>
/// <remarks>
/// 目录见 <see cref="MenuDirectories"/>，帮助中心是官方文档（内嵌）与 GitHub、Gitee 外链。种类与运营建的一样（可改、可停用、可删），种子 <c>access.menus</c> 只首写：写过一次之后不再碰，删掉的也不补。上级目录排在它的下级之前，种子按顺序写才找得到上级
/// </remarks>
public static class BuiltInMenus
{
    /// <summary>
    /// 全部内置节点（目录排在它的外链之前）
    /// </summary>
    public static IReadOnlyList<BuiltInMenu> All { get; } =
    [
        new(MenuDirectories.AiCenter, MenuKind.Directory, "menu.ai_center", "lucide:brain-circuit", 100, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: new MenuBadge("new", "brand")),
        new(MenuDirectories.WorkflowCenter, MenuKind.Directory, "menu.workflow_center", "lucide:workflow", 200, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.IntegrationCenter, MenuKind.Directory, "menu.integration_center", "lucide:plug-zap", 300, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.PushService, MenuKind.Directory, "menu.push_service", "lucide:bell-ring", 600, ParentCode: MenuDirectories.IntegrationCenter, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.OpenApi, MenuKind.Directory, "menu.open_api", "lucide:plug", 610, ParentCode: MenuDirectories.IntegrationCenter, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.MessageCenter, MenuKind.Directory, "menu.message_center", "lucide:mails", 400, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.TenantManagement, MenuKind.Directory, "menu.tenant_management", "lucide:building-2", 500, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.SystemManagement, MenuKind.Directory, "menu.system_management", "lucide:settings", 600, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.SystemPermission, MenuKind.Directory, "menu.system_permission", "lucide:shield-check", 100, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.SystemSettings, MenuKind.Directory, "menu.system_settings", "lucide:sliders-horizontal", 200, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.SystemServices, MenuKind.Directory, "menu.system_services", "lucide:server-cog", 300, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.SystemMonitor, MenuKind.Directory, "menu.system_monitor", "lucide:activity", 400, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.SystemLogs, MenuKind.Directory, "menu.system_logs", "lucide:scroll-text", 500, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.FileServices, MenuKind.Directory, "menu.file_services", "lucide:folder-cog", 600, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.PrintServices, MenuKind.Directory, "menu.print_services", "lucide:printer-check", 650, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.ReportDevelopment, MenuKind.Directory, "menu.report_development", "lucide:chart-area", 660, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.OnlineDev, MenuKind.Directory, "menu.online_dev", "lucide:code", 700, ParentCode: MenuDirectories.SystemManagement, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.PluginApps, MenuKind.Directory, "menu.plugin_apps", "lucide:puzzle", 1000, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new(MenuDirectories.About, MenuKind.Directory, "menu.about", "lucide:info", 1100, ParentCode: null, ExternalUrl: null, Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new("custom.about-docs", MenuKind.Embed, "menu.about_docs", "lucide:book-open-text", 1120, ParentCode: MenuDirectories.About, ExternalUrl: "https://basicapp.docs.xihanfun.com/", Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new("custom.about-github", MenuKind.Link, "menu.about_github", "lucide:github", 1130, ParentCode: MenuDirectories.About, ExternalUrl: "https://github.com/XiHanFun/XiHan.BasicApp", Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
        new("custom.about-gitee", MenuKind.Link, "menu.about_gitee", "lucide:git-branch", 1140, ParentCode: MenuDirectories.About, ExternalUrl: "https://gitee.com/XiHanFun/XiHan.BasicApp", Permission: null, IsVisible: true, KeepAlive: false, IsAffix: false, Status: MenuStatus.Active, Badge: null),
    ];
}
