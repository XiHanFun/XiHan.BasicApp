// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.Framework.Workflow.Abstractions.Activities;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 一条待办可以退回到的节点
/// </summary>
/// <remarks>
/// 退回是跳转：取消实例里所有在办的节点、清掉汇合的等待，再从目标节点重新执行。所以目标要是实例走到它时只有它一个在执行的点，
/// 重跑才和当初一样；落在并行分支里的节点重跑后另一支不会再来，汇合永远等不齐。候选是同时满足下面几条的节点：
/// 定义里能走到当前节点；最近一次执行已完成，并且在当前节点到达之前；是有人办理过的审批节点（自动处理与超时的不算）或并行网关（整段并行重来）；
/// 执行期间没有别的节点在执行，开始时也没有别的分支停在汇合处等着
/// </remarks>
public static class WorkflowReturnTargets
{
    /// <summary>
    /// 可以退回到的节点，最近走过的在前（第一个即「上一步」）
    /// </summary>
    /// <param name="definition">实例所用的定义</param>
    /// <param name="history">实例的节点执行历史</param>
    /// <param name="task">调用方的待办</param>
    /// <returns>一个都没有时为空，这条待办就不能退回</returns>
    public static IReadOnlyList<WorkflowNode> Of(WorkflowDefinition definition, IReadOnlyList<WorkflowNodeInstance> history, UserTask task)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(task);
        // 历史里没有待办所在的节点实例，算不出上一步
        if (history.FirstOrDefault(n => string.Equals(n.Id, task.NodeInstanceId, StringComparison.Ordinal)) is not { } current)
        {
            return [];
        }

        var upstream = Upstream(definition, current.NodeId);
        var candidates = new List<(WorkflowNodeInstance Instance, WorkflowNode Node)>();
        // 同一个节点退回重走过会有多次执行，只看最近一次
        foreach (var latest in history.Select(static (n, i) => (Node: n, Index: i)).GroupBy(static n => n.Node.NodeId, StringComparer.Ordinal).Select(static g => g.OrderBy(static n => n.Node.StartedAt).ThenBy(static n => n.Index).Last().Node))
        {
            // 当前节点自己、没正常走完的、当前节点到达之后才结束的、走不到当前节点的，都不是上一步；
            // 不是有人办理过的审批或并行网关，或者当时还有别的分支在走的，退回去重跑会和当初不一样
            if (string.Equals(latest.NodeId, current.NodeId, StringComparison.Ordinal)
                || latest.Status != WorkflowNodeInstanceStatus.Completed
                || latest.EndedAt is not { } ended
                || ended > current.StartedAt
                || !upstream.Contains(latest.NodeId)
                || !definition.FindNode(latest.NodeId).TryGetValue(out var node)
                || !(IsParallel(node) || DecidedByPerson(node, latest))
                || Concurrent(definition, history, latest))
            {
                continue;
            }

            candidates.Add((latest, node));
        }

        return [.. candidates.OrderByDescending(static c => c.Instance.EndedAt).ThenByDescending(static c => c.Instance.StartedAt).Select(static c => c.Node)];
    }

    /// <summary>
    /// 定义里能走到 <paramref name="nodeId"/> 的节点
    /// </summary>
    /// <param name="definition">定义</param>
    /// <param name="nodeId">节点 ID</param>
    /// <returns>上游节点的 ID</returns>
    private static HashSet<string> Upstream(WorkflowDefinition definition, string nodeId)
    {
        var found = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Queue<string>([nodeId]);
        // 顺着连线往回走，走过的节点不再排队，定义里有环也能停下来
        while (pending.TryDequeue(out var target))
        {
            foreach (var transition in definition.Transitions.Where(t => string.Equals(t.TargetNodeId, target, StringComparison.Ordinal)))
            {
                if (found.Add(transition.SourceNodeId))
                {
                    pending.Enqueue(transition.SourceNodeId);
                }
            }
        }

        return found;
    }

    /// <summary>
    /// 是否并行网关
    /// </summary>
    /// <param name="node">节点</param>
    /// <returns>是并行网关为真</returns>
    private static bool IsParallel(WorkflowNode node) => string.Equals(node.ActivityType.Value, ActivityTypes.Parallel, StringComparison.Ordinal);

    /// <summary>
    /// 有人办理过的审批节点
    /// </summary>
    /// <remarks>
    /// 找不到人时的自动处理不写办理历史，超时完成的历史项没有办理人
    /// </remarks>
    /// <param name="node">节点</param>
    /// <param name="instance">节点的一次执行</param>
    /// <returns>办理历史里有一条写着办理人为真</returns>
    private static bool DecidedByPerson(WorkflowNode node, WorkflowNodeInstance instance)
        => string.Equals(node.ActivityType.Value, ActivityTypes.UserTask, StringComparison.Ordinal)
            && instance.State[UserTaskPayloadKeys.History] is JsonArray entries
            && entries.OfType<JsonObject>().Any(static e => WorkflowPayload.Text(e, UserTaskPayloadKeys.ActorId) is not null);

    /// <summary>
    /// 候选执行时还有别的分支在走
    /// </summary>
    /// <remarks>
    /// 一是执行期间有别的节点在执行（同一波里瞬时走过的网关与候选首尾相接，不算重叠）；
    /// 二是候选开始时有分支已经停在汇合处：某个节点完成后连到汇合节点，那之后到候选开始前汇合没有触发、实例也没有跳转（跳转会取消在办的节点、清掉汇合的等待）
    /// </remarks>
    /// <param name="definition">定义</param>
    /// <param name="history">实例的节点执行历史</param>
    /// <param name="candidate">候选的一次执行，已完成</param>
    /// <returns>有别的分支在走为真，这个候选不能退回</returns>
    private static bool Concurrent(WorkflowDefinition definition, IReadOnlyList<WorkflowNodeInstance> history, WorkflowNodeInstance candidate)
    {
        var ended = candidate.EndedAt!.Value;
        // 第一种：与别的节点在时间上有重叠，还没结束的当作一直在执行
        if (history.Any(o => !string.Equals(o.Id, candidate.Id, StringComparison.Ordinal) && o.StartedAt < ended && (o.EndedAt ?? DateTimeOffset.MaxValue) > candidate.StartedAt))
        {
            return true;
        }

        // 第二种：有分支停在汇合处。定义里没有汇合节点就不会有
        var joins = definition.Nodes.Where(static n => string.Equals(n.ActivityType.Value, ActivityTypes.Join, StringComparison.Ordinal)).Select(static n => n.Id).ToHashSet(StringComparer.Ordinal);
        if (joins.Count == 0)
        {
            return false;
        }

        // 候选开始之前完成的节点，逐个看它后面的汇合等齐了没有
        foreach (var arrived in history.Where(o => !string.Equals(o.Id, candidate.Id, StringComparison.Ordinal) && o.Status == WorkflowNodeInstanceStatus.Completed && o.EndedAt <= candidate.StartedAt))
        {
            var from = arrived.EndedAt!.Value;
            foreach (var join in definition.Transitions.Where(t => string.Equals(t.SourceNodeId, arrived.NodeId, StringComparison.Ordinal) && joins.Contains(t.TargetNodeId)).Select(static t => t.TargetNodeId))
            {
                // 候选开始之前汇合已触发，或有节点被取消（跳转把等待清掉了），就不算还停着
                var settled = history.Any(o => (string.Equals(o.NodeId, join, StringComparison.Ordinal) && o.StartedAt >= from && o.StartedAt <= candidate.StartedAt)
                    || (o.Status == WorkflowNodeInstanceStatus.Canceled && o.EndedAt >= from && o.EndedAt <= candidate.StartedAt));
                if (!settled)
                {
                    return true;
                }
            }
        }

        return false;
    }
}
