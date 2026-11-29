// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Operations.Users;

namespace XiHan.BasicApp.Identity.Operations.Auth;

/// <summary>
/// 登录与刷新的响应：访问令牌（HS256 JWT）、不透明的刷新令牌与会话信息
/// </summary>
/// <param name="AccessToken">访问令牌，放 <c>Authorization: Bearer</c></param>
/// <param name="AccessExpiresAt">访问令牌过期时间（UTC）</param>
/// <param name="RefreshToken">刷新令牌；每次刷新轮换，旧的立即失效</param>
/// <param name="RefreshExpiresAt">刷新令牌（会话）过期时间（UTC）</param>
/// <param name="SessionId">会话 ID（令牌的 <c>sid</c>）</param>
/// <param name="TenantId">当前租户；平台账号为 <see langword="null"/></param>
/// <param name="MustChangePassword">本会话是否因为要先改密而锁定（系统参数 <c>identity.password</c> 打开时，密码由他人设置的账号用密码登录才会）；锁定期间只放行 <c>profile.change-password</c> 与注销</param>
/// <param name="User">用户资料</param>
/// <param name="TenantName">当前租户的显示名；平台为 <see langword="null"/></param>
/// <param name="ImpersonatorUserName">模仿会话的发起人登录名；普通会话为 <see langword="null"/></param>
/// <param name="TwoFactorEnrollmentRequired">本会话是否因为要先开启双因素而锁定（系统参数 <c>identity.two-factor</c> 或角色要求、账号还没开时）；锁定期间只放行开启双因素那几步、个人资料与注销</param>
public sealed record TokenResponse(
    string AccessToken,
    DateTimeOffset AccessExpiresAt,
    string RefreshToken,
    DateTimeOffset RefreshExpiresAt,
    Guid SessionId,
    string? TenantId,
    bool MustChangePassword,
    UserResponse User,
    string? TenantName = null,
    string? ImpersonatorUserName = null,
    bool TwoFactorEnrollmentRequired = false);
