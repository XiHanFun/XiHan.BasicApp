// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;

namespace XiHan.BasicApp.OpenPlatform.Jobs;

/// <summary>
/// Webhook 记录的保留清理：入站报文与出站投递共用
/// </summary>
/// <remarks>
/// 保留天数读平台参数（见 <see cref="RetentionDays"/>），值不合法直接失败，不按错误的保留期删数据
/// 只看起始月份早于截止时间的月表，逐表逐批（每批 <see cref="BatchSize"/> 条，一批一个工作单元）按主键删；一张表失败只记日志、计入失败，不影响别的表
/// </remarks>
/// <typeparam name="TRecord">按月分表的记录</typeparam>
/// <param name="readers">参数读取（没装 Settings 即用缺省值）</param>
/// <param name="sides">各侧，写失败原因用</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public abstract partial class WebhookRetentionJob<TRecord>(IEnumerable<IConfigValueReader> readers, TenantSides sides, IServiceScopeFactory scopes, TimeProvider clock, ILogger logger) : IJob
    where TRecord : AppEntity, new()
{
    /// <summary>
    /// 一批删除的条数
    /// </summary>
    public const int BatchSize = 1000;

    /// <summary>
    /// 作业名
    /// </summary>
    protected abstract string JobName { get; }

    /// <summary>
    /// 保留天数的参数键
    /// </summary>
    protected abstract string ConfigKey { get; }

    /// <summary>
    /// 缺省保留天数
    /// </summary>
    protected abstract int FallbackDays { get; }

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        // 保留天数写错就整次失败，不拿错的期限去删数据
        var days = await RetentionDays.ReadAsync(readers.FirstOrDefault(), ConfigKey, FallbackDays, Invalid, context).ConfigureAwait(false);
        if (!days.TryGetValue(out var retention))
        {
            return days.Error!;
        }

        var cancellationToken = context.CancellationToken;
        var cutoff = clock.GetUtcNow().AddDays(-retention).UtcDateTime;
        // 起始月份不早于截止时间的月表整张都还在保留期内，不用看
        var tables = await StoreScope.ReadAsync(scopes, (services, _) => Task.FromResult(ClientOf(services).SplitHelper<TRecord>().GetTables().Where(t => t.Date < cutoff).Select(static t => t.TableName).ToList()), cancellationToken).ConfigureAwait(false);
        var removed = 0L;
        var failures = new SweepFailures();
        foreach (var table in tables)
        {
            try
            {
                removed += await PurgeAsync(table, cutoff, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // 一张表删不动不影响别的表，最后按失败处数算这次的结果
                failures.Add(TenantIds.Platform, table, exception);
                LogPurgeFailed(logger, exception, JobName, table);
            }
        }

        LogPurged(logger, JobName, retention, cutoff, removed, failures.Count);
        return await sides.OutcomeAsync(JobName, failures, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 哪些行到期该删
    /// </summary>
    /// <param name="cutoff">截止时间（UTC），早于它的到期</param>
    /// <returns>到期的条件</returns>
    protected abstract Expression<Func<TRecord, bool>> Expired(DateTime cutoff);

    /// <summary>
    /// 保留天数写错时的错误
    /// </summary>
    /// <param name="value">写错的值</param>
    /// <returns>错误</returns>
    protected abstract Error Invalid(string value);

    /// <summary>
    /// 一张月表的清理：逐批取出到期的主键再删，取不满一批即结束
    /// </summary>
    /// <param name="table">月表的表名</param>
    /// <param name="cutoff">截止时间（UTC）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉的条数</returns>
    private async Task<long> PurgeAsync(string table, DateTime cutoff, CancellationToken cancellationToken)
    {
        var expired = Expired(cutoff);
        var removed = 0L;
        while (true)
        {
            // 每批一个独立的工作单元：不长时间占着锁，中途失败时删过的批次已经落定
            var batch = await StoreScope.InSideAsync(scopes, null, async (services, ct) =>
            {
                var client = ClientOf(services);
                var ids = await client.Queryable<TRecord>().AS(table).Where(expired).OrderBy(e => e.Id).Take(BatchSize).Select(e => e.Id).ToListAsync(ct).ConfigureAwait(false);
                return ids.Count == 0 ? 0 : await client.Deleteable<TRecord>().AS(table).In(ids).ExecuteCommandAsync(ct).ConfigureAwait(false);
            }, cancellationToken).ConfigureAwait(false);
            removed += batch;
            if (batch < BatchSize)
            {
                return removed;
            }
        }
    }

    /// <summary>
    /// 记录表所在的连接
    /// </summary>
    /// <param name="services">当前作用域的服务</param>
    /// <returns>连接</returns>
    private static ISqlSugarClient ClientOf(IServiceProvider services)
        => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(TRecord));

    /// <summary>
    /// 记信息：这次清理删了多少
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="job">作业名</param>
    /// <param name="days">保留天数</param>
    /// <param name="cutoff">截止时间（UTC）</param>
    /// <param name="removed">删掉的条数</param>
    /// <param name="failures">失败的表数</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Retention job '{Job}' ({Days} days, before {Cutoff:O}) removed {Removed} rows with {Failures} failures.")]
    private static partial void LogPurged(ILogger logger, string job, int days, DateTime cutoff, long removed, int failures);

    /// <summary>
    /// 记错误：一张月表清理失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="job">作业名</param>
    /// <param name="table">月表的表名</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Retention job '{Job}' failed for table '{Table}'.")]
    private static partial void LogPurgeFailed(ILogger logger, Exception exception, string job, string table);
}
