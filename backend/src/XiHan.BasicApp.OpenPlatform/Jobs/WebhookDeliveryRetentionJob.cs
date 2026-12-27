// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.OpenPlatform.Jobs;

/// <summary>
/// 投递记录保留清理：删除早于保留期的 Webhook 投递
/// </summary>
/// <remarks>
/// 保留天数读平台参数 <see cref="RetentionDaysConfigKey"/>，没建即 <see cref="DefaultRetentionDays"/>；清理的步骤见 <see cref="WebhookRetentionJob{TRecord}"/>
/// 两侧的投递都在平台库，按入队时间删；还在等待的不删，结束之后下一轮再删，免得轮到它时找不到记录
/// </remarks>
/// <param name="readers">参数读取（没装 Settings 即用缺省值）</param>
/// <param name="sides">各侧，写失败原因用</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed class WebhookDeliveryRetentionJob(IEnumerable<IConfigValueReader> readers, TenantSides sides, IServiceScopeFactory scopes, TimeProvider clock, ILogger<WebhookDeliveryRetentionJob> logger)
    : WebhookRetentionJob<SysWebhookDelivery>(readers, sides, scopes, clock, logger)
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "openplatform.webhook-deliveries.cleanup";

    /// <summary>
    /// 保留天数的参数键
    /// </summary>
    public const string RetentionDaysConfigKey = "openplatform.webhook-deliveries.retention-days";

    /// <summary>
    /// 缺省保留天数
    /// </summary>
    public const int DefaultRetentionDays = 30;

    /// <summary>
    /// 每天 04:15
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("15 4 * * *");

    /// <summary>
    /// 保留天数内建参数的元数据
    /// </summary>
    public static ConfigDescriptor RetentionDaysConfig { get; } = new(
        RetentionDaysConfigKey,
        "Webhook 投递记录保留天数",
        "开放平台",
        ConfigDataType.Number,
        "30",
        "出站 Webhook 投递记录保留的天数（1–3650 的整数），保留清理作业按入队时间删掉更早的（还在等待的除外）；只认平台的，写错即清理失败",
        Order: 610);

    /// <inheritdoc />
    protected override string JobName => Name;

    /// <inheritdoc />
    protected override string ConfigKey => RetentionDaysConfigKey;

    /// <inheritdoc />
    protected override int FallbackDays => DefaultRetentionDays;

    /// <inheritdoc />
    /// <remarks>
    /// 还在等待重试的不删，等它有了结论再由后面的清理删
    /// </remarks>
    protected override Expression<Func<SysWebhookDelivery, bool>> Expired(DateTime cutoff) => e => e.CreatedAt < cutoff && e.Status != WebhookDeliveryStatus.Pending;

    /// <inheritdoc />
    protected override Error Invalid(string value)
        => Error.Validation(OpenPlatformErrors.RetentionInvalid, OpenPlatformMessages.WebhookDeliveryRetentionInvalid, MessageArguments.Of(("value", value)));
}
