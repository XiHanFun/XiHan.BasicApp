// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Domain.Services;

/// <summary>
/// 开放接口凭证的缺省额度
/// </summary>
/// <remarks>
/// 系统参数 <see cref="ConfigKey"/> 的 JSON 值，租户可以覆盖（按签名调用落在的那一侧读）；没建即不限
/// 管理员在凭证管理里单独设了额度的凭证不看它；写错的值保存时即拒绝，库里的值仍不对（手工改库）即 <c>OPENPLATFORM_VALIDATION_015</c>，签名调用失败
/// </remarks>
public static class ApiCredentialRateLimitSettings
{
    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "openplatform.api-credential-rate-limit";

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "开放接口凭证的缺省额度",
        "开放平台",
        ConfigDataType.Json,
        """{"permits":0,"periodSeconds":60}""",
        "每个开放接口凭证每 periodSeconds 秒最多调用 permits 次（permits 为 0 即不限，最多 1000000；periodSeconds 1 到 86400），超出返回 429 并带 Retry-After。管理员在开放接口凭证管理里单独设过额度的凭证不看这里。按凭证计数，多实例共用",
        AllowTenantOverride: true,
        Order: 610,
        Accepts: static json => Parse(json) is not null);

    /// <summary>
    /// 读缺省额度
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即不限；不是 JSON 或取值越界即失败
    /// </remarks>
    /// <param name="context">调用上下文（决定读哪一侧的参数）</param>
    /// <returns>额度；库里的值不合规即 <c>OPENPLATFORM_VALIDATION_015</c></returns>
    public static async ValueTask<Result<ApiCredentialRateLimit>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没装 Settings 就没有地方设额度，不限
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return ApiCredentialRateLimit.Unlimited;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 参数没建同样不限
        if (!value.TryGetValue(out var json))
        {
            return ApiCredentialRateLimit.Unlimited;
        }

        // 值被手工改坏了就报错，不当成不限放行
        return Parse(json) is { } parsed
            ? parsed
            : Error.Validation(OpenPlatformErrors.ApiRateLimitConfigInvalid, OpenPlatformMessages.ApiRateLimitConfigInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 解析参数值
    /// </summary>
    /// <param name="json">参数值</param>
    /// <returns>额度；不是 JSON、缺项或越界为 <see langword="null"/></returns>
    public static ApiCredentialRateLimit? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            // 须是带 permits 与 periodSeconds 两个整数的对象
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("permits", out var permits) || permits.ValueKind != JsonValueKind.Number || !permits.TryGetInt32(out var permitCount)
                || !root.TryGetProperty("periodSeconds", out var period) || period.ValueKind != JsonValueKind.Number || !period.TryGetInt32(out var periodSeconds))
            {
                return null;
            }

            // 写法对了还要看取值在不在范围内
            var limit = new ApiCredentialRateLimit(permitCount, periodSeconds);
            return limit.IsValid ? limit : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
