// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 子账号的参数
/// </summary>
/// <remarks>
/// 系统参数 <see cref="ConfigKey"/> 的 JSON 值，按主账号所在的一侧取（租户建了同键参数即用租户的）；没建即缺省值，写错或超出范围即 <c>ACCESS_VALIDATION_067</c>
/// </remarks>
/// <param name="MaxPerParty">一个外部主体最多开几个子账号（0–1000），停用的也算；0 即不让新开，已有的照常使用</param>
public sealed record SubAccountSettings(int MaxPerParty = 10)
{
    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "access.sub-accounts";

    /// <summary>
    /// 子账号数的上限能设到多大
    /// </summary>
    public const int MaxPerPartyCeiling = 1000;

    /// <summary>
    /// 缺省值
    /// </summary>
    public static SubAccountSettings Default { get; } = new();

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "子账号",
        "身份认证",
        ConfigDataType.Json,
        """{"maxPerParty":10}""",
        "maxPerParty：一个外部主体的主账号最多能开几个子账号（0–1000），停用的也算，0 即不让新开。按主账号所在的一侧取，租户可建同键参数覆盖；写错的值保存时即拒绝",
        AllowTenantOverride: true,
        Order: 210,
        Accepts: static json => Parse(json) is not null);

    /// <summary>
    /// 读子账号的参数
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即缺省值
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>参数</returns>
    public static async ValueTask<Result<SubAccountSettings>> ReadAsync(InvocationContext context)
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

        // 值写坏了要让人看见，不悄悄退回缺省
        return Parse(json) is { } parsed
            ? parsed
            : Error.Validation(AccessErrors.SubAccountSettingsInvalid, AccessMessages.SubAccountSettingsInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 解析参数值
    /// </summary>
    /// <param name="json">参数值</param>
    /// <returns>不是 JSON、字段类型不对或取值越界为 <see langword="null"/></returns>
    private static SubAccountSettings? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize(json, AccessJsonContext.Default.SubAccountSettings) is { MaxPerParty: >= 0 and <= MaxPerPartyCeiling } parsed ? parsed : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
