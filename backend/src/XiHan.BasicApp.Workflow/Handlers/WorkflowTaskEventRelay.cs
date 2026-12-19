// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Messaging.Abstractions.Envelopes;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Messaging.Abstractions.Publishing;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Events;
using XiHan.Framework.Workflow.Abstractions.Serialization;

namespace XiHan.BasicApp.Workflow.Handlers;

/// <summary>
/// 待办事件的转发
/// </summary>
/// <remarks>
/// 订阅框架的任务到达、办理、退回、转办、催办、撤下与撤销事件（竞争消费，信封带租户），转成同名的公开事件（载荷 <see cref="WorkflowTaskChanged"/>），在这次投递的上下文里发布（信封补上同一个租户）
/// 转发的消息 ID 取原消息的：这条投递重投时订阅方按消息 ID 去重
/// </remarks>
/// <param name="publisher">消息发布器</param>
/// <param name="clock">时间源</param>
public sealed class WorkflowTaskEventRelay(IMessagePublisher publisher, TimeProvider clock) : IMessageHandler
{
    /// <summary>
    /// 框架的任务主题到公开事件主题
    /// </summary>
    public static FrozenDictionary<string, string> Relayed { get; } = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        [WorkflowTopics.TaskCreated] = Topics.WorkflowTaskCreated,
        [WorkflowTopics.TaskCompleted] = Topics.WorkflowTaskCompleted,
        [WorkflowTopics.TaskReturned] = Topics.WorkflowTaskReturned,
        [WorkflowTopics.TaskTransferred] = Topics.WorkflowTaskTransferred,
        [WorkflowTopics.TaskUrged] = Topics.WorkflowTaskUrged,
        [WorkflowTopics.TaskRemoved] = Topics.WorkflowTaskRemoved,
        [WorkflowTopics.TaskRevoked] = Topics.WorkflowTaskRevoked,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        // 对照表里没有的主题不转发
        if (!Relayed.TryGetValue(delivery.Topic, out var topic))
        {
            return Result.Success();
        }

        var data = WorkflowJson.DeserializeEvent(delivery.Envelope.Data.Span);
        var changed = new WorkflowTaskChanged(
            data.DefinitionName,
            WorkflowIds.ToContract(data.InstanceId),
            data.Title,
            data.CorrelationId,
            data.NodeId,
            WorkflowIds.ToContractOrNull(data.TaskId),
            WorkflowIds.UserOf(data.AssigneeId),
            WorkflowIds.UserOf(data.ActorId),
            data.Outcome,
            data.Reason,
            clock.GetUtcNow());
        // 沿用原消息的 ID，重投时订阅方按它去重
        var envelope = new MessageEnvelope
        {
            Id = delivery.Envelope.Id,
            Source = "/" + topic,
            Type = topic,
            Time = changed.OccurredAt,
            Subject = (changed.TaskId ?? changed.InstanceId).ToString(),
            Data = JsonSerializer.SerializeToUtf8Bytes(changed, PublicEventsJsonContext.Default.WorkflowTaskChanged),
        };
        return await publisher.PublishAsync(topic, envelope, context.CancellationToken).ConfigureAwait(false);
    }
}
