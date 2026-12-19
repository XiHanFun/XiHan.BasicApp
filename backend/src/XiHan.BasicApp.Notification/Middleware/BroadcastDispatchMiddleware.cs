// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Notification.Jobs;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;

namespace XiHan.BasicApp.Notification.Middleware;

/// <summary>
/// 一次调用里记下了群发的投递，提交之后把投递作业入队
/// </summary>
/// <remarks>
/// 发布、重投与删除群发只在请求里改投递行，投递在作业里做；入队要等这些行提交之后，否则作业可能先跑、看不到它们
/// 排在 Transaction 阶段开头、工作单元之外。入队失败只记日志：作业每 5 分钟还会兜底跑一次
/// </remarks>
/// <param name="logger">日志</param>
public sealed partial class BroadcastDispatchMiddleware(ILogger<BroadcastDispatchMiddleware> logger) : IPipelineMiddleware
{
    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        // 先让里面的（含事务提交）全部跑完，投递行落库之后才谈入队
        await nextStep(context).ConfigureAwait(false);
        var signal = context.Services.GetService<BroadcastSignal>();
        // 这次调用没动过群发的投递，或调用失败已经回滚，都不用入队
        if (signal is null || !signal.Requested || (context.FindOutcome().TryGetValue(out var outcome) && outcome.IsFailure))
        {
            return;
        }

        // 行已经提交，入队不跟着请求取消
        signal.Reset();
        var queued = await context.Services.GetRequiredService<IJobScheduler>().EnqueueAsync(new JobName(BroadcastDeliveryJob.Name), null, CancellationToken.None).ConfigureAwait(false);
        if (queued.IsFailure)
        {
            LogEnqueueFailed(logger, queued.Error!.Code);
        }
    }

    /// <summary>
    /// 记下投递作业没入队，等定时兜底
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "Queueing the tenant broadcast delivery failed ({Code}); the scheduled run will pick it up.")]
    private static partial void LogEnqueueFailed(ILogger logger, string code);
}

/// <summary>
/// 这次调用改了群发的投递，要在提交后入队投递作业（作用域）
/// </summary>
public sealed class BroadcastSignal
{
    /// <summary>
    /// 是否要入队
    /// </summary>
    public bool Requested { get; private set; }

    /// <summary>
    /// 记下要入队
    /// </summary>
    public void Request() => Requested = true;

    /// <summary>
    /// 入队之后清掉
    /// </summary>
    public void Reset() => Requested = false;
}
