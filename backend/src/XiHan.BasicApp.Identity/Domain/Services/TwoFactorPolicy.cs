// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 强制双因素的策略
/// </summary>
/// <remarks>
/// 系统参数 <see cref="ConfigKey"/> 的 JSON 值，只认平台的（账号跨租户、登录在进入租户之前）；没建即缺省值：谁都不强制
/// 全员要求之外，可以只要求外部账号、某些类别的外部账号，角色上也可以单独要求（Access 实现 <c>ITwoFactorRequirement</c>，按登录进入的那一侧生效的角色算），有一个要求即算要求（<see cref="TwoFactorEnforcement"/>）
/// 要求而账号没开双因素时，会话一开即锁定（<c>TwoFactorEnrollmentRequired</c>），只放行开启双因素那几步与退出登录，开好即解锁；要求时本人也不能关掉最后一种方式。模仿会话不锁
/// 写错的值经参数配置保存时即拒绝（<c>SETTINGS_VALIDATION_011</c>）；库里的值仍不对（手工改库）即 <c>IDENTITY_VALIDATION_029</c>，登录失败
/// </remarks>
/// <param name="RequiredForAll">是否所有账号都必须开启</param>
/// <param name="RequiredForExternal">是否所有外部账号都必须开启</param>
/// <param name="RequiredCategories">必须开启的外部主体类别</param>
public sealed record TwoFactorPolicy(bool RequiredForAll = false, bool RequiredForExternal = false, IReadOnlyList<string>? RequiredCategories = null)
{
    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "identity.two-factor";

    /// <summary>
    /// 缺省值
    /// </summary>
    /// <remarks>
    /// 谁都不强制
    /// </remarks>
    public static TwoFactorPolicy Default { get; } = new();

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "强制双因素",
        "身份认证",
        ConfigDataType.Json,
        """{"requiredForAll":false}""",
        "requiredForAll：打开后所有账号都必须开启双因素，没开的账号登录后先开好才能继续，开着的不能关掉最后一种方式。requiredForExternal：所有外部账号都必须开启；requiredCategories：这些类别的外部主体下的账号必须开启（类别编码的数组）。只对部分员工要求时在角色上勾选「要求开启双因素」。只认平台的，写错的值保存时即拒绝",
        Order: 115,
        Accepts: static json => Parse(json) is not null);

    /// <summary>
    /// 读策略
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即缺省值；不是 JSON 或取值越界即失败
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>策略</returns>
    public static async ValueTask<Result<TwoFactorPolicy>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return Default;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        if (!value.TryGetValue(out var json))
        {
            return Default;
        }

        return Parse(json) is { } parsed
            ? parsed
            : Error.Validation(IdentityErrors.TwoFactorPolicyInvalid, IdentityMessages.TwoFactorPolicyInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 解析参数值
    /// </summary>
    /// <returns>不是 JSON 或字段类型不对为 <see langword="null"/></returns>
    private static TwoFactorPolicy? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, IdentityJsonContext.Default.TwoFactorPolicy);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
