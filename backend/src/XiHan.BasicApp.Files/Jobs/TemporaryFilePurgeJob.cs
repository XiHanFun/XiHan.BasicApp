// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Files.Jobs;

/// <summary>
/// 到期临时文件的清理
/// </summary>
/// <remarks>
/// 内建作业，每小时一次（写法照分片上传的过期处理）：平台与目录里的每个租户逐个作用域、
/// 逐批（每批 <see cref="FileService.PurgeBatchSize"/> 条，一批一个工作单元）删掉过了到期时间的临时文件，存储里不再被引用的对象一起删；
/// 一侧一次至多 <see cref="MaxBatchesPerSide"/> 批，积压的留给下一次。代码生成的产物包与导出中心的结果文件都在其列
/// 一个作用域失败只记日志、计入失败，不影响其他。读取侧本来就按到期拒绝，不等这个作业
/// </remarks>
/// <param name="sides">要处理的各侧</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="logger">日志</param>
public sealed partial class TemporaryFilePurgeJob(TenantSides sides, IServiceScopeFactory scopes, ILogger<TemporaryFilePurgeJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "files.temporary.purge";

    /// <summary>
    /// 一侧一次运行至多处理的批数
    /// </summary>
    public const int MaxBatchesPerSide = 20;

    /// <summary>
    /// 计划：每小时第 45 分钟
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("45 * * * *");

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var purged = 0;
        var failures = 0;
        var deferred = 0;
        var listedSides = await sides.ListAsync(cancellationToken).ConfigureAwait(false);
        if (!listedSides.TryGetValue(out var sideIds))
        {
            return listedSides.Error!;
        }

        // 逐侧处理：一侧出错记下来接着下一侧，取消则整个停下
        foreach (var side in sideIds)
        {
            try
            {
                var batches = 0;
                int batch;
                // 取满一批说明可能还有，接着删；一侧到了批数上限就停，免得积压多的占住整次运行
                do
                {
                    batch = await InScopeAsync(side, cancellationToken).ConfigureAwait(false);
                    purged += batch;
                    batches++;
                }
                while (batch == FileService.PurgeBatchSize && batches < MaxBatchesPerSide);

                // 停下时最后一批仍是满的：这一侧还有剩，留给下一次
                if (batch == FileService.PurgeBatchSize)
                {
                    deferred++;
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures++;
                LogPurgeFailed(logger, exception, side);
            }
        }

        // 有一侧失败，这次运行就算失败；有剩余不算失败，只写进日志
        LogPurged(logger, purged, deferred, failures);
        return TenantSides.Outcome(Name, failures);
    }

    /// <summary>
    /// 在独立作用域、带租户的工作单元里处理一批
    /// </summary>
    /// <remarks>
    /// 成功即提交，抛出即回滚
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这一批删除的条数</returns>
    private async Task<int> InScopeAsync(string side, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        // 独立库的租户：先按租户目录绑定分片，处理的是它自己的库
        (await scope.ServiceProvider.GetRequiredService<TenantShardScope>().BindTenantAsync(side, cancellationToken).ConfigureAwait(false)).ToResult().ThrowIfFailure();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginAsync(new UnitOfWorkOptions { TenantId = side }, cancellationToken).ConfigureAwait(false);
        try
        {
            var count = await scope.ServiceProvider.GetRequiredService<FileService>().PurgeExpiredAsync(side, cancellationToken).ConfigureAwait(false);
            (await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
            return count;
        }
        catch
        {
            // 提交失败时工作单元可能已经结束，还开着才回滚
            if (unitOfWork.State == UnitOfWorkState.Active)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>
    /// 记一条信息：删了多少条、几侧有剩余、几侧失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="purged">删除的条数</param>
    /// <param name="deferred">还有剩余的侧数</param>
    /// <param name="failures">失败的侧数</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Temporary file purge deleted {Purged} expired files; {Deferred} sides have more left for the next run; {Failures} failures.")]
    private static partial void LogPurged(ILogger logger, int purged, int deferred, int failures);

    /// <summary>
    /// 记一条错误：一侧清理失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="side">侧</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Temporary file purge failed for side '{Side}'.")]
    private static partial void LogPurgeFailed(ILogger logger, Exception exception, string side);
}
