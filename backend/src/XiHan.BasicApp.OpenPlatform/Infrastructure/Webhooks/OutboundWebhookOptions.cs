// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;

/// <summary>
/// 出站 Webhook 的配置
/// </summary>
/// <remarks>
/// 配置节 <c>BasicApp:OpenPlatform:Webhooks</c>，在特性装配时读，写错即启动失败
/// </remarks>
public sealed class OutboundWebhookOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string Section = OpenPlatformOptions.Section + ":Webhooks";

    /// <summary>
    /// 缺省的重试间隔（秒）
    /// </summary>
    public const string DefaultRetryDelaySeconds = "60,300,1800,7200,21600";

    /// <summary>
    /// 重试间隔
    /// </summary>
    /// <remarks>
    /// 第 n 次尝试失败后隔第 n 项再试，用完即不再试；首次尝试不算在内，总尝试次数是项数加一
    /// </remarks>
    public IReadOnlyList<TimeSpan> RetryDelays { get; init; } = Parse(DefaultRetryDelaySeconds);

    /// <summary>
    /// 一次请求的超时
    /// </summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <remarks>
    /// <c>RetryDelaySeconds</c> 是逗号分隔的秒数（每项 1 到 604800，至多 20 项，空串即不重试），<c>TimeoutSeconds</c> 是 1 到 120 的整数
    /// </remarks>
    /// <exception cref="ArgumentException">写错时抛出</exception>
    public static OutboundWebhookOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(Section);
        var timeout = section["TimeoutSeconds"] is { Length: > 0 } text
            ? int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) && seconds is >= 1 and <= 120
                ? seconds
                : throw new ArgumentException($"{Section}:TimeoutSeconds must be a whole number of seconds from 1 to 120, but was '{text}'.")
            : 10;
        return new OutboundWebhookOptions
        {
            RetryDelays = Parse(section["RetryDelaySeconds"] ?? DefaultRetryDelaySeconds),
            Timeout = TimeSpan.FromSeconds(timeout),
        };
    }

    private static List<TimeSpan> Parse(string value)
    {
        var delays = new List<TimeSpan>();
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var seconds) || seconds is < 1 or > 604800)
            {
                throw new ArgumentException($"{Section}:RetryDelaySeconds must list whole numbers of seconds from 1 to 604800, but has '{part}'.");
            }

            delays.Add(TimeSpan.FromSeconds(seconds));
        }

        return delays.Count <= 20 ? delays : throw new ArgumentException($"{Section}:RetryDelaySeconds allows at most 20 retries, but lists {delays.Count}.");
    }
}
