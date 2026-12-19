// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Notification.Jobs;

/// <summary>
/// 平台群发的逐租户投递
/// </summary>
/// <remarks>
/// 内建作业：发布、重投与删除群发提交后立即入队（见 <c>BroadcastDispatchMiddleware</c>），每 5 分钟再兜底一次
/// 开始时记下排队中与撤回中的投递，按 <see cref="BatchSize"/> 家一批处理，这一轮里每家只处理一次。排队中的经 <see cref="ITenantScopeRunner"/> 进该租户建副本、展开收件箱，撤回中的进去删副本与收件箱；
/// 都在目标租户自己的调用里做，走它自己的库与租户过滤。随后回平台一侧记结果：送达记副本与人数，失败记原因（停用、独立库未就绪、没有接收人等），撤回失败留在撤回中下次再试
/// 一家失败只记在这一家的投递上、不算作业失败；回平台记账失败的才计入失败
/// </remarks>
/// <param name="runner">按租户发起调用</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class BroadcastDeliveryJob(ITenantScopeRunner runner, TimeProvider clock, ILogger<BroadcastDeliveryJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "notification.broadcasts.deliver";

    /// <summary>
    /// 一批处理的租户数
    /// </summary>
    public const int BatchSize = 50;

    /// <summary>
    /// 计划：每 5 分钟兜底一次
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("*/5 * * * *");

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        List<Guid> queued = [];
        // 先在平台一侧记下这一轮要处理的投递，主键就此定下：撤回没成的留到下一轮，不在这一轮里反复试
        var listed = await runner.RunAsync(TenantIds.Platform, async ctx =>
        {
            queued = await ctx.Services.GetRequiredService<SideRows>().Query<SysNotificationTenantDelivery>(SideRows.SideOf(ctx))
                .Where(d => d.Status == NotificationTenantDeliveryStatus.Pending || d.Status == NotificationTenantDeliveryStatus.Withdrawing)
                .OrderBy(d => d.CreatedAt)
                .Select(d => d.Id)
                .ToListAsync(ctx.CancellationToken).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        if (listed.IsFailure)
        {
            return listed;
        }

        var failures = 0;
        var delivered = 0;
        var undelivered = 0;
        foreach (var chunk in queued.Chunk(BatchSize))
        {
            cancellationToken.ThrowIfCancellationRequested();
            List<SysNotificationTenantDelivery> batch = [];
            Dictionary<Guid, SysNotification> sources = [];
            // 每批动手前重新读一次，等待期间已经改成别的状态的不再处理；只有排队中的才要用到原通知
            var loaded = await runner.RunAsync(TenantIds.Platform, async ctx =>
            {
                var rows = ctx.Services.GetRequiredService<SideRows>();
                var side = SideRows.SideOf(ctx);
                batch = await rows.Query<SysNotificationTenantDelivery>(side)
                    .Where(d => chunk.Contains(d.Id) && (d.Status == NotificationTenantDeliveryStatus.Pending || d.Status == NotificationTenantDeliveryStatus.Withdrawing))
                    .ToListAsync(ctx.CancellationToken).ConfigureAwait(false);
                var notificationIds = batch.Where(static d => d.Status == NotificationTenantDeliveryStatus.Pending).Select(static d => d.NotificationId).Distinct().ToList();
                sources = (await rows.Query<SysNotification>(side).Where(n => notificationIds.Contains(n.Id) && n.IsPublished).ToListAsync(ctx.CancellationToken).ConfigureAwait(false)).ToDictionary(static n => n.Id);
                return Result.Success();
            }, cancellationToken).ConfigureAwait(false);
            if (loaded.IsFailure)
            {
                return loaded;
            }

            foreach (var delivery in batch)
            {
                // 撤回中 → 进租户删副本；排队中且原通知还在 → 进租户投递；原通知已不在 → 直接算已撤回
                var outcome = delivery.Status == NotificationTenantDeliveryStatus.Withdrawing
                    ? await WithdrawAsync(delivery, cancellationToken).ConfigureAwait(false)
                    : sources.TryGetValue(delivery.NotificationId, out var source)
                        ? await DeliverAsync(delivery, source, cancellationToken).ConfigureAwait(false)
                        : Outcome.Gone;
                // 处理完一家马上回平台记一家，中途停下也不丢前面的结果
                var recorded = await runner.RunAsync(TenantIds.Platform, ctx => RecordAsync(ctx, delivery, outcome), cancellationToken).ConfigureAwait(false);
                if (recorded.IsFailure)
                {
                    failures++;
                    LogRecordFailed(logger, delivery.NotificationId, delivery.TargetTenantId, recorded.Error!.Code);
                }
                else if (outcome.Error is { } error)
                {
                    // 没送到只记在这一家的投递上，等重投，不算作业失败
                    undelivered++;
                    LogTenantFailed(logger, delivery.NotificationId, delivery.TargetTenantId, error.Code);
                }
                else
                {
                    delivered++;
                }
            }
        }

        LogDelivered(logger, delivered, undelivered, failures);
        return TenantSides.Outcome(Name, failures);
    }

    /// <summary>
    /// 进目标租户建副本、展开收件箱
    /// </summary>
    /// <param name="delivery">排队中的投递</param>
    /// <param name="source">平台那条已发布的通知</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成功记成已送达、带副本与人数；失败记成失败、带原因</returns>
    private async Task<Outcome> DeliverAsync(SysNotificationTenantDelivery delivery, SysNotification source, CancellationToken cancellationToken)
    {
        (Guid CopyId, int Recipients) copy = default;
        // 在目标租户自己的一次调用里做，失败整次回滚，不会留下建了一半的副本
        var ran = await runner.RunAsync(delivery.TargetTenantId, async ctx =>
        {
            var delivered = await ctx.Services.GetRequiredService<NotificationService>().DeliverCopyAsync(ctx, source).ConfigureAwait(false);
            if (!delivered.TryGetValue(out var value))
            {
                return delivered.Error!;
            }

            copy = value;
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        return ran.IsFailure ? new Outcome(NotificationTenantDeliveryStatus.Failed, null, 0, ran.Error) : new Outcome(NotificationTenantDeliveryStatus.Delivered, copy.CopyId, copy.Recipients, null);
    }

    /// <summary>
    /// 进目标租户删副本与收件箱
    /// </summary>
    /// <param name="delivery">撤回中的投递</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉记成已撤回；失败仍是撤回中，下一轮再试</returns>
    private async Task<Outcome> WithdrawAsync(SysNotificationTenantDelivery delivery, CancellationToken cancellationToken)
    {
        var ran = await runner.RunAsync(delivery.TargetTenantId, async ctx =>
        {
            await ctx.Services.GetRequiredService<NotificationService>().WithdrawCopiesAsync(ctx, delivery.NotificationId).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        return ran.IsFailure ? new Outcome(NotificationTenantDeliveryStatus.Withdrawing, delivery.CopyId, delivery.RecipientCount, ran.Error) : Outcome.Gone;
    }

    /// <summary>
    /// 回平台一侧记下这一家的结果，并把送达人数汇总回通知
    /// </summary>
    /// <remarks>
    /// 按当前的行记：处理期间群发被删了（排队中的直接成了已撤回、送达的成了撤回中），刚建的副本要留给下一轮撤回
    /// </remarks>
    /// <param name="context">平台一侧的调用</param>
    /// <param name="snapshot">动手之前读出的投递，用来看状态有没有被别人改过</param>
    /// <param name="outcome">这一家处理的结果</param>
    /// <returns>写回即成功；投递行已不在也算成功</returns>
    private async ValueTask<Result> RecordAsync(InvocationContext context, SysNotificationTenantDelivery snapshot, Outcome outcome)
    {
        var rows = context.Services.GetRequiredService<SideRows>();
        var side = SideRows.SideOf(context);
        var cancellationToken = context.CancellationToken;
        var found = await rows.FindAsync<SysNotificationTenantDelivery>(side, snapshot.Id, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var delivery))
        {
            return Result.Success();
        }

        // 处理期间没人动过状态，照结果写
        if (delivery.Status == snapshot.Status)
        {
            delivery.Status = outcome.Status;
        }
        else if (outcome.Status == NotificationTenantDeliveryStatus.Delivered && delivery.Status == NotificationTenantDeliveryStatus.Withdrawn)
        {
            // 状态流转：已撤回 → 撤回中。群发被删时副本还没建好，现在建好了，要留给下一轮去删
            delivery.Status = NotificationTenantDeliveryStatus.Withdrawing;
        }

        // 失败原因整份换新，成功即清空；参数太长存不下就不存
        delivery.ErrorCode = outcome.Error?.Code;
        delivery.ErrorMessage = outcome.Error is { } error ? Truncate(error.Message, 1024) : null;
        delivery.ErrorMessageKey = outcome.Error?.MessageKey;
        delivery.ErrorArguments = outcome.Error is { } failed && StoredErrors.ArgumentsOf(failed) is { Length: <= 1024 } arguments ? arguments : null;
        // 只有送达才改副本与人数，失败与撤回保留原来的
        if (outcome.Status == NotificationTenantDeliveryStatus.Delivered)
        {
            delivery.CopyId = outcome.CopyId;
            delivery.RecipientCount = outcome.Recipients;
            delivery.DeliveredAt = clock.GetUtcNow();
        }

        await rows.UpdateAsync(delivery, cancellationToken).ConfigureAwait(false);
        await SumRecipientsAsync(rows, side, delivery.NotificationId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 把各家送达的人数汇总回平台那条通知
    /// </summary>
    /// <param name="rows">按侧读写</param>
    /// <param name="side">平台一侧</param>
    /// <param name="notificationId">通知 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写回即完成；通知已删即什么也不做</returns>
    public static async Task SumRecipientsAsync(SideRows rows, string side, Guid notificationId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var found = await rows.FindAsync<SysNotification>(side, notificationId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var notification))
        {
            return;
        }

        var counts = await rows.Query<SysNotificationTenantDelivery>(side)
            .Where(d => d.NotificationId == notificationId && d.Status == NotificationTenantDeliveryStatus.Delivered)
            .Select(d => d.RecipientCount)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var total = counts.Sum();
        // 人数没变就不写库
        if (notification.RecipientCount != total)
        {
            notification.RecipientCount = total;
            await rows.UpdateAsync(notification, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 截到列放得下的长度
    /// </summary>
    /// <param name="value">原文</param>
    /// <param name="length">最多保留的字符数</param>
    /// <returns>没超长原样返回，超长只留前面的部分</returns>
    private static string Truncate(string value, int length) => value.Length <= length ? value : value[..length];

    /// <summary>
    /// 记下这一轮处理了多少家
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="delivered">送达与撤回成功的家数</param>
    /// <param name="undelivered">没送到或没撤回的家数</param>
    /// <param name="failures">回平台记账失败的家数</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Information, Message = "Tenant broadcast delivery handled {Delivered} tenants, {Undelivered} undelivered, {Failures} failed to record.")]
    private static partial void LogDelivered(ILogger logger, int delivered, int undelivered, int failures);

    /// <summary>
    /// 记下一家没送到或没撤回
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="notificationId">通知 ID</param>
    /// <param name="tenantId">目标租户</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Broadcast {NotificationId} did not reach tenant '{TenantId}': {Code}.")]
    private static partial void LogTenantFailed(ILogger logger, Guid notificationId, string tenantId, string code);

    /// <summary>
    /// 记下一家的结果没写回平台
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="notificationId">通知 ID</param>
    /// <param name="tenantId">目标租户</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Error, Message = "Recording the delivery of broadcast {NotificationId} to tenant '{TenantId}' failed: {Code}.")]
    private static partial void LogRecordFailed(ILogger logger, Guid notificationId, string tenantId, string code);

    /// <summary>
    /// 一家处理的结果
    /// </summary>
    /// <param name="Status">要记成的状态</param>
    /// <param name="CopyId">副本 ID</param>
    /// <param name="Recipients">接收人数</param>
    /// <param name="Error">失败原因</param>
    private sealed record Outcome(NotificationTenantDeliveryStatus Status, Guid? CopyId, int Recipients, Error? Error)
    {
        /// <summary>
        /// 已撤回（或群发已不在，不用投了）
        /// </summary>
        public static Outcome Gone { get; } = new(NotificationTenantDeliveryStatus.Withdrawn, null, 0, null);
    }
}
