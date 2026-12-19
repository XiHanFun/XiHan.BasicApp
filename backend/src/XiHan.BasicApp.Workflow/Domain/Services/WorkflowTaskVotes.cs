// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.Framework.Workflow.Abstractions.Activities;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;
using XiHan.Framework.Workflow.Abstractions.Values;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 审批节点上的票：减签与撤销的候选
/// </summary>
/// <remarks>
/// 读节点实例的状态（<c>assignees</c>、<c>approved</c>、<c>rejected</c>、<c>claimedBy</c>、<c>history</c>），只决定审批详情里给不给入口；
/// 办理时由引擎在实例锁里按同一规则再判定，判定不过的照引擎的错误返回
/// </remarks>
public static class WorkflowTaskVotes
{
    /// <summary>
    /// 可以减掉的受理人
    /// </summary>
    /// <remarks>
    /// 同一节点还没办理的受理人，不含调用方；依次审批只有排在当前这一位之后的
    /// </remarks>
    /// <param name="node">待办所在的节点实例</param>
    /// <param name="declared">定义里的节点（取完成策略）</param>
    /// <param name="me">调用方</param>
    /// <returns>引擎里的用户标识；没有节点实例或没人可减时为空</returns>
    public static IReadOnlyList<string> Removable(WorkflowNodeInstance? node, WorkflowNode? declared, string me)
    {
        if (node is null)
        {
            return [];
        }

        // 受理人和已经投过的票都记在节点状态里，完成策略写在定义上
        var assignees = Strings(node.State, UserTaskPayloadKeys.Assignees);
        var approved = Strings(node.State, UserTaskPayloadKeys.Approved);
        var rejected = Strings(node.State, UserTaskPayloadKeys.Rejected);
        var sequential = declared is not null
            && declared.Properties.TryGetPropertyValue(UserTaskActivity.CompletionPolicyProperty, out var raw)
            && raw is JsonValue value
            && string.Equals(WorkflowValues.AsString(value), nameof(UserTaskCompletionPolicy.Sequential), StringComparison.OrdinalIgnoreCase);
        // 去掉自己和投过票的。依次审批时已同意的人数就是现在轮到的位置，排在它后面的才能减
        return assignees
            .Where((assignee, index) => !string.Equals(assignee, me, StringComparison.Ordinal)
                && !approved.Contains(assignee, StringComparer.Ordinal)
                && !rejected.Contains(assignee, StringComparer.Ordinal)
                && (!sequential || index > approved.Count))
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// 调用方可以撤销的那次办理
    /// </summary>
    /// <remarks>
    /// 调用方最近办理过的审批节点：节点还在等别人时撤销这一票；节点已完成时要这一票是最后一票，且之后到达的只有还没人动过的审批节点（中间只隔条件分支）
    /// </remarks>
    /// <param name="instance">流程实例</param>
    /// <param name="nodes">实例的节点执行历史</param>
    /// <param name="me">调用方</param>
    /// <returns>节点实例与撤掉的那一票的结论；没有可撤销的为空</returns>
    public static WorkflowRevocable? Revocable(WorkflowInstance instance, IReadOnlyList<WorkflowNodeInstance> nodes, string me)
    {
        ArgumentNullException.ThrowIfNull(instance);
        ArgumentNullException.ThrowIfNull(nodes);
        // 挂起、故障与已结束的流程都不能撤销
        if (instance.Status != WorkflowInstanceStatus.Running)
        {
            return null;
        }

        // 调用方最近投过票的那个审批节点
        var node = nodes
            .Where(static n => n.ActivityType.Value == ActivityTypes.UserTask)
            .OrderByDescending(static n => n.StartedAt)
            .FirstOrDefault(n => LastVote(n.State, me) is not null);
        if (node is null || LastVote(node.State, me) is not { } vote)
        {
            return null;
        }

        // 节点还在等别人：自己的票还在就能撤。节点已完成：自己要是最后一票，而且下一步还没人动过
        var revocable = node.Status switch
        {
            WorkflowNodeInstanceStatus.Suspended => Strings(node.State, UserTaskPayloadKeys.Approved).Contains(me, StringComparer.Ordinal)
                || Strings(node.State, UserTaskPayloadKeys.Rejected).Contains(me, StringComparer.Ordinal),
            WorkflowNodeInstanceStatus.Completed => LastVote(node.State, null) is { } last && string.Equals(last.Actor, me, StringComparison.Ordinal) && Untouched(nodes, node),
            _ => false,
        };
        return revocable ? new WorkflowRevocable(node, vote.Outcome) : null;
    }

    /// <summary>
    /// 节点完成之后到达的只有还没人动过的审批节点，中间只隔条件分支
    /// </summary>
    /// <param name="nodes">实例的节点执行历史</param>
    /// <param name="completed">已完成的节点</param>
    /// <returns>后面到达的都还没人动过为真；后面一个节点都没有时为假</returns>
    private static bool Untouched(IReadOnlyList<WorkflowNodeInstance> nodes, WorkflowNodeInstance completed)
    {
        if (completed.EndedAt is not { } ended)
        {
            return false;
        }

        // 这个节点结束之后才开始的就是后续节点
        var after = nodes.Where(n => !string.Equals(n.Id, completed.Id, StringComparison.Ordinal) && n.StartedAt >= ended).ToList();
        return after.Count > 0 && after.All(static n => n.Status switch
        {
            // 还在等的：要是审批节点，而且没有办理历史、没有票、也没人认领
            WorkflowNodeInstanceStatus.Running or WorkflowNodeInstanceStatus.Suspended => n.ActivityType.Value == ActivityTypes.UserTask
                && (n.State[UserTaskPayloadKeys.History] as JsonArray ?? []).Count == 0
                && Strings(n.State, UserTaskPayloadKeys.Approved).Count == 0
                && Strings(n.State, UserTaskPayloadKeys.Rejected).Count == 0
                && string.IsNullOrEmpty(WorkflowPayload.Text(n.State, UserTaskPayloadKeys.ClaimedBy)),
            // 已经走过的：只允许是条件分支，别的节点走过了就撤不回来
            WorkflowNodeInstanceStatus.Completed => n.ActivityType.Value == ActivityTypes.Decision,
            _ => false,
        });
    }

    /// <summary>
    /// 节点历史里的最后一票
    /// </summary>
    /// <remarks>
    /// 给了 <paramref name="actorId"/> 只看这个人的条目；最后一条是退回、撤销、超时或重新提交时没有一票
    /// </remarks>
    /// <param name="state">节点状态</param>
    /// <param name="actorId">办理人；为空时不限是谁</param>
    /// <returns>办理人与结论；没有历史或最后一条不是投票时为空</returns>
    private static (string Actor, string Outcome)? LastVote(JsonObject state, string? actorId)
    {
        if (state[UserTaskPayloadKeys.History] is not JsonArray history)
        {
            return null;
        }

        // 从后往前找到第一条符合的就下结论，不再往前翻
        for (var index = history.Count - 1; index >= 0; index--)
        {
            if (history[index] is not JsonObject entry)
            {
                continue;
            }

            var actor = WorkflowPayload.Text(entry, UserTaskPayloadKeys.ActorId);
            if (actorId is not null && !string.Equals(actor, actorId, StringComparison.Ordinal))
            {
                continue;
            }

            var outcome = WorkflowPayload.Text(entry, UserTaskPayloadKeys.Outcome);
            // 退回、撤销、超时与重新提交也写在历史里，但都不是一票
            return string.IsNullOrEmpty(actor) || outcome is null or UserTaskOutcomes.Returned or UserTaskOutcomes.Revoked or UserTaskOutcomes.Timeout or UserTaskOutcomes.Resubmitted
                ? null
                : (actor, outcome);
        }

        return null;
    }

    /// <summary>
    /// 读节点状态里的一串文本
    /// </summary>
    /// <param name="state">节点状态</param>
    /// <param name="key">键</param>
    /// <returns>没有这个键时为空</returns>
    private static IReadOnlyList<string> Strings(JsonObject state, string key) => WorkflowValues.ToStringList(state[key]);
}

/// <summary>
/// 可以撤销的那次办理
/// </summary>
/// <param name="Node">节点实例</param>
/// <param name="Outcome">撤掉的那一票的结论</param>
public sealed record WorkflowRevocable(WorkflowNodeInstance Node, string Outcome);
