// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Identity;

/// <summary>
/// 身份包的权限码
/// </summary>
/// <remarks>
/// 格式为 <c>identity.&lt;资源&gt;.&lt;动作&gt;</c>。操作的 <c>Permission</c> 引用这里的常量，权限目录种子从 <see cref="All"/> 派生
/// </remarks>
public static class IdentityPermissions
{
    /// <summary>
    /// 读用户：<c>users.get</c>、<c>users.list</c>、<c>users.detail</c>
    /// </summary>
    public const string UsersRead = "identity.users.read";

    /// <summary>
    /// 创建用户：<c>users.create</c>
    /// </summary>
    public const string UsersCreate = "identity.users.create";

    /// <summary>
    /// 修改用户资料：<c>users.update</c>
    /// </summary>
    public const string UsersUpdate = "identity.users.update";

    /// <summary>
    /// 删除用户：<c>users.delete</c>
    /// </summary>
    public const string UsersDelete = "identity.users.delete";

    /// <summary>
    /// 锁定与解锁用户：<c>users.lock</c>、<c>users.unlock</c>
    /// </summary>
    public const string UsersLock = "identity.users.lock";

    /// <summary>
    /// 启用与停用用户：<c>users.enable</c>、<c>users.disable</c>
    /// </summary>
    public const string UsersDisable = "identity.users.disable";

    /// <summary>
    /// 重置用户密码：<c>users.reset-password</c>
    /// </summary>
    public const string UsersResetPassword = "identity.users.reset-password";

    /// <summary>
    /// 重置用户的双因素：<c>users.reset-two-factor</c>
    /// </summary>
    public const string UsersResetTwoFactor = "identity.users.reset-two-factor";

    /// <summary>
    /// 设置用户的登录策略：<c>users.set-login-policy</c>
    /// </summary>
    public const string UsersLoginPolicy = "identity.users.login-policy";

    /// <summary>
    /// 模仿登录
    /// </summary>
    /// <remarks>
    /// 用于 <c>impersonation.start</c>、<c>impersonation.candidates</c>（结束模仿是自助操作）
    /// </remarks>
    public const string ImpersonationStart = "identity.impersonation.start";

    /// <summary>
    /// 查看在线用户：<c>sessions.list</c>、<c>sessions.summary</c>
    /// </summary>
    public const string SessionsRead = "identity.sessions.read";

    /// <summary>
    /// 强制下线：<c>sessions.revoke</c>
    /// </summary>
    public const string SessionsRevoke = "identity.sessions.revoke";

    /// <summary>
    /// 查看开放接口凭证：<c>api-credentials.list</c>
    /// </summary>
    public const string ApiCredentialsRead = "identity.api-credentials.read";

    /// <summary>
    /// 管理开放接口凭证：<c>api-credentials.set-rate-limit</c>、<c>api-credentials.set-status</c>
    /// </summary>
    public const string ApiCredentialsUpdate = "identity.api-credentials.update";

    /// <summary>
    /// 查看外部主体与它们的账号
    /// </summary>
    public const string ExternalPartiesRead = "identity.external-parties.read";

    /// <summary>
    /// 新建外部主体：<c>external-parties.create</c>
    /// </summary>
    public const string ExternalPartiesCreate = "identity.external-parties.create";

    /// <summary>
    /// 修改、启停外部主体与管理它的账号
    /// </summary>
    public const string ExternalPartiesUpdate = "identity.external-parties.update";

    /// <summary>
    /// 删除外部主体：<c>external-parties.delete</c>
    /// </summary>
    public const string ExternalPartiesDelete = "identity.external-parties.delete";

    /// <summary>
    /// 本包全部权限的描述
    /// </summary>
    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(UsersRead, "Read users", PermissionScope.Both, description: "View users and external members of the current tenant, with their security state, today's activity and current session."),
        new(UsersCreate, "Create users", PermissionScope.Both, audited: true, description: "Create users in the current tenant."),
        new(UsersUpdate, "Update users", PermissionScope.Both, audited: true, description: "Edit user profiles of the current tenant."),
        new(UsersDelete, "Delete users", PermissionScope.Both, audited: true, description: "Delete users of the current tenant."),
        new(UsersLock, "Lock users", PermissionScope.Both, audited: true, description: "Lock and unlock users of the current tenant."),
        new(UsersDisable, "Disable users", PermissionScope.Both, audited: true, description: "Enable and disable users of the current tenant; disabling revokes their sessions and blocks sign-in."),
        new(UsersResetPassword, "Reset passwords", PermissionScope.Both, audited: true, description: "Reset user passwords; the user must change the password at next sign-in."),
        new(UsersResetTwoFactor, "Reset two-factor", PermissionScope.Both, audited: true, description: "Clear a user's two-factor methods and authenticator key so they can sign in with the password and enroll again."),
        new(UsersLoginPolicy, "Set login policies", PermissionScope.Both, audited: true, description: "Decide whether a user may sign in on several devices and how many (applies from their next sign-in), and their sign-in IP allow-list (applies at once)."),
        new(ImpersonationStart, "Impersonate users", PermissionScope.Both, audited: true, description: "Sign in as another user of the current tenant (platform: any tenant) to troubleshoot on their behalf."),
        new(SessionsRead, "Read online users", PermissionScope.Both, description: "View the active sessions of the current tenant with device, address and realtime presence."),
        new(SessionsRevoke, "Force sign-out", PermissionScope.Both, audited: true, description: "Revoke active sessions of the current tenant; the signed-out clients are notified in real time."),
        new(ApiCredentialsRead, "Read API credentials", PermissionScope.Both, description: "View the open API credentials of users registered in the current tenant, with their call quotas."),
        new(ApiCredentialsUpdate, "Manage API credentials", PermissionScope.Both, audited: true, description: "Set call quotas and enable or disable open API credentials of users registered in the current tenant."),
        new(ExternalPartiesRead, "Read external parties", PermissionScope.Both, description: "View external parties (customers, partners, suppliers) of the current side and their accounts."),
        new(ExternalPartiesCreate, "Create external parties", PermissionScope.Both, audited: true, description: "Create external parties."),
        new(ExternalPartiesUpdate, "Update external parties", PermissionScope.Both, audited: true, description: "Edit and enable or disable external parties, attach and detach their accounts and choose the master account."),
        new(ExternalPartiesDelete, "Delete external parties", PermissionScope.Both, audited: true, description: "Delete external parties that no longer have accounts."),
    ];
}
