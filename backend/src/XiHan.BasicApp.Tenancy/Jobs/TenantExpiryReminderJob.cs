// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Tenancy.Jobs;

/// <summary>
/// 租户到期提醒
/// </summary>
/// <remarks>
/// 内建作业，每小时一次，参数 <see cref="ExpiryReminderSettings.ConfigKey"/>。只看生效、有到期时间、还没到期的租户：剩余时间落进的最小提醒点，这个到期时间下还没记过不大于它的提醒点才发，错过的更早的点不补发
/// 租户那侧经 <see cref="ITenantScopeRunner"/> 进该租户发给所有者与参数里角色的成员，走 Contracts 的站内投递（系统类，可带邮件、短信）；随后在平台一侧记一行 <see cref="SysTenantExpiryReminder"/>，参数里有平台角色就同一事务里给他们发一条
/// 每个提醒点只尝试一次：租户那侧投不进（停用的目录、未就绪的独立库、没有管理员）也记下原因，平台那一条照常发。文案按收件人的界面语言，到期时间按各侧的业务时区写
/// Notification 没装、参数关着即什么也不做；参数写错即作业失败；记账失败的租户只记日志、计入失败
/// </remarks>
/// <param name="runner">按租户发起调用</param>
/// <param name="localizer">文案</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class TenantExpiryReminderJob(ITenantScopeRunner runner, IMessageLocalizer localizer, TimeProvider clock, ILogger<TenantExpiryReminderJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "tenancy.tenants.remind";

    /// <summary>
    /// 站内信的业务类型
    /// </summary>
    public const string BusinessType = "tenancy.expiry";

    /// <summary>
    /// 租户那一条链接到的页面（我的订阅）
    /// </summary>
    public const string TenantLink = "/tenancy/subscription";

    /// <summary>
    /// 平台那一条链接到的页面（租户管理）
    /// </summary>
    public const string PlatformLink = "/tenancy/tenants";

    /// <summary>
    /// 计划：每小时整点
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("0 * * * *");

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var now = clock.GetUtcNow();
        ExpiryReminderSettings? settings = null;
        var due = new List<DueReminder>();
        // 先在平台一侧读参数、算出这一轮要发的，参数写错就到此为止，还没有发出任何一条
        var planned = await runner.RunAsync(TenantIds.Platform, async ctx =>
        {
            // 没装 Notification，没有投递的地方，什么也不做
            if (!ctx.Services.GetServices<IInboxDelivery>().Any())
            {
                return Result.Success();
            }

            var read = await ExpiryReminderSettings.ReadAsync(ctx).ConfigureAwait(false);
            if (!read.TryGetValue(out var current))
            {
                return read.Error!;
            }

            // 参数关着时 settings 留空，下面据此收工
            if (current.IsEnabled)
            {
                settings = current;
                due.AddRange(await DueAsync(ctx, current, now).ConfigureAwait(false));
            }

            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        if (planned.IsFailure)
        {
            return planned;
        }

        if (settings is null)
        {
            return Result.Success();
        }

        var failures = 0;
        // 逐个租户：先进该租户投递，再回平台一侧记账；两次调用各有自己的事务，一个租户出错不影响其余
        foreach (var reminder in due)
        {
            var delivered = await DeliverToTenantAsync(reminder, settings, cancellationToken).ConfigureAwait(false);
            var recorded = await runner.RunAsync(TenantIds.Platform, ctx => RecordAsync(ctx, reminder, settings, delivered), cancellationToken).ConfigureAwait(false);
            // 没记上账的下一轮会再发一次，算失败；记上了但租户那侧没送达的只写日志
            if (recorded.IsFailure)
            {
                failures++;
                LogRecordFailed(logger, reminder.TenantId, reminder.Days, recorded.Error!.Code);
            }
            else if (delivered.IsFailure)
            {
                LogTenantUndelivered(logger, reminder.TenantId, reminder.Days, delivered.Error!.Code);
            }
        }

        LogReminded(logger, due.Count, failures);
        return TenantSides.Outcome(Name, failures);
    }

    /// <summary>
    /// 这一轮要发的提醒
    /// </summary>
    /// <param name="context">平台一侧的调用上下文</param>
    /// <param name="settings">提醒参数</param>
    /// <param name="now">此刻</param>
    /// <returns>每个租户至多一条；没有要发的即空列表</returns>
    private static async Task<IReadOnlyList<DueReminder>> DueAsync(InvocationContext context, ExpiryReminderSettings settings, DateTimeOffset now)
    {
        var cancellationToken = context.CancellationToken;
        // 离到期比最远的提醒点还远的租户不用取
        var horizon = now.AddDays(settings.Days.Max());
        var tenants = await context.Services.GetRequiredService<IRepository<SysTenant, Guid>>().ListAsync(
            EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => t.Status == TenantStatus.Active && t.ExpiresAt.HasValue && t.ExpiresAt > now && t.ExpiresAt <= horizon)),
            cancellationToken).ConfigureAwait(false);
        if (tenants.Count == 0)
        {
            return [];
        }

        var tenantIds = tenants.Select(static t => t.TenantId).ToList();
        // 这些租户已经记过的提醒，用来判断有没有发过
        var sent = await context.Services.GetRequiredService<IRepository<SysTenantExpiryReminder, Guid>>().ListAsync(
            EntityQuery.All<SysTenantExpiryReminder>().Where(new Specification<SysTenantExpiryReminder>(r => tenantIds.Contains(r.TenantId))),
            cancellationToken).ConfigureAwait(false);
        var due = new List<DueReminder>();
        foreach (var tenant in tenants)
        {
            var expiresAt = tenant.ExpiresAt!.Value;
            var remaining = expiresAt - now;
            // 还没进任何提醒点的跳过；同一个到期时间下已发过这个点或更近的点也跳过
            if (settings.PointOf(remaining) is not { } point
                || sent.Any(r => string.Equals(r.TenantId, tenant.TenantId, StringComparison.Ordinal) && SameInstant(r.ExpiresAt, expiresAt) && r.Days <= point))
            {
                continue;
            }

            // 文案里的剩余天数向上取整，不足一天按 1 天写
            due.Add(new DueReminder(tenant.TenantId, tenant.Name, tenant.AdminUserId, expiresAt, point, Math.Max(1, (int)Math.Ceiling(remaining.TotalDays))));
        }

        return due;
    }

    /// <summary>
    /// 两个时刻是同一个到期时间
    /// </summary>
    /// <remarks>
    /// 各库存时间的精度不同（到微秒或 100 纳秒），按秒比
    /// </remarks>
    /// <param name="left">一个时刻</param>
    /// <param name="right">另一个时刻</param>
    /// <returns>相差不到一秒为真</returns>
    public static bool SameInstant(DateTimeOffset left, DateTimeOffset right) => Math.Abs((left - right).TotalSeconds) < 1;

    /// <summary>
    /// 进该租户发给它的管理员
    /// </summary>
    /// <param name="reminder">要发的提醒</param>
    /// <param name="settings">提醒参数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>送达人数；租户进不去、没有管理员或投递失败即失败</returns>
    private async Task<Result<int>> DeliverToTenantAsync(DueReminder reminder, ExpiryReminderSettings settings, CancellationToken cancellationToken)
    {
        var count = 0;
        Error? failure = null;
        var ran = await runner.RunAsync(reminder.TenantId, async ctx =>
        {
            // 管理员角色在该租户那一侧，要进到它的调用里才取得到成员
            var admins = await ctx.Services.GetRequiredService<TenantAdmins>().ResolveAsync(ctx, reminder.OwnerId, settings.TenantRoleCodes).ConfigureAwait(false);
            // 没有管理员不算这次调用出错：把原因带出去，由平台那侧写进记录
            if (admins.Count == 0)
            {
                failure = Error.Validation(TenancyErrors.ExpiryReminderNoRecipients, TenancyMessages.ExpiryReminderNoRecipients, MessageArguments.Of(("tenantId", reminder.TenantId)));
                return Result.Success();
            }

            var delivered = await DeliverAsync(ctx, admins, settings, TenantLink, (locale, expiresAt) => (
                Render(locale, TenancyMessages.ExpiryReminderTitle, ("days", reminder.RemainingDays)),
                Render(locale, TenancyMessages.ExpiryReminderContent, ("tenant", reminder.Name), ("expiresAt", expiresAt), ("days", reminder.RemainingDays))), reminder).ConfigureAwait(false);
            if (!delivered.TryGetValue(out var sent))
            {
                return delivered.Error!;
            }

            count = sent;
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        // 租户进不去（停用、独立库未就绪）或投递失败
        if (ran.IsFailure)
        {
            return ran.Error!;
        }

        return failure is null ? count : failure;
    }

    /// <summary>
    /// 在平台一侧记下这一次，并按参数发给平台运营
    /// </summary>
    /// <param name="context">平台一侧的调用上下文</param>
    /// <param name="reminder">这一次提醒</param>
    /// <param name="settings">提醒参数</param>
    /// <param name="delivered">租户那侧的结果：送达人数，或没送达的原因</param>
    /// <returns>发给平台运营或写记录失败即失败，两样一起回滚</returns>
    private async ValueTask<Result> RecordAsync(InvocationContext context, DueReminder reminder, ExpiryReminderSettings settings, Result<int> delivered)
    {
        var platformCount = 0;
        // 参数里没写平台角色就不发给平台运营
        if (settings.PlatformRoleCodes.Count > 0)
        {
            var directory = context.Services.GetServices<IRoleMemberDirectory>().ToList();
            var operators = new List<Guid>();
            foreach (var members in directory)
            {
                operators.AddRange(await members.MembersAsync(context, settings.PlatformRoleCodes).ConfigureAwait(false));
            }

            if (operators.Count > 0)
            {
                // 正文分两种：租户那侧送达了写人数，没送达写原因
                var sent = await DeliverAsync(context, [.. operators.Distinct()], settings, PlatformLink, (locale, expiresAt) => (
                    Render(locale, TenancyMessages.ExpiryReminderPlatformTitle, ("tenant", reminder.Name), ("days", reminder.RemainingDays)),
                    delivered.TryGetValue(out var count)
                        ? Render(locale, TenancyMessages.ExpiryReminderPlatformDelivered, ("tenant", reminder.Name), ("tenantId", reminder.TenantId), ("expiresAt", expiresAt), ("count", count))
                        : Render(locale, TenancyMessages.ExpiryReminderPlatformUndelivered, ("tenant", reminder.Name), ("tenantId", reminder.TenantId), ("expiresAt", expiresAt), ("reason", ReasonOf(locale, delivered.Error!)))), reminder).ConfigureAwait(false);
                if (!sent.TryGetValue(out platformCount))
                {
                    return sent.Error!;
                }
            }
        }

        // 每次都记一行，下一轮据此不再发；失败原因存消息键与参数，查看时按查看人的语言翻译
        var record = new SysTenantExpiryReminder
        {
            Id = context.Services.GetRequiredService<IIdGenerator<Guid>>().NewId(),
            TenantId = reminder.TenantId,
            ExpiresAt = reminder.ExpiresAt,
            Days = reminder.Days,
            RecipientCount = delivered.TryGetValue(out var recipients) ? recipients : 0,
            PlatformRecipientCount = platformCount,
            ErrorCode = delivered.IsFailure ? delivered.Error!.Code : null,
            ErrorMessage = delivered.IsFailure ? Truncate(delivered.Error!.Message, 1024) : null,
            ErrorMessageKey = delivered.IsFailure ? delivered.Error!.MessageKey : null,
            ErrorArguments = delivered.IsFailure && StoredErrors.ArgumentsOf(delivered.Error!) is { Length: <= 1024 } arguments ? arguments : null,
        };
        var added = await context.Services.GetRequiredService<IRepository<SysTenantExpiryReminder, Guid>>().AddAsync(record, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : Result.Success();
    }

    /// <summary>
    /// 按收件人的界面语言分组投递
    /// </summary>
    /// <remarks>
    /// 到期时间按这一侧的业务时区写（没装 Settings 即 UTC），文案里的 <c>expiresAt</c> 在这里填
    /// </remarks>
    /// <param name="context">收件人所在一侧的调用上下文</param>
    /// <param name="recipients">收件人</param>
    /// <param name="settings">提醒参数，取要不要带邮件、短信</param>
    /// <param name="link">点开站内信跳到的页面</param>
    /// <param name="render">由语言与到期时间文本写出标题和正文</param>
    /// <param name="reminder">要发的提醒</param>
    /// <returns>送达人数；到期时间写不出或有一组投递失败即失败</returns>
    private async Task<Result<int>> DeliverAsync(InvocationContext context, IReadOnlyList<Guid> recipients, ExpiryReminderSettings settings, string link, Func<string, string, (string Title, string Content)> render, DueReminder reminder)
    {
        var formatted = await FormatAsync(context, reminder.ExpiresAt).ConfigureAwait(false);
        if (!formatted.TryGetValue(out var expiresAtText))
        {
            return formatted.Error!;
        }

        // 每人按自己的界面语言收，没存过的用这次调用的区域；同一种语言的合成一条发
        var preferred = await context.Services.GetRequiredService<IUserLocales>().PreferredAsync(recipients, context.CancellationToken).ConfigureAwait(false);
        var fallback = localizer.Options.Resolve(context);
        var total = 0;
        foreach (var group in recipients.GroupBy(u => preferred.TryGetValue(u, out var locale) ? localizer.Options.Negotiate([locale]) : fallback, StringComparer.Ordinal))
        {
            var (title, content) = render(group.Key, expiresAtText);
            var message = new InboxMessage([.. group], title, content, link, BusinessType, $"{reminder.TenantId}:{reminder.Days}", InboxMessageKind.System, settings.Email, settings.Sms);
            foreach (var inbox in context.Services.GetServices<IInboxDelivery>())
            {
                var delivered = await inbox.DeliverAsync(context, message).ConfigureAwait(false);
                if (!delivered.TryGetValue(out var count))
                {
                    return delivered.Error!;
                }

                total += count;
            }
        }

        return total;
    }

    /// <summary>
    /// 到期时间按这一侧的业务时区写成 <c>yyyy-MM-dd HH:mm 时区</c>
    /// </summary>
    /// <param name="context">调用上下文，按它所在的一侧取业务时区</param>
    /// <param name="expiresAt">到期时间</param>
    /// <returns>带时区名的文本；读业务时区失败即失败</returns>
    private static async Task<Result<string>> FormatAsync(InvocationContext context, DateTimeOffset expiresAt)
    {
        var zone = TimeZoneInfo.Utc;
        // 没装 Settings 就没有业务时区，按 UTC 写
        if (context.Services.GetService<IBusinessClock>() is { } businessClock)
        {
            var day = await businessClock.DayOfAsync(expiresAt, context).ConfigureAwait(false);
            if (!day.TryGetValue(out var found))
            {
                return day.Error!;
            }

            zone = TimeZoneInfo.FindSystemTimeZoneById(found.TimeZone);
        }

        return $"{TimeZoneInfo.ConvertTime(expiresAt, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)} {zone.Id}";
    }

    /// <summary>
    /// 按语言取一条文案
    /// </summary>
    /// <remarks>
    /// 键在各语言里都有，取不到是缺陷，直接抛出
    /// </remarks>
    /// <param name="locale">语言</param>
    /// <param name="key">消息键</param>
    /// <param name="arguments">文案里的参数</param>
    /// <returns>文案</returns>
    private string Render(string locale, string key, params (string Name, object? Value)[] arguments)
    {
        var values = arguments.ToDictionary(static a => a.Name, static a => a.Value, StringComparer.Ordinal);
        return localizer.Resolve(key, locale, values).TryGetValue(out var text)
            ? text.Text
            : throw new InvalidOperationException($"Tenancy text '{key}' is missing for locale '{locale}'.");
    }

    /// <summary>
    /// 失败原因按收件人的界面语言写
    /// </summary>
    /// <param name="locale">收件人的语言</param>
    /// <param name="error">租户那侧没送达的失败</param>
    /// <returns>字面文案原样给出；有消息键的翻译，译不出用失败自带的说明</returns>
    private string ReasonOf(string locale, Error error)
        => error.Text ?? (localizer.Resolve(error.MessageKey!, locale, error.Details ?? new Dictionary<string, object?>()).TryGetValue(out var text) ? text.Text : error.Message);

    /// <summary>
    /// 超过列长的截断
    /// </summary>
    /// <param name="value">文本</param>
    /// <param name="length">最多留多少个字符</param>
    /// <returns>不超过列长的文本</returns>
    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    /// <summary>
    /// 记下这一轮提醒的租户数与失败数
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="due">这一轮要提醒的租户数</param>
    /// <param name="failures">没记上账的租户数</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Tenant expiry reminder handled {Due} tenants with {Failures} failures.")]
    private static partial void LogReminded(ILogger logger, int due, int failures);

    /// <summary>
    /// 记下租户那侧没有送达
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="days">提醒点</param>
    /// <param name="code">没送达的错误码</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Tenant '{TenantId}' did not receive the {Days}-day expiry reminder: {Code}.")]
    private static partial void LogTenantUndelivered(ILogger logger, string tenantId, int days, string code);

    /// <summary>
    /// 记下这次提醒没能记账
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="days">提醒点</param>
    /// <param name="code">失败的错误码</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Recording the {Days}-day expiry reminder of tenant '{TenantId}' failed: {Code}.")]
    private static partial void LogRecordFailed(ILogger logger, string tenantId, int days, string code);

    /// <summary>
    /// 一个要发的提醒
    /// </summary>
    /// <param name="TenantId">租户 ID</param>
    /// <param name="Name">租户名称</param>
    /// <param name="OwnerId">所有者</param>
    /// <param name="ExpiresAt">到期时间</param>
    /// <param name="Days">提醒点</param>
    /// <param name="RemainingDays">还剩几天（向上取整）</param>
    private sealed record DueReminder(string TenantId, string Name, Guid? OwnerId, DateTimeOffset ExpiresAt, int Days, int RemainingDays);
}
