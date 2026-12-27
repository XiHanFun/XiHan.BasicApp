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
/// <param name="sides">各侧，写失败原因用</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class BroadcastStatsJob(ITenantScopeRunner runner, TenantSides sides, TimeProvider clock, ILogger<BroadcastStatsJob> logger) : IJob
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
        // 先在平台一侧列出窗口内已送达的投递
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

        var failures = new SweepFailures();
        // 按租户归拢，每个租户只进一次，把它的几条副本一起数完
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
                // 这个租户进不去，跳过它接着数下一个
                failures.Add(tenant.Key, ran.Error!);
                LogTenantFailed(logger, tenant.Key, ran.Error!.Code);
                continue;
            }

            // 数完一家就回平台写一家
            var recorded = await runner.RunAsync(TenantIds.Platform, ctx => RecordAsync(ctx, counted), cancellationToken).ConfigureAwait(false);
            if (recorded.IsFailure)
            {
                failures.Add(tenant.Key, recorded.Error!);
                LogRecordFailed(logger, tenant.Key, recorded.Error!.Code);
            }
        }

        // 各家的人数都写好之后，再汇总回每条通知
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
                failures.Add(TenantIds.Platform, summed.Error!);
                LogRecordFailed(logger, TenantIds.Platform, summed.Error!.Code);
            }
        }

        LogCounted(logger, copies.Count, failures.Count);
        return await sides.OutcomeAsync(Name, failures, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 在租户里数一条副本的接收、已读与确认人数
    /// </summary>
    /// <param name="context">目标租户里的调用</param>
    /// <param name="copyId">副本 ID</param>
    /// <returns>接收、已读与确认人数</returns>
    private static async Task<Counts> CountAsync(InvocationContext context, Guid copyId)
    {
        var inbox = context.Services.GetRequiredService<SideRows>().Query<SysUserNotification>(SideRows.SideOf(context)).Where(u => u.NotificationId == copyId);
        var sentinel = DateTimeOffset.UnixEpoch;
        var total = await inbox.Clone().CountAsync(context.CancellationToken).ConfigureAwait(false);
        var read = await inbox.Clone().Where(u => u.Status == UserNotificationStatus.Read).CountAsync(context.CancellationToken).ConfigureAwait(false);
        // 可空的确认时间换成哨兵值再比较，先数没确认的，再从总数里减出已确认的
        var unconfirmed = await inbox.Clone().Where(u => SqlFunc.IsNull(u.ConfirmedAt, sentinel) == sentinel).CountAsync(context.CancellationToken).ConfigureAwait(false);
        return new Counts(total, read, total - unconfirmed);
    }

    /// <summary>
    /// 回平台一侧把一个租户的统计写到投递上
    /// </summary>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="counted">各条投递数到的人数，按投递 ID 索引</param>
    /// <returns>写回即成功</returns>
    private async ValueTask<Result> RecordAsync(InvocationContext context, IReadOnlyDictionary<Guid, Counts> counted)
    {
        var rows = context.Services.GetRequiredService<SideRows>();
        var ids = counted.Keys.ToList();
        // 统计期间转成撤回的不再更新，只写仍是已送达的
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

    /// <summary>
    /// 记下这一轮统计了多少条投递
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="copies">统计的投递条数</param>
    /// <param name="failures">失败的处数</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Tenant broadcast stats counted {Copies} deliveries with {Failures} failures.")]
    private static partial void LogCounted(ILogger logger, int copies, int failures);

    /// <summary>
    /// 记下在一个租户里统计失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="tenantId">租户</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Counting tenant broadcasts in tenant '{TenantId}' failed: {Code}.")]
    private static partial void LogTenantFailed(ILogger logger, string tenantId, string code);

    /// <summary>
    /// 记下统计结果没写回平台
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="tenantId">租户，汇总回通知时为平台</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Recording tenant broadcast stats for '{TenantId}' failed: {Code}.")]
    private static partial void LogRecordFailed(ILogger logger, string tenantId, string code);

    /// <summary>
    /// 一家的副本
    /// </summary>
    private sealed class CopyRef
    {
        /// <summary>
        /// 投递 ID
        /// </summary>
        public Guid Id { get; set; }

        /// <summary>
        /// 平台那条通知的 ID
        /// </summary>
        public Guid NotificationId { get; set; }

        /// <summary>
        /// 目标租户
        /// </summary>
        public string TargetTenantId { get; set; } = string.Empty;

        /// <summary>
        /// 租户里那条副本的 ID
        /// </summary>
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
