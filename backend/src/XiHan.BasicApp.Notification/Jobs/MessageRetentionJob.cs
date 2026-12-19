// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Notification.Jobs;

/// <summary>
/// 消息记录的保留清理
/// </summary>
/// <remarks>
/// 内建作业（每天 3 点半）。保留天数读平台参数 <c>notification.retention-days</c>（1 到 3650，缺省 180），不合法直接失败，不按错误的保留期删数据
/// 邮件、短信与机器人消息兼作发件箱，只删已结束的（已发送、失败、已取消）：排队中与发送中的还要发，再老也不动；Telegram 出站审计按时间删。这四张表都在平台库、跨侧一遍删完
/// 系统投递的站内通知（别的包经 <c>IInboxDelivery</c> 发的流程待办、账号安全提醒等）连同收件箱条目，按创建时间删；它们落在各侧的库里，平台与目录里的每个租户逐个作用域删（独立库的租户先绑定分片）。管理员发的通知公告不删
/// 都连同软删除的行，逐批（每批 <see cref="BatchSize"/> 条，一批一个工作单元）物理删除；一类或一个作用域失败只记日志、计入失败，不影响其他
/// </remarks>
/// <param name="readers">参数读取（Settings 实现）</param>
/// <param name="sides">要清理系统通知的各侧</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class MessageRetentionJob(IEnumerable<IConfigValueReader> readers, TenantSides sides, IServiceScopeFactory scopes, TimeProvider clock, ILogger<MessageRetentionJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "notification.messages.cleanup";

    /// <summary>
    /// 保留天数参数的键
    /// </summary>
    public const string RetentionDaysConfigKey = "notification.retention-days";

    /// <summary>
    /// 缺省保留天数
    /// </summary>
    public const int DefaultRetentionDays = 180;

    /// <summary>
    /// 保留天数的上限（十年）
    /// </summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>
    /// 一批删除的条数
    /// </summary>
    public const int BatchSize = 1000;

    /// <summary>
    /// 调度：每天 3 点半
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("30 3 * * *");

    /// <summary>
    /// 保留天数内建参数的元数据
    /// </summary>
    public static ConfigDescriptor RetentionDaysConfig { get; } = new(
        RetentionDaysConfigKey,
        "消息记录保留天数",
        "消息通知",
        ConfigDataType.Number,
        "180",
        "邮件、短信与机器人消息的发送记录（只算已结束的）、Telegram 出站审计，以及系统自动发的站内通知（流程待办、账号安全提醒等，连同收件箱条目）保留的天数（1–3650 的整数），保留清理作业删掉更早的；管理员发的通知公告不删；只认平台的，写错即清理失败",
        Order: 420);

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var days = await RetentionDaysAsync(context).ConfigureAwait(false);
        if (!days.TryGetValue(out var retention))
        {
            return days.Error!;
        }

        var cutoff = clock.GetUtcNow().AddDays(-retention);
        var cancellationToken = context.CancellationToken;
        var removed = 0L;
        var failures = 0;
        // 四张平台库的表各自的到期条件：邮件、短信与机器人消息还要已经结束，出站审计只看时间
        var purges = new (string Table, Func<Task<long>> Purge)[]
        {
            ("sys_email", () => PurgeAsync<SysEmail>(e => e.CreatedAt < cutoff && (e.Status == MessageSendStatus.Success || e.Status == MessageSendStatus.Failed || e.Status == MessageSendStatus.Cancelled), cancellationToken)),
            ("sys_sms", () => PurgeAsync<SysSms>(s => s.CreatedAt < cutoff && (s.Status == MessageSendStatus.Success || s.Status == MessageSendStatus.Failed || s.Status == MessageSendStatus.Cancelled), cancellationToken)),
            ("sys_bot_message", () => PurgeAsync<SysBotMessage>(b => b.CreatedAt < cutoff && (b.Status == MessageSendStatus.Success || b.Status == MessageSendStatus.Failed || b.Status == MessageSendStatus.Cancelled), cancellationToken)),
            ("sys_telegram_message", () => PurgeAsync<SysTelegramMessage>(t => t.CreatedAt < cutoff, cancellationToken)),
        };
        // 逐类清理，一类失败记下来，接着清下一类
        foreach (var (table, purge) in purges)
        {
            try
            {
                removed += await purge().ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures++;
                LogPurgeFailed(logger, exception, table);
            }
        }

        // 系统投递的通知落在各侧自己的库里，平台与每个租户逐侧清理，一侧失败不影响其他
        var listedSides = await sides.ListAsync(cancellationToken).ConfigureAwait(false);
        if (!listedSides.TryGetValue(out var sideIds))
        {
            return listedSides.Error!;
        }

        foreach (var side in sideIds)
        {
            try
            {
                removed += await PurgeSystemNotificationsAsync(side, cutoff, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures++;
                LogPurgeFailed(logger, exception, $"sys_notification ({side})");
            }
        }

        LogPurged(logger, retention, cutoff, removed, failures);
        return TenantSides.Outcome(Name, failures);
    }

    /// <summary>
    /// 一侧系统投递的通知连同收件箱条目
    /// </summary>
    /// <remarks>
    /// 逐批取出创建早于保留期的系统通知，先删它们的收件箱条目再删通知，取不满一批即结束
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="cutoff">早于它的即到期</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉的行数，通知与收件箱条目都算</returns>
    private async Task<long> PurgeSystemNotificationsAsync(string side, DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var removed = 0L;
        while (true)
        {
            // 一批一个作用域与工作单元，事务不会拖长，中途失败时前面几批已经删掉
            // 独立库的租户要先绑定分片，再按这一侧开工作单元
            await using var scope = scopes.CreateAsyncScope();
            (await scope.ServiceProvider.GetRequiredService<TenantShardScope>().BindTenantAsync(side, cancellationToken).ConfigureAwait(false)).ToResult().ThrowIfFailure();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.BeginAsync(new UnitOfWorkOptions { TenantId = side }, cancellationToken).ConfigureAwait(false);
            int batch;
            try
            {
                var client = unitOfWork.ConnectionFor(typeof(SysNotification));
                // 去掉全局过滤器，已经软删除的也一并清掉
                var ids = await client.Queryable<SysNotification>().ClearFilter().Where(n => n.TenantId == side && n.IsSystem && n.CreatedAt < cutoff).OrderBy(n => n.Id).Take(BatchSize).Select(n => n.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
                batch = ids.Count;
                if (batch > 0)
                {
                    // 先删收件箱条目再删通知，不留下找不到通知的条目
                    removed += await client.Deleteable<SysUserNotification>().Where(u => u.TenantId == side && ids.Contains(u.NotificationId)).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
                    removed += await client.Deleteable<SysNotification>().In(ids).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
                }

                (await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
            }
            catch
            {
                if (unitOfWork.State == UnitOfWorkState.Active)
                {
                    await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }

                throw;
            }

            if (batch < BatchSize)
            {
                return removed;
            }
        }
    }

    /// <summary>
    /// 读取保留天数
    /// </summary>
    /// <remarks>
    /// 没装 Settings 或参数没建即用缺省值；建了必须是 1 到 <see cref="MaxRetentionDays"/> 的整数
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>保留天数；参数读不到或填得不合法即失败</returns>
    private async ValueTask<Result<int>> RetentionDaysAsync(InvocationContext context)
    {
        if (readers.FirstOrDefault() is not { } reader)
        {
            return DefaultRetentionDays;
        }

        var configured = await reader.GetAsync(RetentionDaysConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        if (!value.TryGetValue(out var text))
        {
            return DefaultRetentionDays;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= MaxRetentionDays
            ? days
            : Error.Validation(NotificationErrors.RetentionInvalid, NotificationMessages.RetentionInvalid, MessageArguments.Of(("value", text)));
    }

    /// <summary>
    /// 一类记录的清理：逐批取出到期的主键再物理删除，取不满一批即结束
    /// </summary>
    /// <param name="due">到期条件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉的行数</returns>
    private async Task<long> PurgeAsync<TEntity>(Expression<Func<TEntity, bool>> due, CancellationToken cancellationToken)
        where TEntity : AppEntity, new()
    {
        var removed = 0L;
        while (true)
        {
            // 一批一个作用域与工作单元，事务不会拖长，中途失败时前面几批已经删掉
            await using var scope = scopes.CreateAsyncScope();
            var unitOfWork = scope.ServiceProvider.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.BeginAsync(new UnitOfWorkOptions(), cancellationToken).ConfigureAwait(false);
            int batch;
            try
            {
                var client = unitOfWork.ConnectionFor(typeof(TEntity));
                // 去掉全局过滤器，已经软删除的也一并清掉
                var ids = await client.Queryable<TEntity>().ClearFilter().Where(due).OrderBy(e => e.Id).Take(BatchSize).Select(e => e.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
                batch = ids.Count == 0 ? 0 : await client.Deleteable<TEntity>().In(ids).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
                (await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
            }
            catch
            {
                if (unitOfWork.State == UnitOfWorkState.Active)
                {
                    await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
                }

                throw;
            }

            removed += batch;
            if (batch < BatchSize)
            {
                return removed;
            }
        }
    }

    /// <summary>
    /// 记下这一轮清理的结果
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="days">保留天数</param>
    /// <param name="cutoff">早于它的即到期</param>
    /// <param name="removed">删掉的行数</param>
    /// <param name="failures">失败的处数</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Notification retention ({Days} days, before {Cutoff:O}) removed {Removed} records with {Failures} failures.")]
    private static partial void LogPurged(ILogger logger, int days, DateTimeOffset cutoff, long removed, int failures);

    /// <summary>
    /// 记下一类或一侧清理失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">抛出的异常</param>
    /// <param name="table">表名，系统通知另带是哪一侧</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Notification retention failed for '{Table}'.")]
    private static partial void LogPurgeFailed(ILogger logger, Exception exception, string table);
}
