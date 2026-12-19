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
/// 「记住此设备」也在这里：开了双因素的账号过完第二步可以勾选，期内这台设备登录免第二步（<c>UserDevices</c>）；二次验证保护的敏感操作照样要验
/// 写错的值经参数配置保存时即拒绝（<c>SETTINGS_VALIDATION_011</c>）；库里的值仍不对（手工改库）即 <c>IDENTITY_VALIDATION_029</c>，登录失败
/// </remarks>
/// <param name="RequiredForAll">是否所有账号都必须开启</param>
/// <param name="RequiredForExternal">是否所有外部账号都必须开启</param>
/// <param name="RequiredCategories">必须开启的外部主体类别</param>
/// <param name="RememberDeviceDays">第二步之后记住这台设备的天数（0 即不提供，最多 365）</param>
public sealed record TwoFactorPolicy(bool RequiredForAll = false, bool RequiredForExternal = false, IReadOnlyList<string>? RequiredCategories = null, int RememberDeviceDays = TwoFactorPolicy.DefaultRememberDeviceDays)
{
    /// <summary>
    /// 记住设备的缺省天数
    /// </summary>
    public const int DefaultRememberDeviceDays = 30;

    /// <summary>
    /// 记住设备的天数上限
    /// </summary>
    public const int MaxRememberDeviceDays = 365;

    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "identity.two-factor";

    /// <summary>
    /// 缺省值
    /// </summary>
    /// <remarks>
    /// 谁都不强制，第二步之后可以记住设备 30 天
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
        """{"requiredForAll":false,"rememberDeviceDays":30}""",
        "requiredForAll：打开后所有账号都必须开启双因素，没开的账号登录后先开好才能继续，开着的不能关掉最后一种方式。requiredForExternal：所有外部账号都必须开启；requiredCategories：这些类别的外部主体下的账号必须开启（类别编码的数组）。只对部分员工要求时在角色上勾选「要求开启双因素」。rememberDeviceDays：过完第二步可以勾选记住这台设备的天数（0–365，0 即不提供），期内这台设备登录免第二步，敏感操作的二次验证照样要验；调短即对已记住的设备生效，改密、开关双因素后全部作废。只认平台的，写错的值保存时即拒绝",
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
        // 没装 Settings 就没有参数可读，取缺省值
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return Default;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 参数没建，同样取缺省值
        if (!value.TryGetValue(out var json))
        {
            return Default;
        }

        // 值写错了要报错，不能当缺省值用：那样强制双因素会不声不响地失效
        return Parse(json) is { } parsed
            ? parsed
            : Error.Validation(IdentityErrors.TwoFactorPolicyInvalid, IdentityMessages.TwoFactorPolicyInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 解析参数值
    /// </summary>
    /// <param name="json">参数值的 JSON 文本</param>
    /// <returns>不是 JSON、字段类型不对或天数越界为 <see langword="null"/></returns>
    private static TwoFactorPolicy? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, IdentityJsonContext.Default.TwoFactorPolicy) is { RememberDeviceDays: >= 0 and <= MaxRememberDeviceDays } policy ? policy : null;
        }
        catch (JsonException)
        {
            // 不是 JSON 或字段类型对不上，与天数越界一样算写错
            return null;
        }
    }
}
