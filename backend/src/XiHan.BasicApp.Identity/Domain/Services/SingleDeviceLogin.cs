// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Domain.Services;

/// <summary>
/// 单设备登录的总开关
/// </summary>
/// <remarks>
/// 系统参数 <see cref="ConfigKey"/>，只认平台的（账号跨租户、登录在进入租户之前）；没建即关
/// 打开后所有账号登录时只留最新的一个会话，没有例外；账号自己的「允许多端登录」与「最大登录设备数」不起作用、但值留着，关掉后照旧按它们算（<see cref="UserAccountService.SurplusOf"/>）
/// 从下一次登录起生效：打开时已经在多处登录的会话不动，等这个账号再登录才挤掉。模仿会话不算设备
/// 写错的值经参数配置保存时即拒绝（<c>SETTINGS_VALIDATION_002</c>）；库里的值仍不对（手工改库）即 <c>IDENTITY_VALIDATION_035</c>，登录失败
/// </remarks>
public static class SingleDeviceLogin
{
    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "identity.single-device";

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "单设备登录",
        "身份认证",
        ConfigDataType.Boolean,
        "false",
        "true：所有账号只保留最新的一处登录，后登录的挤掉先登录的，电脑与手机各算一处；用户管理里的「允许多端登录」与「最大登录设备数」不起作用，但会保留。false：按每个账号自己的设置。从下一次登录起生效，已经在多处登录的不会马上下线。只认平台的",
        Order: 105);

    /// <summary>
    /// 读总开关
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即关
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>打开为真；参数读不出或值不是 <c>true</c>、<c>false</c> 为失败</returns>
    public static async ValueTask<Result<bool>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没装 Settings 就没有参数可读，按关算
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return false;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 参数没建，同样按关算
        if (!value.TryGetValue(out var text))
        {
            return false;
        }

        // 值写错了要报错，不能当作没开：那样限制会不声不响地失效
        return text switch
        {
            "true" => true,
            "false" => false,
            _ => Error.Validation(IdentityErrors.SingleDeviceInvalid, IdentityMessages.SingleDeviceInvalid, MessageArguments.Of(("key", ConfigKey))),
        };
    }
}
