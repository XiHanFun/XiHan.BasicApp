// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;
using XiHan.Framework.Scheduling.Abstractions.Storage;

namespace XiHan.BasicApp.Maintenance.Seeds;

/// <summary>
/// 演示作业运行历史种子
/// </summary>
/// <remarks>
/// 号段 900 + 85，<c>BasicApp:Seed:EnableDemoData</c> 打开才写。作业是各包代码登记的，本包没有作业表，历史经框架的作业存储写进运行记录：
/// 每日的清理作业按计划每天一次，每小时与每 5、10 分钟的作业写最近一段，另有手动触发、失败后重试、节点失联与随后的恢复运行、被取消的运行
/// 运行在两个演示节点上；直接写成结束状态，不经调度执行，不发运行事件（失败不会触发告警），也不写运行中的记录（没有节点会去结束它）
/// 时间都在框架的历史保留期之内（缺省 7 天），过期后由调度的历史清理删掉；没装的可选模块的作业不写
/// 只首写：演示节点上已有运行记录就不再写
/// </remarks>
/// <param name="scheduler">框架调度（核对作业是否登记）</param>
/// <param name="store">框架的作业存储</param>
/// <param name="schedulerOptions">调度配置（历史保留期）</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
public sealed class DemoJobRunSeeder(IJobScheduler scheduler, IJobStore store, SchedulerOptions schedulerOptions, SeedOptions options, TimeProvider clock) : ISeeder
{
    /// <summary>
    /// 主节点
    /// </summary>
    public const string PrimaryNode = "app-node-01:2184:7c1e9a3f";

    /// <summary>
    /// 第二个节点（其中一次运行时失联）
    /// </summary>
    public const string SecondaryNode = "app-node-02:2240:b52d0e6c";

    /// <summary>
    /// 每天一次的作业：作业名与 UTC 的时、分
    /// </summary>
    public static IReadOnlyList<(string Job, int Hour, int Minute)> DailyJobs { get; } =
    [
        ("auditing.retention", 3, 0),
        ("notification.messages.cleanup", 3, 30),
        ("openplatform.oauth-cleanup", 3, 30),
        ("openplatform.inbound-webhooks.cleanup", 3, 45),
        ("chat.messages.cleanup", 4, 0),
        ("openplatform.webhook-deliveries.cleanup", 4, 15),
        ("workflow.receipts.cleanup", 4, 30),
    ];

    /// <summary>
    /// 每小时一次的作业：作业名与分钟
    /// </summary>
    public static IReadOnlyList<(string Job, int Minute)> HourlyJobs { get; } =
    [
        ("tenancy.tenants.remind", 0),
        ("files.uploads.expire", 15),
        ("files.temporary.purge", 45),
    ];

    /// <summary>
    /// 每隔几分钟一次的作业：作业名与间隔分钟
    /// </summary>
    public static IReadOnlyList<(string Job, int Every)> FrequentJobs { get; } =
    [
        ("tenancy.tenants.expire", 5),
        ("notification.broadcasts.deliver", 5),
        ("chat.calls.sweep", 5),
        ("notification.broadcasts.stats", 10),
    ];

    /// <summary>
    /// 每小时作业写最近几次
    /// </summary>
    private const int HourlyRuns = 8;

    /// <summary>
    /// 每隔几分钟的作业写最近多少分钟
    /// </summary>
    private const int FrequentMinutes = 30;

    /// <inheritdoc />
    public string Name => "maintenance.demo-job-runs";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 85;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var cancellationToken = context.CancellationToken;
        // 只首写：任一演示节点上已有运行记录就不再写
        foreach (var node in new[] { PrimaryNode, SecondaryNode })
        {
            var counted = await store.CountRunsAsync(new JobRunQuery { Node = node }, cancellationToken).ConfigureAwait(false);
            if (!counted.TryGetValue(out var count))
            {
                return counted.Error!;
            }

            if (count > 0)
            {
                return Result.Success();
            }
        }

        // 核对哪些作业登记过：可选模块没装就没有它的作业，也就不写它的历史
        var names = DailyJobs.Select(static j => j.Job).Concat(HourlyJobs.Select(static j => j.Job)).Concat(FrequentJobs.Select(static j => j.Job)).Select(static n => new JobName(n)).ToList();
        var found = await scheduler.FindStatusesAsync(names, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var statuses))
        {
            return found.Error!;
        }

        var registered = names.Where((_, index) => statuses[index].HasValue).Select(static n => n.Value).ToHashSet(StringComparer.Ordinal);
        var now = clock.GetUtcNow();
        // 往前写几天：最多 6 天，且比历史保留期少留一天，免得刚写完就被历史清理删掉；保留期为零是不清理
        var window = schedulerOptions.HistoryRetention > TimeSpan.Zero ? TimeSpan.FromTicks(Math.Min(TimeSpan.FromDays(6).Ticks, (schedulerOptions.HistoryRetention - TimeSpan.FromDays(1)).Ticks)) : TimeSpan.FromDays(6);
        // 没登记的作业、窗口之外与还没结束的都去掉
        var runs = Plan(now, window).Where(r => registered.Contains(r.Job.Value) && r.ScheduledAt >= now - window && r.CompletedAt <= now).ToList();
        foreach (var run in runs)
        {
            var completed = await store.CompleteRunAsync(run, cancellationToken).ConfigureAwait(false);
            if (completed.IsFailure)
            {
                return completed;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 排出演示的运行记录
    /// </summary>
    /// <remarks>
    /// 结果按作业与次序固定排定，每次执行得出同样的分布，只随当前时间平移
    /// </remarks>
    /// <param name="now">当前时间</param>
    /// <param name="window">往前写多久</param>
    /// <returns>运行记录，没按窗口与登记情况过滤</returns>
    private static List<JobRunRecord> Plan(DateTimeOffset now, TimeSpan window)
    {
        var runs = new List<JobRunRecord>();
        var today = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);
        var days = (int)Math.Ceiling(window.TotalDays);
        // 每日作业：每天一次，多数成功，另挑几天排成失败后重试、取消、节点失联后恢复与超时
        for (var jobIndex = 0; jobIndex < DailyJobs.Count; jobIndex++)
        {
            var (job, hour, minute) = DailyJobs[jobIndex];
            for (var day = days; day >= 0; day--)
            {
                var scheduledAt = today.AddDays(-day).AddHours(hour).AddMinutes(minute);
                var duration = TimeSpan.FromMilliseconds(900 + ((jobIndex * 977) + (day * 613)) % 3800);
                var node = (day + jobIndex) % 3 == 0 ? SecondaryNode : PrimaryNode;
                switch (job, day)
                {
                    case ("auditing.retention", 4):
                        // 连不上库而失败，5 分钟后自动重试成功
                        var failed = Run(job, scheduledAt, duration, JobRunState.Failed, PrimaryNode);
                        failed.ErrorCode = "PERSISTENCE_UNAVAILABLE_006";
                        failed.ErrorMessage = "无法连接数据源 'default'：连接超时（30 秒）";
                        runs.Add(failed);
                        var retry = Run(job, scheduledAt.AddMinutes(5), duration, JobRunState.Succeeded, PrimaryNode, JobTrigger.Retry, JobSchedulerEngine.RetryTriggerPrefix + JobRun.NewId());
                        retry.Attempt = 2;
                        retry.RetryOf = failed.Id;
                        runs.Add(retry);
                        continue;
                    case ("chat.messages.cleanup", 3):
                        // 运行到一半被取消
                        var canceled = Run(job, scheduledAt, TimeSpan.FromSeconds(41), JobRunState.Canceled, SecondaryNode);
                        canceled.ErrorCode = SchedulingErrors.RunCanceled;
                        canceled.ErrorMessage = $"运行 '{canceled.Id}' 已被取消。";
                        runs.Add(canceled);
                        continue;
                    case ("openplatform.webhook-deliveries.cleanup", 5):
                        // 运行所在的节点掉线：领导者按心跳超时把它记为失联，随后以恢复触发器在主节点重跑
                        var lost = Run(job, scheduledAt, TimeSpan.FromMinutes(3), JobRunState.Lost, SecondaryNode);
                        runs.Add(lost);
                        runs.Add(Run(job, lost.CompletedAt!.Value.AddSeconds(5), duration, JobRunState.Succeeded, PrimaryNode, JobTrigger.Recovery, JobSchedulerEngine.RecoveryTriggerPrefix + lost.Id));
                        continue;
                    case ("notification.messages.cleanup", 2):
                        // 超过 10 分钟的执行时限
                        var timedOut = Run(job, scheduledAt, TimeSpan.FromMinutes(10), JobRunState.Failed, PrimaryNode);
                        timedOut.ErrorCode = SchedulingErrors.RunTimedOut;
                        timedOut.ErrorMessage = $"运行 '{timedOut.Id}' 超过了执行时限 00:10:00。";
                        runs.Add(timedOut);
                        continue;
                    default:
                        runs.Add(Run(job, scheduledAt, duration, JobRunState.Succeeded, node));
                        break;
                }
            }
        }

        // 运维昨天下午手动跑了一次审计清理；前天手动触发的令牌清理被取消
        var yesterday = today.AddDays(-1);
        runs.Add(Run("auditing.retention", yesterday.AddHours(7).AddMinutes(20), TimeSpan.FromSeconds(3.4), JobRunState.Succeeded, PrimaryNode, JobTrigger.Manual, JobSchedulerEngine.ManualTriggerPrefix + JobRun.NewId()));
        var manualCanceled = Run("openplatform.oauth-cleanup", yesterday.AddDays(-1).AddHours(9).AddMinutes(5), TimeSpan.FromSeconds(12), JobRunState.Canceled, PrimaryNode, JobTrigger.Manual, JobSchedulerEngine.ManualTriggerPrefix + JobRun.NewId());
        manualCanceled.CancelRequested = true;
        manualCanceled.ErrorCode = SchedulingErrors.RunCanceled;
        manualCanceled.ErrorMessage = $"运行 '{manualCanceled.Id}' 已被取消。";
        runs.Add(manualCanceled);

        // 每小时作业：从上一个小时往回各写一次，其中临时文件清理有一次超时
        var hour0 = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, 0, 0, TimeSpan.Zero);
        for (var jobIndex = 0; jobIndex < HourlyJobs.Count; jobIndex++)
        {
            var (job, minute) = HourlyJobs[jobIndex];
            for (var back = HourlyRuns; back >= 1; back--)
            {
                var scheduledAt = hour0.AddHours(-back).AddMinutes(minute);
                var duration = TimeSpan.FromMilliseconds(120 + ((jobIndex * 211) + (back * 97)) % 480);
                var run = Run(job, scheduledAt, duration, JobRunState.Succeeded, back % 4 == 0 ? SecondaryNode : PrimaryNode);
                if (job == "files.temporary.purge" && back == 3)
                {
                    run.State = JobRunState.Failed;
                    run.CompletedAt = scheduledAt.AddMinutes(5);
                    run.ErrorCode = SchedulingErrors.RunTimedOut;
                    run.ErrorMessage = $"运行 '{run.Id}' 超过了执行时限 00:05:00。";
                }

                runs.Add(run);
            }
        }

        // 每隔几分钟的作业：以 5 分钟为一格往回走，只写落在自己间隔上的那些分钟
        var minute0 = new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute - (now.Minute % 5), 0, TimeSpan.Zero);
        for (var jobIndex = 0; jobIndex < FrequentJobs.Count; jobIndex++)
        {
            var (job, every) = FrequentJobs[jobIndex];
            for (var back = FrequentMinutes; back >= 5; back -= 5)
            {
                var scheduledAt = minute0.AddMinutes(-back);
                if (scheduledAt.Minute % every != 0)
                {
                    continue;
                }

                runs.Add(Run(job, scheduledAt, TimeSpan.FromMilliseconds(20 + ((jobIndex * 37) + back) % 130), JobRunState.Succeeded, PrimaryNode));
            }
        }

        return runs;
    }

    /// <summary>
    /// 拼一条已结束的运行记录
    /// </summary>
    /// <remarks>
    /// 计划触发的运行用代码作业的缺省触发器；开始比计划晚几十毫秒到一秒（轮询间隔）
    /// </remarks>
    /// <param name="job">作业名</param>
    /// <param name="scheduledAt">计划执行的时间</param>
    /// <param name="duration">耗时</param>
    /// <param name="state">结束时的状态</param>
    /// <param name="node">运行所在的节点</param>
    /// <param name="trigger">触发方式，缺省按计划触发</param>
    /// <param name="triggerName">触发器名；为空即代码作业的缺省触发器</param>
    /// <returns>运行记录，错误信息由调用方补</returns>
    private static JobRunRecord Run(string job, DateTimeOffset scheduledAt, TimeSpan duration, JobRunState state, string node, JobTrigger trigger = JobTrigger.Schedule, string? triggerName = null)
    {
        var startedAt = scheduledAt.AddMilliseconds(40 + (scheduledAt.Minute * 13 % 900));
        return new JobRunRecord
        {
            Id = JobRun.NewId(),
            Job = new JobName(job),
            TriggerName = triggerName ?? JobTriggerDefinition.DefaultName,
            Trigger = trigger,
            ScheduledAt = scheduledAt,
            StartedAt = startedAt,
            CompletedAt = startedAt + duration,
            State = state,
            NodeId = node,
        };
    }
}
