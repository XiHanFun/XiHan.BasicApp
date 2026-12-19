// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Messaging.Abstractions.Envelopes;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Messaging.Abstractions.Publishing;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Serialization;

namespace XiHan.BasicApp.Workflow.Handlers;

/// <summary>
/// 审批结束的转发
/// </summary>
/// <remarks>
/// 订阅框架的实例完成事件（竞争消费，信封带租户），审批业务的顶层实例转成公开事件 <see cref="Topics.WorkflowApprovalCompleted"/>，在这次投递的上下文里发布（信封补上同一个租户）
/// 转发的消息 ID 取原消息的：这条投递重投时订阅方按消息 ID 去重。不是审批业务、子流程、没有单据或结论的不转
/// </remarks>
/// <param name="registry">审批业务登记表（含插件贡献的）</param>
/// <param name="publisher">消息发布器</param>
/// <param name="clock">时间源</param>
public sealed class ApprovalCompletedRelay(WorkflowBusinessRegistry registry, IMessagePublisher publisher, TimeProvider clock) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        var data = WorkflowJson.DeserializeEvent(delivery.Envelope.Data.Span);
        // 子流程、没有单据或结论的，以及没登记成审批业务的流程，都不转发
        if (data.ParentInstanceId is not null
            || string.IsNullOrWhiteSpace(data.CorrelationId)
            || string.IsNullOrWhiteSpace(data.Outcome)
            || registry.Find(data.DefinitionName) is null)
        {
            return Result.Success();
        }

        var completed = new ApprovalCompleted(data.DefinitionName, data.CorrelationId, WorkflowIds.ToContract(data.InstanceId), data.Outcome, WorkflowIds.UserOf(data.StarterId), clock.GetUtcNow());
        // 沿用原消息的 ID，重投时订阅方按它去重
        var envelope = new MessageEnvelope
        {
            Id = delivery.Envelope.Id,
            Source = "/" + Topics.WorkflowApprovalCompleted,
            Type = Topics.WorkflowApprovalCompleted,
            Time = completed.OccurredAt,
            Subject = completed.BusinessId,
            Data = JsonSerializer.SerializeToUtf8Bytes(completed, PublicEventsJsonContext.Default.ApprovalCompleted),
        };
        return await publisher.PublishAsync(Topics.WorkflowApprovalCompleted, envelope, context.CancellationToken).ConfigureAwait(false);
    }
}
