// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Plugins;

/// <summary>
/// 插件模块的权限码
/// </summary>
/// <remarks>
/// 管理插件的码只在平台一侧：插件进程全平台共用，租户只经套餐与角色使用插件贡献的功能，不管理插件本身
/// 插件审批的码两侧都有：作为回调批准给插件主体，租户里的回调还要过套餐门控。读之外的都进操作日志
/// </remarks>
public static class PluginsPermissions
{
    /// <summary>
    /// 查看插件
    /// </summary>
    public const string PluginsRead = "plugins.plugins.read";

    /// <summary>
    /// 核对与安装插件包
    /// </summary>
    public const string PluginsInstall = "plugins.plugins.install";

    /// <summary>
    /// 启用与停用插件
    /// </summary>
    public const string PluginsUpdate = "plugins.plugins.update";

    /// <summary>
    /// 批准插件申请的授予
    /// </summary>
    public const string PluginsGrant = "plugins.plugins.grant";

    /// <summary>
    /// 卸载插件
    /// </summary>
    public const string PluginsDelete = "plugins.plugins.delete";

    /// <summary>
    /// 插件发起自己审批业务的单据审批（回调）
    /// </summary>
    public const string PluginApprovalsStart = "plugins.plugin-approvals.start";

    /// <summary>
    /// 插件撤回自己审批业务的单据审批（回调）
    /// </summary>
    public const string PluginApprovalsWithdraw = "plugins.plugin-approvals.withdraw";

    /// <summary>
    /// 全部权限描述
    /// </summary>
    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(PluginsRead, "Read plugins", PermissionScope.Platform, description: "View installed plugins, their contributions, approved grants and versions."),
        new(PluginsInstall, "Install plugins", PermissionScope.Platform, audited: true, description: "Inspect uploaded plugin packages and install them with the approved grants."),
        new(PluginsUpdate, "Enable plugins", PermissionScope.Platform, audited: true, description: "Enable or disable installed plugins; enabling loads the plugin on every node."),
        new(PluginsGrant, "Grant plugins", PermissionScope.Platform, audited: true, description: "Change the grants approved for an installed plugin."),
        new(PluginsDelete, "Uninstall plugins", PermissionScope.Platform, audited: true, description: "Uninstall plugins together with their versions and grants."),
        new(PluginApprovalsStart, "Start plugin approvals", PermissionScope.Both, audited: true, description: "Lets a plugin start approvals of the documents of its own approval businesses; grant it to plugins as a callback."),
        new(PluginApprovalsWithdraw, "Withdraw plugin approvals", PermissionScope.Both, audited: true, description: "Lets a plugin withdraw the running approvals of the documents of its own approval businesses; grant it to plugins as a callback."),
    ];
}
