// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;

namespace XiHan.BasicApp.Files.Jobs;

/// <summary>
/// 分片上传的过期处理
/// </summary>
/// <remarks>
/// 内建作业，每小时一次：平台与目录里的每个租户逐个作用域、逐批（一批一个工作单元）把过了时限的分片上传记为过期，放弃存储里的分片
/// 一个作用域失败只记日志、计入失败，不影响其他。操作里遇到过时限的上传也按过期回答，不等这个作业
/// </remarks>
/// <param name="sides">要处理的各侧</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="logger">日志</param>
public sealed partial class FileUploadExpiryJob(TenantSides sides, IServiceScopeFactory scopes, ILogger<FileUploadExpiryJob> logger) : IJob
{
    /// <summary>
    /// 作业名
    /// </summary>
    public const string Name = "files.uploads.expire";

    /// <summary>
    /// 计划：每小时第 15 分钟
    /// </summary>
    public static JobSchedule Schedule { get; } = JobSchedule.FromCron("15 * * * *");

    /// <inheritdoc />
    public async ValueTask<Result> RunAsync(JobRun run, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var expired = 0;
        var failures = new SweepFailures();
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
                int batch;
                // 取满一批说明可能还有，接着取；处理过的不再是上传中，不会重复取到
                do
                {
                    batch = await StoreScope.InSideAsync(scopes, side, (services, ct) => services.GetRequiredService<FileUploadService>().ExpireAsync(side, ct), cancellationToken).ConfigureAwait(false);
                    expired += batch;
                }
                while (batch == FileUploadService.ExpireBatchSize);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                failures.Add(side, exception);
                LogExpireFailed(logger, exception, side);
            }
        }

        // 有一侧失败，这次运行就算失败，作业页看得出来
        LogExpired(logger, expired, failures.Count);
        return await sides.OutcomeAsync(Name, failures, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 记一条信息：这次处理了多少条、几侧失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="expired">记为过期的条数</param>
    /// <param name="failures">失败的侧数</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "File upload expiry marked {Expired} uploads expired with {Failures} failures.")]
    private static partial void LogExpired(ILogger logger, int expired, int failures);

    /// <summary>
    /// 记一条错误：一侧处理失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="side">侧</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "File upload expiry failed for side '{Side}'.")]
    private static partial void LogExpireFailed(ILogger logger, Exception exception, string side);
}
