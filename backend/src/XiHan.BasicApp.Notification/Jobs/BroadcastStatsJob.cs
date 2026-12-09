// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Notification.Jobs;

/// <summary>
/// 平台群发的已读与确认统计
/// </summary>
/// <remarks>
/// 内建作业，每 10 分钟一次。收件箱在各租户里，平台看不到；这里把 <see cref="WindowDays"/> 天内排队的、已送达的投递按租户归拢，
/// 经 <see cref="ITenantScopeRunner"/> 进每个租户数副本的接收、已读与确认人数，再回平台一侧写到投递上，并把接收人数汇总回通知
/// 一个租户进不去只记日志、计入失败，不影响其他租户
/// </remarks>
/// <param name="runner">按租户发起调用</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class BroadcastStatsJob(ITenantScopeRunner runner, TimeProvider clock, ILogger<BroadcastStatsJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "notification.broadcasts.stats";

    /// <summary>
    /// 统计多少天内发出的群发
    /// </summary>
    public const int WindowDays = 30;

    /// <summary>
    /// 计划：每 10 分钟
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("*/10 * * * *");

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var since = clock.GetUtcNow().AddDays(-WindowDays);
        List<CopyRef> copies = [];
        var listed = await runner.RunAsync(TenantIds.Platform, async ctx =>
        {
            copies = await ctx.Services.GetRequiredService<SideRows>().Query<SysNotificationTenantDelivery>(SideRows.SideOf(ctx))
                .Where(d => d.Status == NotificationTenantDeliveryStatus.Delivered && d.CreatedAt >= since)
                .Select(d => new CopyRef { Id = d.Id, NotificationId = d.NotificationId, TargetTenantId = d.TargetTenantId, CopyId = d.CopyId })
                .ToListAsync(ctx.CancellationToken).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed;
        }

        var failures = 0;
        foreach (var tenant in copies.Where(static c => c.CopyId.HasValue).GroupBy(static c => c.TargetTenantId, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var counted = new Dictionary<Guid, Counts>();
            var ran = await runner.RunAsync(tenant.Key, async ctx =>
            {
                foreach (var copy in tenant)
                {
                    counted[copy.Id] = await CountAsync(ctx, copy.CopyId!.Value).ConfigureAwait(false);
                }

                return Result.Success();
            }, cancellationToken).ConfigureAwait(false);
            if (ran.IsFailure)
            {
                failures++;
                LogTenantFailed(logger, tenant.Key, ran.Error!.Code);
                continue;
            }

            var recorded = await runner.RunAsync(TenantIds.Platform, ctx => RecordAsync(ctx, counted), cancellationToken).ConfigureAwait(false);
            if (recorded.IsFailure)
            {
                failures++;
                LogRecordFailed(logger, tenant.Key, recorded.Error!.Code);
            }
        }

        var notifications = copies.Select(static c => c.NotificationId).Distinct().ToList();
        if (notifications.Count > 0)
        {
            var summed = await runner.RunAsync(TenantIds.Platform, async ctx =>
            {
                var rows = ctx.Services.GetRequiredService<SideRows>();
                foreach (var notificationId in notifications)
                {
                    await BroadcastDeliveryJob.SumRecipientsAsync(rows, SideRows.SideOf(ctx), notificationId, ctx.CancellationToken).ConfigureAwait(false);
                }

                return Result.Success();
            }, cancellationToken).ConfigureAwait(false);
            if (summed.IsFailure)
            {
                failures++;
                LogRecordFailed(logger, TenantIds.Platform, summed.Error!.Code);
            }
        }

        LogCounted(logger, copies.Count, failures);
        return TenantSides.Outcome(Name, failures);
    }

    /// <summary>
    /// 在租户里数一条副本的接收、已读与确认人数
    /// </summary>
    private static async Task<Counts> CountAsync(InvocationContext context, Guid copyId)
    {
        var inbox = context.Services.GetRequiredService<SideRows>().Query<SysUserNotification>(SideRows.SideOf(context)).Where(u => u.NotificationId == copyId);
        var sentinel = DateTimeOffset.UnixEpoch;
        var total = await inbox.Clone().CountAsync(context.CancellationToken).ConfigureAwait(false);
        var read = await inbox.Clone().Where(u => u.Status == UserNotificationStatus.Read).CountAsync(context.CancellationToken).ConfigureAwait(false);
        var unconfirmed = await inbox.Clone().Where(u => SqlFunc.IsNull(u.ConfirmedAt, sentinel) == sentinel).CountAsync(context.CancellationToken).ConfigureAwait(false);
        return new Counts(total, read, total - unconfirmed);
    }

    /// <summary>
    /// 回平台一侧把一个租户的统计写到投递上
    /// </summary>
    private async ValueTask<Result> RecordAsync(InvocationContext context, IReadOnlyDictionary<Guid, Counts> counted)
    {
        var rows = context.Services.GetRequiredService<SideRows>();
        var ids = counted.Keys.ToList();
        var deliveries = await rows.Query<SysNotificationTenantDelivery>(SideRows.SideOf(context))
            .Where(d => ids.Contains(d.Id) && d.Status == NotificationTenantDeliveryStatus.Delivered)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        foreach (var delivery in deliveries)
        {
            var counts = counted[delivery.Id];
            delivery.RecipientCount = counts.Recipients;
            delivery.ReadCount = counts.Read;
            delivery.ConfirmedCount = counts.Confirmed;
            delivery.StatsAt = now;
        }

        await rows.UpdateRangeAsync(deliveries, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Tenant broadcast stats counted {Copies} deliveries with {Failures} failures.")]
    private static partial void LogCounted(ILogger logger, int copies, int failures);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Counting tenant broadcasts in tenant '{TenantId}' failed: {Code}.")]
    private static partial void LogTenantFailed(ILogger logger, string tenantId, string code);

    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Recording tenant broadcast stats for '{TenantId}' failed: {Code}.")]
    private static partial void LogRecordFailed(ILogger logger, string tenantId, string code);

    /// <summary>
    /// 一家的副本
    /// </summary>
    private sealed class CopyRef
    {
        public Guid Id { get; set; }

        public Guid NotificationId { get; set; }

        public string TargetTenantId { get; set; } = string.Empty;

        public Guid? CopyId { get; set; }
    }

    /// <summary>
    /// 一条副本的人数
    /// </summary>
    /// <param name="Recipients">接收人数</param>
    /// <param name="Read">已读</param>
    /// <param name="Confirmed">已确认</param>
    private sealed record Counts(int Recipients, int Read, int Confirmed);
}
