// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Contracts.Users;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Events;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;

namespace XiHan.BasicApp.Maintenance.Jobs;

/// <summary>
/// 作业失败告警的参数
/// </summary>
/// <param name="IsEnabled">是否告警</param>
/// <param name="RoleCodes">收件的平台角色编码</param>
/// <param name="CooldownMinutes">同一作业发过一条后多少分钟内不再发（0 即每次都发）</param>
/// <param name="Email">邮件通道可用时是否一并发邮件</param>
public sealed record JobAlertSettings(bool IsEnabled, IReadOnlyList<string> RoleCodes, int CooldownMinutes, bool Email)
{
    /// <summary>
    /// 系统参数键
    /// </summary>
    public const string ConfigKey = "maintenance.job-alert";

    /// <summary>
    /// 冷却分钟数的上限
    /// </summary>
    public const int MaxCooldownMinutes = 1440;

    /// <summary>
    /// 收件角色的个数上限
    /// </summary>
    public const int MaxRoleCodes = 20;

    /// <summary>
    /// 缺省值：开着，发平台管理员角色，冷却 30 分钟，一并发邮件
    /// </summary>
    public static JobAlertSettings Default { get; } = new(true, ["admin"], 30, true);

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "作业失败告警",
        "系统维护",
        ConfigDataType.Json,
        """{"isEnabled":true,"roleCodes":["admin"],"cooldownMinutes":30,"email":true}""",
        "定时任务最终失败（重试用完或没有重试）与运行随节点失联时告警：isEnabled 开关；roleCodes 收件的平台角色编码（1–20 个）；cooldownMinutes 同一作业发过一条后多少分钟内不再发（0–1440，0 即每次都发）；email 为真时邮件通道可用即一并发邮件，不可用只发站内信。只认平台的，写错即告警失败",
        Order: 700,
        Accepts: static json => Parse(json) is not null);

    /// <summary>
    /// 读参数
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或没建参数即缺省值；不是 JSON、缺项或越界即失败
    /// </remarks>
    /// <param name="context">调用上下文（平台一侧）</param>
    public static async ValueTask<Result<JobAlertSettings>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没装 Settings 没处可读，用缺省值
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return Default;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 没建这个参数也用缺省值
        if (!value.TryGetValue(out var json))
        {
            return Default;
        }

        // 建了却写错要报出来，不拿缺省值顶上
        return Parse(json) is { } parsed
            ? parsed
            : Error.Validation(MaintenanceErrors.JobAlertSettingsInvalid, MaintenanceMessages.JobAlertSettingsInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 解析参数值
    /// </summary>
    /// <param name="json">参数值</param>
    /// <returns>参数；不是 JSON、缺项或越界为 <see langword="null"/></returns>
    public static JobAlertSettings? Parse(string json)
    {
        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;
            // 四项都要写，类型或范围不对即整个不认
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("isEnabled", out var enabled) || enabled.ValueKind is not (JsonValueKind.True or JsonValueKind.False)
                || !root.TryGetProperty("roleCodes", out var roles) || roles.ValueKind != JsonValueKind.Array
                || !root.TryGetProperty("cooldownMinutes", out var cooldown) || cooldown.ValueKind != JsonValueKind.Number || !cooldown.TryGetInt32(out var minutes) || minutes is < 0 or > MaxCooldownMinutes
                || !root.TryGetProperty("email", out var email) || email.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                return null;
            }

            // 角色编码不能有空的，去重后保留原来的先后
            var codes = new List<string>();
            foreach (var role in roles.EnumerateArray())
            {
                if (role.ValueKind != JsonValueKind.String || role.GetString() is not { } code || string.IsNullOrWhiteSpace(code))
                {
                    return null;
                }

                codes.Add(code.Trim());
            }

            return codes.Count is >= 1 and <= MaxRoleCodes
                ? new JobAlertSettings(enabled.GetBoolean(), codes.Distinct(StringComparer.Ordinal).ToList(), minutes, email.GetBoolean())
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }
}

/// <summary>
/// 作业失败告警
/// </summary>
/// <remarks>
/// 订阅调度的 <see cref="SchedulingTopics.RunFailed"/> 与 <see cref="SchedulingTopics.RunLost"/>（竞争消费，平台一侧）
/// 失败的这一次之后还会重试的不发（第几次尝试不超过作业的重试次数）；同一作业冷却期内不再发，冷却记在共享缓存里、多实例共用
/// 收件人是参数里平台角色的成员，经 Notification 的站内投递发「系统」类站内信，链接到定时任务页；文案按收件人的界面语言出，失败原因是进程缺省区域的
/// Notification 没装时不发；参数写错、投递失败即处理失败，由消息重投
/// </remarks>
/// <param name="scheduler">调度器（查作业的重试策略）</param>
/// <param name="members">角色成员</param>
/// <param name="deliveries">站内投递（Notification 实现）</param>
/// <param name="locales">用户的界面语言</param>
/// <param name="localizer">文案</param>
/// <param name="cache">共享缓存（冷却）</param>
/// <param name="logger">日志</param>
public sealed partial class JobFailureAlertHandler(
    IJobScheduler scheduler,
    IRoleMemberDirectory members,
    IEnumerable<IInboxDelivery> deliveries,
    IUserLocales locales,
    IMessageLocalizer localizer,
    ISharedCache cache,
    ILogger<JobFailureAlertHandler> logger) : IMessageHandler
{
    /// <summary>
    /// 站内信的业务类型
    /// </summary>
    public const string BusinessType = "maintenance.job-run";

    /// <summary>
    /// 站内信链接到的页面
    /// </summary>
    public const string Link = "/maintenance/jobs";

    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        // 没装站内信发不出去，当作处理完，不让消息一直重投
        if (!deliveries.Any())
        {
            return Result.Success();
        }

        // 认不出是哪个作业的消息，重投也还是认不出，当作处理完
        var data = JsonSerializer.Deserialize(delivery.Envelope.Data.Span, MaintenanceJsonContext.Default.SchedulingEventData);
        if (data is null || !JobName.IsValid(data.Job))
        {
            return Result.Success();
        }

        var read = await JobAlertSettings.ReadAsync(context).ConfigureAwait(false);
        if (!read.TryGetValue(out var settings))
        {
            return read.Error!;
        }

        if (!settings.IsEnabled)
        {
            return Result.Success();
        }

        // 随节点丢失的运行直接告警；执行失败的先看还会不会重试
        var lost = string.Equals(delivery.Topic, SchedulingTopics.RunLost, StringComparison.Ordinal);
        if (!lost)
        {
            var status = await scheduler.FindStatusAsync(new JobName(data.Job), context.CancellationToken).ConfigureAwait(false);
            if (!status.TryGetValue(out var found))
            {
                return status.Error!;
            }

            // 重试次数没用完，后面还会再跑，等最后一次失败才告警
            if (found.TryGetValue(out var job) && job.Job.Retry is { } policy && data.Attempt is { } attempt && attempt <= policy.MaxRetries)
            {
                return Result.Success();
            }
        }

        // 同一作业在冷却期内只告警一次，免得频繁失败的作业刷屏
        var cooling = new CacheKey($"maintenance:job-alert:{data.Job}");
        if (settings.CooldownMinutes > 0 && (await cache.GetAsync<string>(cooling, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Result.Success();
        }

        // 收件角色里没有人，记一条日志提醒管理员，重投也没用
        var recipients = await members.MembersAsync(context, settings.RoleCodes).ConfigureAwait(false);
        if (recipients.Count == 0)
        {
            LogNoRecipients(logger, data.Job, string.Join(',', settings.RoleCodes));
            return Result.Success();
        }

        // 按收件人的界面语言分组，各组收到自己语言的文案；没设过语言的用缺省
        var preferred = await locales.PreferredAsync(recipients, context.CancellationToken).ConfigureAwait(false);
        var fallback = localizer.Options.Resolve(context);
        foreach (var group in recipients.GroupBy(u => preferred.TryGetValue(u, out var locale) ? localizer.Options.Negotiate([locale]) : fallback, StringComparer.Ordinal))
        {
            var title = Render(group.Key, MaintenanceMessages.JobAlertTitle, ("job", data.Job));
            var content = lost
                ? Render(group.Key, MaintenanceMessages.JobAlertLost, ("job", data.Job), ("node", data.NodeId))
                : Render(group.Key, MaintenanceMessages.JobAlertFailed, ("job", data.Job), ("attempt", data.Attempt ?? 1), ("reason", data.ErrorMessage ?? data.ErrorCode ?? string.Empty));
            var message = new InboxMessage(group.ToList(), title, content, Link, BusinessType, data.RunId ?? data.Job, InboxMessageKind.System, settings.Email);
            foreach (var inbox in deliveries)
            {
                // 投递失败即处理失败，消息会重投
                var delivered = await inbox.DeliverAsync(context, message).ConfigureAwait(false);
                if (delivered.IsFailure)
                {
                    return delivered.Error!;
                }
            }
        }

        // 全部投出去了才开始冷却，没投成的重投时还能再发
        if (settings.CooldownMinutes > 0)
        {
            await cache.SetAsync(cooling, data.RunId ?? data.Job, CacheEntryOptions.Expires(TimeSpan.FromMinutes(settings.CooldownMinutes)), context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 取一种语言的文案
    /// </summary>
    /// <param name="locale">语言</param>
    /// <param name="key">消息键</param>
    /// <param name="arguments">文案参数</param>
    /// <returns>文案；缺这条文案是装配错误，直接抛出</returns>
    private string Render(string locale, string key, params (string Name, object? Value)[] arguments)
    {
        var values = arguments.ToDictionary(static a => a.Name, static a => a.Value, StringComparer.Ordinal);
        return localizer.Resolve(key, locale, values).TryGetValue(out var text)
            ? text.Text
            : throw new InvalidOperationException($"Maintenance text '{key}' is missing for locale '{locale}'.");
    }

    /// <summary>
    /// 记下收件角色里没有人
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="job">作业名</param>
    /// <param name="roles">收件角色编码，以逗号相连</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Job '{Job}' failed but no member of roles '{Roles}' receives the alert.")]
    private static partial void LogNoRecipients(ILogger logger, string job, string roles);
}
