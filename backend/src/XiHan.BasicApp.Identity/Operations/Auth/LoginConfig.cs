// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure.External;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.Auth;

/// <summary>
/// 取登录页配置
/// </summary>
/// <remarks>
/// 匿名只读操作，登记在架构测试的匿名白名单。<c>GET /api/auth:login-config</c>。登录页据此决定显示哪些入口、要不要图形验证码、出不出注册入口
/// 开放的登录方式与密码规则取系统参数（<see cref="LoginMethods"/>、<see cref="PasswordSettings"/>），参数写错即失败
/// </remarks>
/// <param name="options">身份配置</param>
/// <param name="external">第三方登录配置（登录页上的提供方）</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http)]
public sealed class LoginConfig(IdentityOptions options, ExternalLoginOptions external) : IOperation<LoginConfigRequest, LoginConfigResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.login-config";

    /// <summary>
    /// 密码登录的方式名
    /// </summary>
    public const string PasswordMethod = LoginMethods.Password;

    /// <inheritdoc />
    public async ValueTask<Result<LoginConfigResponse>> HandleAsync(LoginConfigRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 参数写错就让登录页报错，不悄悄换成缺省值
        var methods = await LoginMethods.ReadAsync(context).ConfigureAwait(false);
        if (!methods.TryGetValue(out var open))
        {
            return methods.Error!;
        }

        var password = await PasswordSettings.ReadAsync(context).ConfigureAwait(false);
        if (!password.TryGetValue(out var settings))
        {
            return password.Error!;
        }

        // 第三方登录总开关关着就不给提供方，登录页不显示那些入口
        return new LoginConfigResponse(open, external.Enabled ? [.. external.Providers.Select(static p => new LoginProviderResponse(p.Name, p.DisplayName, p.Type))] : [], options.CaptchaEnabled, options.SelfRegistrationEnabled, PasswordPolicyResponse.From(settings));
    }
}
