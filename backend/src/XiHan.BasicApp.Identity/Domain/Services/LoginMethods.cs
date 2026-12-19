// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.WebAuthn;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 开放的登录方式
/// </summary>
/// <remarks>
/// 系统参数 <see cref="ConfigKey"/>：方式名的 JSON 数组（<c>password</c>、<c>email</c>、<c>phone</c>、<c>passkey</c>），只认平台的（登录在进入租户之前）
/// 种子按 <see cref="Config"/> 建成内建参数（值留空、缺省值 <c>["password"]</c>），没建或值与缺省值都空即只有密码登录。密码登录总是开着，写不写都一样；邮箱 / 手机验证码登录与通行密钥列出才开，服务端照此拦
/// 通行密钥还要宿主配了 <c>XiHan:Security:WebAuthn</c>（装了框架的 WebAuthn）才算开放：没配时列出也不出现在结果里
/// 不是字符串数组或有认不出的方式名即 <c>IDENTITY_VALIDATION_021</c>：参数写错要让人看见，不悄悄当作没开
/// </remarks>
public static class LoginMethods
{
    /// <summary>
    /// 系统参数的键
    /// </summary>
    public const string ConfigKey = "identity.login-methods";

    /// <summary>
    /// 密码登录
    /// </summary>
    public const string Password = "password";

    /// <summary>
    /// 邮箱验证码登录
    /// </summary>
    public const string Email = "email";

    /// <summary>
    /// 手机验证码登录
    /// </summary>
    public const string Phone = "phone";

    /// <summary>
    /// 通行密钥登录
    /// </summary>
    public const string Passkey = "passkey";

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    /// <remarks>
    /// 不许租户覆盖：登录在进入租户之前，租户的值登录页用不上
    /// </remarks>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "登录方式",
        "身份认证",
        ConfigDataType.Array,
        """["password"]""",
        "登录页开放的方式，如 [\"password\",\"passkey\"]：password（总是开着）、email、phone、passkey（还要宿主配了 XiHan:Security:WebAuthn）；有认不出的方式名即登录配置报错",
        Order: 100);

    /// <summary>
    /// 渠道对应的方式名
    /// </summary>
    /// <param name="channel">渠道</param>
    /// <returns>方式名</returns>
    public static string Of(ContactChannel channel) => channel == ContactChannel.Email ? Email : Phone;

    /// <summary>
    /// 读开放的登录方式
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即只有密码登录；结果总以密码登录打头，其余按 <c>email</c>、<c>phone</c>、<c>passkey</c> 的顺序
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>开放的方式名</returns>
    public static async ValueTask<Result<IReadOnlyList<string>>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return Result.Success<IReadOnlyList<string>>([Password]);
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        if (!value.TryGetValue(out var json))
        {
            return Result.Success<IReadOnlyList<string>>([Password]);
        }

        // 参数写错要让人看见，不当作只开了密码登录
        if (Parse(json) is not { } listed)
        {
            return Error.Validation(IdentityErrors.LoginMethodsInvalid, IdentityMessages.LoginMethodsInvalid, MessageArguments.Of(("key", ConfigKey)));
        }

        // 宿主没配 WebAuthn，列了通行密钥也用不了，不对外列出
        if (context.Services.GetService<WebAuthnCeremonies>() is null)
        {
            listed.Remove(Passkey);
        }

        // 密码登录总在第一个，其余按固定次序，不跟着参数里的先后走
        return Result.Success<IReadOnlyList<string>>([Password, .. new[] { Email, Phone, Passkey }.Where(listed.Contains)]);
    }

    /// <summary>
    /// 解析方式名数组
    /// </summary>
    /// <param name="json">参数值</param>
    /// <returns>方式名；不是字符串数组或有认不出的方式名为 <see langword="null"/></returns>
    private static HashSet<string>? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            var listed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.String)
                {
                    return null;
                }

                // 方式名不分大小写、忽略首尾空白；有一个认不出就整条算写错
                var method = item.GetString()!.Trim().ToLowerInvariant();
                if (method is not (Password or Email or Phone or Passkey))
                {
                    return null;
                }

                listed.Add(method);
            }

            return listed;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
