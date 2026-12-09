// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Identity.Domain.Entities;

namespace XiHan.BasicApp.Identity.Operations.Auth;

/// <summary>
/// <c>auth.verify-two-factor</c> 的请求
/// </summary>
/// <remarks>
/// 凭 <c>auth.login</c> 发的票据提交第二步验证码。勾了记住这台设备且系统参数 <c>identity.two-factor</c> 的 <c>rememberDeviceDays</c> 大于 0 时，这台设备在期内登录免第二步（按设备 Cookie 认）
/// </remarks>
/// <param name="Ticket">两步验证票据</param>
/// <param name="Method">验证方式</param>
/// <param name="Code">验证码</param>
/// <param name="RememberDevice">是否记住这台设备</param>
public sealed record VerifyTwoFactorRequest(
    [Required, StringLength(128, MinimumLength = 1)] string Ticket,
    TwoFactorMethod Method,
    [Required, StringLength(16, MinimumLength = 1)] string Code,
    bool RememberDevice = false);
