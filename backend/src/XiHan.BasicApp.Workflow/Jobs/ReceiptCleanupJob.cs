// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Workflow.Jobs;

/// <summary>
/// 已处理工作流事件回执的清理
/// </summary>
/// <remarks>
/// 内建作业（每天 4 点半）。回执只用来防同一事件被处理两次：事件至少投递一次，重投都在投递重试的时限之内，远短于 <see cref="Retention"/>，过了这么久的回执不会再用到
/// 平台与目录里的每个租户逐个作用域删除（独立库的租户先绑定分片，清的是它自己的库），逐批（每批 <see cref="BatchSize"/> 条，一批一个工作单元）；一个作用域失败只记日志、计入失败，不影响其他
/// </remarks>
/// <param name="sides">要清理的各侧</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class ReceiptCleanupJob(TenantSides sides, IServiceScopeFactory scopes, TimeProvider clock, ILogger<ReceiptCleanupJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "workflow.receipts.cleanup";

    /// <summary>
    /// 一批删除的条数
    /// </summary>
    public const int BatchSize = 1000;

    /// <summary>
    /// 回执保留多久（90 天）
    /// </summary>
    public static TimeSpan Retention { get; } = TimeSpan.FromDays(90);

    /// <summary>
    /// 调度：每天 4 点半
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("30 4 * * *");

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var cutoff = clock.GetUtcNow() - Retention;
        // 平台与每个租户各清一遍
        var listedSides = await sides.ListAsync(cancellationToken).ConfigureAwait(false);
        if (!listedSides.TryGetValue(out var sideIds))
        {
            return listedSides.Error!;
        }

        var removed = 0L;
        var failures = new SweepFailures();
        foreach (var side in sideIds)
        {
            try
            {
                removed += await PurgeAsync(side, cutoff, cancellationToken).ConfigureAwait(false);
            }
            // 一侧失败记下来接着清别的；取消不算失败，照常往外抛
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures.Add(side, exception);
                LogPurgeFailed(logger, exception, side);
            }
        }

        LogPurged(logger, cutoff, removed, failures.Count);
        return await sides.OutcomeAsync(Name, failures, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 一侧的清理：逐批取出过期回执的主键再删，取不满一批即结束
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="cutoff">早于这个时刻的回执删掉</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉的条数</returns>
    private async Task<long> PurgeAsync(string side, DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var removed = 0L;
        while (true)
        {
            // 每批另开作用域与事务：后面的批失败也不影响删完的批
            var batch = await StoreScope.InSideAsync(scopes, side, async (services, ct) =>
            {
                var client = services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysWorkflowMessageReceipt));
                var ids = await client.Queryable<SysWorkflowMessageReceipt>().Where(r => r.TenantId == side && r.CreatedAt < cutoff).OrderBy(r => r.Id).Take(BatchSize).Select(r => r.Id).ToListAsync(ct).ConfigureAwait(false);
                return ids.Count == 0 ? 0 : await client.Deleteable<SysWorkflowMessageReceipt>().In(ids).ExecuteCommandAsync(ct).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
            removed += batch;
            // 取不满一批就是删完了
            if (batch < BatchSize)
            {
                return removed;
            }
        }
    }

    /// <summary>
    /// 记一次清理的结果
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="cutoff">清理到哪个时刻</param>
    /// <param name="removed">删掉的条数</param>
    /// <param name="failures">失败的侧数</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Workflow receipt cleanup (before {Cutoff:O}) removed {Removed} receipts with {Failures} failures.")]
    private static partial void LogPurged(ILogger logger, DateTimeOffset cutoff, long removed, int failures);

    /// <summary>
    /// 记一侧清理失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="side">侧</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Workflow receipt cleanup failed for side '{Side}'.")]
    private static partial void LogPurgeFailed(ILogger logger, Exception exception, string side);
}
