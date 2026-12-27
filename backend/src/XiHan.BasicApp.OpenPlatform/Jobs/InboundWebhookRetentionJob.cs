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
/// 入站报文保留清理：删除早于保留期的报文
/// </summary>
/// <remarks>
/// 保留天数读平台参数 <see cref="RetentionDaysConfigKey"/>，没建即 <see cref="DefaultRetentionDays"/>；清理的步骤见 <see cref="WebhookRetentionJob{TRecord}"/>
/// </remarks>
/// <param name="readers">参数读取（没装 Settings 即用缺省值）</param>
/// <param name="sides">各侧，写失败原因用</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed class InboundWebhookRetentionJob(IEnumerable<IConfigValueReader> readers, TenantSides sides, IServiceScopeFactory scopes, TimeProvider clock, ILogger<InboundWebhookRetentionJob> logger)
    : WebhookRetentionJob<SysInboundWebhook>(readers, sides, scopes, clock, logger)
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "openplatform.inbound-webhooks.cleanup";

    /// <summary>
    /// 保留天数的参数键
    /// </summary>
    public const string RetentionDaysConfigKey = "openplatform.inbound-webhooks.retention-days";

    /// <summary>
    /// 缺省保留天数
    /// </summary>
    public const int DefaultRetentionDays = 30;

    /// <summary>
    /// 每天 03:45
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("45 3 * * *");

    /// <summary>
    /// 保留天数内建参数的元数据
    /// </summary>
    public static ConfigDescriptor RetentionDaysConfig { get; } = new(
        RetentionDaysConfigKey,
        "入站报文保留天数",
        "开放平台",
        ConfigDataType.Number,
        "30",
        "第三方回调（入站 Webhook）报文保留的天数（1–3650 的整数），保留清理作业删掉更早的；只认平台的，写错即清理失败",
        Order: 600);

    /// <inheritdoc />
    protected override string JobName => Name;

    /// <inheritdoc />
    protected override string ConfigKey => RetentionDaysConfigKey;

    /// <inheritdoc />
    protected override int FallbackDays => DefaultRetentionDays;

    /// <inheritdoc />
    protected override Expression<Func<SysInboundWebhook, bool>> Expired(DateTime cutoff) => e => e.ReceivedAt < cutoff;

    /// <inheritdoc />
    protected override Error Invalid(string value)
        => Error.Validation(OpenPlatformErrors.RetentionInvalid, OpenPlatformMessages.RetentionInvalid, MessageArguments.Of(("value", value)));
}
