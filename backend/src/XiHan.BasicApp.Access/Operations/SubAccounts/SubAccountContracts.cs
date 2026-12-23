// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Access.Operations.Permissions;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.SubAccounts;

/// <summary>
/// 只要子账号标识的请求
/// </summary>
/// <remarks>
/// 标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">子账号的用户 ID</param>
public sealed record SubAccountIdRequest([Required] Guid Id);

/// <summary>
/// <c>sub-accounts.grantable-permissions</c> 的请求（无参数）
/// </summary>
public sealed record GrantableSubAccountPermissionsRequest;

/// <summary>
/// 能勾给子账号的权限
/// </summary>
/// <param name="Items">主账号此刻自己持有的权限，管理子账号的除外，按权限码排序</param>
public sealed record GrantableSubAccountPermissionsResponse(IReadOnlyList<PermissionResponse> Items);

/// <summary>
/// 新建子账号
/// </summary>
/// <param name="UserName">登录名：3 到 64 个字符，小写字母开头，只含小写字母、数字、<c>.</c>、<c>_</c>、<c>-</c></param>
/// <param name="DisplayName">姓名：1 到 64 个字符</param>
/// <param name="Password">初始密码</param>
/// <param name="Permissions">勾给它的权限码，最多 500 个，可以一个都不勾</param>
/// <param name="LoginIpAllowList">登录 IP 白名单（每条一个 IP 或 CIDR，最多 50 条），不填即不限</param>
/// <param name="Remark">备注，可空</param>
public sealed record CreateSubAccountRequest(
    [Required, StringLength(64, MinimumLength = 3), RegularExpression("^[a-z][a-z0-9._-]*$")] string UserName,
    [Required, StringLength(64, MinimumLength = 1)] string DisplayName,
    [Required, StringLength(128, MinimumLength = 1)] string Password,
    [Required, MaxLength(500)] IReadOnlyList<string> Permissions,
    [MaxLength(ApiIpAllowList.MaxEntries)] IReadOnlyList<string>? LoginIpAllowList = null,
    [StringLength(500)] string? Remark = null) : IValidatableObject
{
    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SubAccountNames.Validate(DisplayName);
}

/// <summary>
/// 修改子账号
/// </summary>
/// <remarks>
/// 整份替换，登录名不能改。标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">子账号的用户 ID</param>
/// <param name="DisplayName">姓名：1 到 64 个字符</param>
/// <param name="Permissions">勾给它的权限码，最多 500 个；没列出的收回，角色带来的与管理员禁止的不受影响</param>
/// <param name="LoginIpAllowList">登录 IP 白名单（每条一个 IP 或 CIDR，最多 50 条），不填即不限</param>
/// <param name="Remark">备注，可空</param>
public sealed record UpdateSubAccountRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string DisplayName,
    [Required, MaxLength(500)] IReadOnlyList<string> Permissions,
    [MaxLength(ApiIpAllowList.MaxEntries)] IReadOnlyList<string>? LoginIpAllowList = null,
    [StringLength(500)] string? Remark = null) : IValidatableObject
{
    /// <inheritdoc />
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext) => SubAccountNames.Validate(DisplayName);
}

/// <summary>
/// 启用或停用子账号
/// </summary>
/// <remarks>
/// 标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">子账号的用户 ID</param>
/// <param name="IsEnabled">启用为真，停用为假</param>
public sealed record SetSubAccountStatusRequest(Guid Id, bool IsEnabled);

/// <summary>
/// 重置子账号的密码
/// </summary>
/// <remarks>
/// 标识由路由值 <c>{id}</c> 绑定
/// </remarks>
/// <param name="Id">子账号的用户 ID</param>
/// <param name="NewPassword">新密码，按密码规则核对</param>
public sealed record ResetSubAccountPasswordRequest(Guid Id, [Required, StringLength(128, MinimumLength = 1)] string NewPassword);

/// <summary>
/// 一个子账号
/// </summary>
/// <param name="Id">用户 ID</param>
/// <param name="UserName">登录名</param>
/// <param name="DisplayName">姓名</param>
/// <param name="Status">状态</param>
/// <param name="TwoFactorEnabled">是否开启了双因素</param>
/// <param name="LoginIpAllowList">登录 IP 白名单（IP 或 CIDR），空即不限</param>
/// <param name="Remark">备注</param>
/// <param name="LastLoginAt">最近登录时间（UTC），没登录过为空</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
public sealed record SubAccountResponse(Guid Id, string UserName, string DisplayName, UserStatus Status, bool TwoFactorEnabled, IReadOnlyList<string> LoginIpAllowList, string? Remark, DateTimeOffset? LastLoginAt, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 由用户与账号安全组装
    /// </summary>
    /// <param name="user">用户</param>
    /// <param name="security">账号安全；没有即按没开双因素、不限 IP</param>
    /// <returns>子账号的回答</returns>
    public static SubAccountResponse From(SysUser user, SysUserSecurity? security)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new SubAccountResponse(user.Id, user.UserName, user.DisplayName, user.Status, security?.TwoFactorEnabled == true, LoginIpAllowListService.EntriesOf(security), user.Remark, user.LastLoginAt, user.CreatedAt);
    }
}

/// <summary>
/// 列表里的一个子账号
/// </summary>
/// <param name="Id">用户 ID</param>
/// <param name="UserName">登录名</param>
/// <param name="DisplayName">姓名</param>
/// <param name="Status">状态</param>
/// <param name="PermissionCount">此刻真正能用的权限数（角色带来的也算，主账号没有的不算）</param>
/// <param name="TwoFactorEnabled">是否开启了双因素</param>
/// <param name="LoginIpAllowList">登录 IP 白名单（IP 或 CIDR），空即不限</param>
/// <param name="Remark">备注</param>
/// <param name="LastLoginAt">最近登录时间（UTC），没登录过为空</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
public sealed record SubAccountListItemResponse(Guid Id, string UserName, string DisplayName, UserStatus Status, int PermissionCount, bool TwoFactorEnabled, IReadOnlyList<string> LoginIpAllowList, string? Remark, DateTimeOffset? LastLoginAt, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 由子账号与权限数组装
    /// </summary>
    /// <param name="account">子账号</param>
    /// <param name="permissionCount">此刻真正能用的权限数</param>
    /// <returns>列表行</returns>
    public static SubAccountListItemResponse From(SubAccountResponse account, int permissionCount)
    {
        ArgumentNullException.ThrowIfNull(account);
        return new SubAccountListItemResponse(account.Id, account.UserName, account.DisplayName, account.Status, permissionCount, account.TwoFactorEnabled, account.LoginIpAllowList, account.Remark, account.LastLoginAt, account.CreatedAt);
    }
}

/// <summary>
/// 一个子账号与它的权限
/// </summary>
/// <remarks>
/// 三份权限码互不重叠，都在主账号此刻能勾的范围里
/// </remarks>
/// <param name="Account">子账号</param>
/// <param name="Permissions">直接勾给它的，可以改</param>
/// <param name="InheritedPermissions">管理员挂的角色或别人的委托带来的，不能在这里改</param>
/// <param name="DeniedPermissions">管理员对这个账号明确禁止的，不能勾</param>
public sealed record SubAccountDetailResponse(SubAccountResponse Account, IReadOnlyList<string> Permissions, IReadOnlyList<string> InheritedPermissions, IReadOnlyList<string> DeniedPermissions);

/// <summary>
/// 子账号姓名的校验
/// </summary>
internal static class SubAccountNames
{
    /// <summary>
    /// 核对姓名不全是空白
    /// </summary>
    /// <param name="displayName">姓名</param>
    /// <returns>全是空白时给出一条字段错误</returns>
    public static IEnumerable<ValidationResult> Validate(string displayName)
    {
        // 全是空白的姓名能过长度约束，在这里拦下
        if (string.IsNullOrWhiteSpace(displayName))
        {
            yield return new ValidationResult(IdentityMessages.DisplayNameBlank.L(), [nameof(CreateSubAccountRequest.DisplayName)]);
        }
    }
}
