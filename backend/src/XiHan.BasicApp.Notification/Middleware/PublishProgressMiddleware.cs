// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Operations.Notifications;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Middleware;

/// <summary>
/// 把通知发布的开始与失败推给发布人
/// </summary>
/// <remarks>
/// 发布时灵动岛先显示「正在发布」，失败时收尾并写明原因。成功带着接收人数，由 <see cref="PublishNotification"/> 随提交发出
/// 排在 Transaction 阶段开头、工作单元之外：这两条不随事务生效，要在事务开始前、回滚之后立即发出，提交失败与异常也要让那一条收尾。排在授权之后，没有发布权限的调用什么也收不到
/// </remarks>
public sealed class PublishProgressMiddleware : IPipelineMiddleware
{
    /// <inheritdoc />
    public async ValueTask InvokeAsync(InvocationContext context, PipelineStep nextStep)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(nextStep);
        // 只管发布通知这一个操作，还要知道推给谁；其余调用直接放行
        if (!context.FindOperation().TryGetValue(out var operation)
            || !string.Equals(operation.Id, PublishNotification.Id, StringComparison.Ordinal)
            || NotificationService.CallerOf(context) is not { } publisher)
        {
            await nextStep(context).ConfigureAwait(false);
            return;
        }

        var taskId = NotificationService.PublishTaskIdOf(context);
        var audience = RealtimeAudience.UsersIn(SideRows.SideOf(context), [publisher]);
        // 事务开始之前先推一条「正在发布」
        await SendAsync(context, audience, TaskProgressPayload.Running(taskId, context.Localize(NotificationMessages.PublishProgressRunning))).ConfigureAwait(false);
        var finished = false;
        string? reason = null;
        try
        {
            await nextStep(context).ConfigureAwait(false);
            var failed = context.FindOutcome().TryGetValue(out var outcome) && outcome.IsFailure;
            reason = failed ? context.Localize(outcome.Error!) : null;
            finished = !failed;
        }
        finally
        {
            // 失败、提交不成或抛了异常都在这里收尾；成功那条由操作推，随提交发出
            if (!finished)
            {
                await SendAsync(context, audience, TaskProgressPayload.Failed(taskId, context.Localize(NotificationMessages.PublishProgressFailed), reason)).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 立即推一条进度，不等事务
    /// </summary>
    /// <remarks>
    /// 没装实时推送即什么也不发；不跟着请求取消，免得灵动岛停在「正在发布」
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="audience">受众</param>
    /// <param name="payload">进度</param>
    private static async Task SendAsync(InvocationContext context, RealtimeAudience audience, TaskProgressPayload payload)
    {
        foreach (var push in context.Services.GetServices<IRealtimePush>())
        {
            await push.SendNowAsync(RealtimeHubs.Notification, audience, RealtimeMethods.TaskProgress, payload, NotificationJsonContext.Default.TaskProgressPayload, CancellationToken.None).ConfigureAwait(false);
        }
    }
}
