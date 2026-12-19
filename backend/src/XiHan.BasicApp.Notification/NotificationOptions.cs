// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.Notification;

/// <summary>
/// 通知包的选项（<c>BasicApp:Notification</c>）
/// </summary>
public sealed class NotificationOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string Section = "BasicApp:Notification";

    /// <summary>
    /// 发送循环的轮询间隔（缺省 5 秒）
    /// </summary>
    /// <remarks>
    /// 有新记录时提前唤醒
    /// </remarks>
    public TimeSpan DispatchInterval { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 失败后重试的基础间隔（缺省 30 秒）
    /// </summary>
    /// <remarks>
    /// 第 n 次失败后等 n 倍
    /// </remarks>
    public TimeSpan RetryDelay { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 每条记录最多尝试的次数（缺省 3）
    /// </summary>
    public int MaxAttempts { get; init; } = 3;

    /// <summary>
    /// 发送中超过这么久还没结果即视为进程中断、改回排队中（缺省 10 分钟）
    /// </summary>
    public TimeSpan StuckAfter { get; init; } = TimeSpan.FromMinutes(10);

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <param name="configuration">配置</param>
    /// <returns>选项</returns>
    public static NotificationOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(Section);
        var defaults = new NotificationOptions();
        // 没写、格式不对或取值不合理（轮询间隔为 0、次数不是正数等）的项都用缺省值
        return new NotificationOptions
        {
            DispatchInterval = TimeSpan.TryParse(section[nameof(DispatchInterval)], out var interval) && interval > TimeSpan.Zero ? interval : defaults.DispatchInterval,
            RetryDelay = TimeSpan.TryParse(section[nameof(RetryDelay)], out var delay) && delay >= TimeSpan.Zero ? delay : defaults.RetryDelay,
            MaxAttempts = int.TryParse(section[nameof(MaxAttempts)], out var attempts) && attempts > 0 ? attempts : defaults.MaxAttempts,
            StuckAfter = TimeSpan.TryParse(section[nameof(StuckAfter)], out var stuck) && stuck > TimeSpan.Zero ? stuck : defaults.StuckAfter,
        };
    }
}
