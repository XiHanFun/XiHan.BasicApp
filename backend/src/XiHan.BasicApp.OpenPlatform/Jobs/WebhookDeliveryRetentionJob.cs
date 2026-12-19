// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.OpenPlatform.Jobs;

/// <summary>
/// 投递记录保留清理：删除早于保留期的 Webhook 投递
/// </summary>
/// <remarks>
/// 保留天数读平台参数 <see cref="RetentionDaysConfigKey"/>（1 到 <see cref="MaxRetentionDays"/>），没建即 <see cref="DefaultRetentionDays"/>，值不合法直接失败（不按错误的保留期删数据）
/// 两侧的投递都在平台库，按入队时间删；还在等待的不删，结束之后下一轮再删，免得轮到它时找不到记录
/// 只看起始月份早于截止时间的月表，逐表逐批（每批 <see cref="BatchSize"/> 条，一批一个工作单元）按主键删；一张表失败只记日志、计入失败，不影响别的表
/// </remarks>
/// <param name="readers">参数读取（没装 Settings 即用缺省值）</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class WebhookDeliveryRetentionJob(IEnumerable<IConfigValueReader> readers, IServiceScopeFactory scopes, TimeProvider clock, ILogger<WebhookDeliveryRetentionJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "openplatform.webhook-deliveries.cleanup";

    /// <summary>
    /// 保留天数的参数键
    /// </summary>
    public const string RetentionDaysConfigKey = "openplatform.webhook-deliveries.retention-days";

    /// <summary>
    /// 缺省保留天数
    /// </summary>
    public const int DefaultRetentionDays = 30;

    /// <summary>
    /// 保留天数的上限（十年）
    /// </summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>
    /// 一批删除的条数
    /// </summary>
    public const int BatchSize = 1000;

    /// <summary>
    /// 每天 04:15
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("15 4 * * *");

    /// <summary>
    /// 保留天数内建参数的元数据
    /// </summary>
    public static ConfigDescriptor RetentionDaysConfig { get; } = new(
        RetentionDaysConfigKey,
        "Webhook 投递记录保留天数",
        "开放平台",
        ConfigDataType.Number,
        "30",
        "出站 Webhook 投递记录保留的天数（1–3650 的整数），保留清理作业按入队时间删掉更早的（还在等待的除外）；只认平台的，写错即清理失败",
        Order: 610);

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        // 保留天数写错就整次失败，不拿错的期限去删数据
        var days = await RetentionDaysAsync(context).ConfigureAwait(false);
        if (!days.TryGetValue(out var retention))
        {
            return days.Error!;
        }

        var cancellationToken = context.CancellationToken;
        var cutoff = clock.GetUtcNow().AddDays(-retention).UtcDateTime;
        // 起始月份不早于截止时间的月表整张都还在保留期内，不用看
        var tables = await StoreScope.ReadAsync(scopes, (services, _) => Task.FromResult(ClientOf(services).SplitHelper<SysWebhookDelivery>().GetTables().Where(t => t.Date < cutoff).Select(static t => t.TableName).ToList()), cancellationToken).ConfigureAwait(false);
        var removed = 0L;
        var failures = 0;
        foreach (var table in tables)
        {
            try
            {
                removed += await PurgeAsync(table, cutoff, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // 一张表删不动不影响别的表，最后按失败处数算这次的结果
                failures++;
                LogPurgeFailed(logger, exception, table);
            }
        }

        LogPurged(logger, retention, cutoff, removed, failures);
        return TenantSides.Outcome(Name, failures);
    }

    /// <summary>
    /// 一张月表的清理：逐批取出早于截止时间、已经结束的主键再删，取不满一批即结束
    /// </summary>
    /// <param name="table">月表的表名</param>
    /// <param name="cutoff">截止时间（UTC），早于它的删除</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删掉的条数</returns>
    private async Task<long> PurgeAsync(string table, DateTime cutoff, CancellationToken cancellationToken)
    {
        var removed = 0L;
        while (true)
        {
            var batch = 0;
            // 每批一个独立的工作单元：不长时间占着锁，中途失败时删过的批次已经落定
            (await StoreScope.WriteAsync(scopes, async (services, ct) =>
            {
                var client = ClientOf(services);
                // 还在等待重试的不删，等它有了结论再由后面的清理删
                var ids = await client.Queryable<SysWebhookDelivery>().AS(table)
                    .Where(e => e.CreatedAt < cutoff && e.Status != WebhookDeliveryStatus.Pending)
                    .OrderBy(e => e.Id).Take(BatchSize).Select(e => e.Id).ToListAsync(ct).ConfigureAwait(false);
                batch = ids.Count == 0 ? 0 : await client.Deleteable<SysWebhookDelivery>().AS(table).In(ids).ExecuteCommandAsync(ct).ConfigureAwait(false);
                return Result.Success();
            }, cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
            removed += batch;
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
    /// 参数没建用缺省值；建了必须是 1 到 <see cref="MaxRetentionDays"/> 的整数
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>保留天数；参数读取失败或值不合法为失败</returns>
    private async ValueTask<Result<int>> RetentionDaysAsync(InvocationContext context)
    {
        // 没装 Settings 就没有参数可读，用缺省值
        if (readers.FirstOrDefault() is not { } reader)
        {
            return DefaultRetentionDays;
        }

        var configured = await reader.GetAsync(RetentionDaysConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 参数还没建，同样用缺省值
        if (!value.TryGetValue(out var text))
        {
            return DefaultRetentionDays;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= MaxRetentionDays
            ? days
            : Error.Validation(OpenPlatformErrors.RetentionInvalid, OpenPlatformMessages.WebhookDeliveryRetentionInvalid, MessageArguments.Of(("value", text)));
    }

    /// <summary>
    /// 投递记录表所在的连接
    /// </summary>
    /// <param name="services">当前作用域的服务</param>
    /// <returns>连接</returns>
    private static ISqlSugarClient ClientOf(IServiceProvider services)
        => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysWebhookDelivery));

    /// <summary>
    /// 记信息：这次清理删了多少
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="days">保留天数</param>
    /// <param name="cutoff">截止时间（UTC）</param>
    /// <param name="removed">删掉的条数</param>
    /// <param name="failures">失败的表数</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Webhook delivery retention ({Days} days, before {Cutoff:O}) removed {Removed} deliveries with {Failures} failures.")]
    private static partial void LogPurged(ILogger logger, int days, DateTime cutoff, long removed, int failures);

    /// <summary>
    /// 记错误：一张月表清理失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="table">月表的表名</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Webhook delivery retention failed for table '{Table}'.")]
    private static partial void LogPurgeFailed(ILogger logger, Exception exception, string table);
}
