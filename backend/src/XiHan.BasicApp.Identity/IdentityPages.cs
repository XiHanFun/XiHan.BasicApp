// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Pages;

namespace XiHan.BasicApp.Identity;

/// <summary>
/// 身份包的页面登记
/// </summary>
/// <remarks>
/// 见方案 D4。菜单种子与前端路由从这里派生；组件路径 = 路由去前导斜杠 + <c>/index</c>
/// </remarks>
public static class IdentityPages
{
    /// <summary>
    /// 用户管理页
    /// </summary>
    public static PageDescriptor Users { get; } = new("identity.users", "/identity/users", "identity.users.title", "lucide:users", 120, IdentityPermissions.UsersRead, directory: MenuDirectories.SystemPermission);

    /// <summary>
    /// 在线用户页
    /// </summary>
    public static PageDescriptor OnlineUsers { get; } = new("identity.online-users", "/identity/online-users", "identity.online_users.title", "lucide:radio", 670, IdentityPermissions.SessionsRead, directory: MenuDirectories.SystemMonitor);

    /// <summary>
    /// 开放接口凭证管理页
    /// </summary>
    public static PageDescriptor ApiCredentials { get; } = new("identity.api-credentials", "/identity/api-credentials", "identity.api_credentials.title", "lucide:key-round", 610, IdentityPermissions.ApiCredentialsRead, directory: MenuDirectories.OpenApi);

    /// <summary>
    /// 外部主体
    /// </summary>
    public static PageDescriptor ExternalParties { get; } = new("identity.external-parties", "/identity/external-parties", "identity.external_parties.title", "lucide:handshake", 125, IdentityPermissions.ExternalPartiesRead, directory: MenuDirectories.SystemPermission);

    /// <summary>
    /// 本包全部页面
    /// </summary>
    public static IReadOnlyList<PageDescriptor> All { get; } = [Users, ExternalParties, OnlineUsers, ApiCredentials];
}
