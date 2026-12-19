// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.WorkflowInstances;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;

namespace XiHan.BasicApp.Workflow.Queries;

/// <summary>
/// 审批效率统计
/// </summary>
/// <remarks>
/// 实例数按发起时间落在范围里的顶层实例计；办理按审批记录里的办理、退回与转办计，用时从待办到达（任务的创建时间）算到办理，没记到达时间的只计次数不计用时；
/// 在办的流程是此刻的，不看范围。范围至多 <see cref="MaxDays"/> 天、办理记录至多 <see cref="MaxRecords"/> 条，超出即请调用方缩小范围
/// </remarks>
/// <param name="rows">按侧读写</param>
/// <param name="engine">引擎（实例计数）</param>
/// <param name="users">用户目录（审批人的名字）</param>
public sealed class WorkflowStatisticsQueries(SideRows rows, IWorkflowEngine engine, IUserDirectory users)
{
    /// <summary>
    /// 范围的最大天数
    /// </summary>
    public const int MaxDays = 366;

    /// <summary>
    /// 一次统计的办理记录上限
    /// </summary>
    public const int MaxRecords = 100_000;

    /// <summary>
    /// 统计
    /// </summary>
    /// <param name="request">范围</param>
    /// <param name="context">调用上下文</param>
    /// <returns>统计；范围不对 <c>WORKFLOW_VALIDATION_139</c>，记录太多 <c>WORKFLOW_VALIDATION_140</c></returns>
    public async ValueTask<Result<WorkflowStatisticsResponse>> GetAsync(WorkflowStatisticsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 起止要成立，跨度也不能超过上限
        if (request.To <= request.From || request.To - request.From > TimeSpan.FromDays(MaxDays))
        {
            return Error.Validation(WorkflowErrors.StatisticsRangeInvalid, WorkflowMessages.StatisticsRangeInvalid, MessageArguments.Of(("days", MaxDays)));
        }

        var name = string.IsNullOrWhiteSpace(request.DefinitionName) ? null : request.DefinitionName.Trim();
        var definition = name is null ? (WorkflowName?)null : new WorkflowName(name);
        var cancellationToken = context.CancellationToken;

        // 实例数依次是：范围内发起的、其中已完成、进行中、已中止与故障的；
        // 最后一个是此刻还在办的，不看范围
        var started = new WorkflowInstanceQuery { TopLevelOnly = true, DefinitionName = definition, CreatedFrom = request.From, CreatedTo = request.To };
        var counts = new long[6];
        WorkflowInstanceQuery[] queries =
        [
            started,
            started with { Status = WorkflowInstanceStatus.Completed },
            started with { Statuses = [WorkflowInstanceStatus.Running, WorkflowInstanceStatus.Suspended] },
            started with { Statuses = [WorkflowInstanceStatus.Canceled, WorkflowInstanceStatus.Terminated] },
            started with { Status = WorkflowInstanceStatus.Faulted },
            new WorkflowInstanceQuery { TopLevelOnly = true, DefinitionName = definition, Statuses = [WorkflowInstanceStatus.Running, WorkflowInstanceStatus.Suspended] },
        ];
        for (var i = 0; i < queries.Length; i++)
        {
            var counted = await engine.CountInstancesAsync(queries[i], cancellationToken).ConfigureAwait(false);
            if (!counted.TryGetValue(out var count))
            {
                return counted.Error!;
            }

            counts[i] = count;
        }

        var side = WorkflowCaller.Of(context).Side;
        var from = request.From;
        var to = request.To;
        // 只有办理、退回与转办算经手一次，抄送、催办这些不算
        var records = rows.Records<SysWorkflowTaskRecord>(side)
            .Where(r => r.CreatedAt >= from && r.CreatedAt < to)
            .Where(static r => r.Action == WorkflowTaskRecordAction.Completed || r.Action == WorkflowTaskRecordAction.Returned || r.Action == WorkflowTaskRecordAction.Transferred);
        if (name is not null)
        {
            records = records.Where(r => r.DefinitionName == name);
        }

        // 记录要全部取出来汇总，太多就请调用方缩小范围
        if (await records.CountAsync(cancellationToken).ConfigureAwait(false) > MaxRecords)
        {
            return Error.Validation(WorkflowErrors.StatisticsTooMany, WorkflowMessages.StatisticsTooMany, MessageArguments.Of(("max", MaxRecords)));
        }

        var handled = await records
            .Select(static r => new HandledRow { DefinitionName = r.DefinitionName, NodeId = r.NodeId, NodeName = r.NodeName, UserId = r.UserId, Action = r.Action, CreatedAt = r.CreatedAt, ArrivedAt = r.ArrivedAt })
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        // 按节点汇总：平均用时长的在前，算不出用时的排最后
        var nodes = handled
            .GroupBy(static r => (r.DefinitionName, r.NodeId))
            .Select(static g => new WorkflowNodeStatistics(
                g.Key.DefinitionName,
                g.Key.NodeId,
                g.MaxBy(static r => r.CreatedAt)!.NodeName,
                g.Count(),
                g.Count(static r => r.Action == WorkflowTaskRecordAction.Returned),
                g.Count(static r => r.Action == WorkflowTaskRecordAction.Transferred),
                Average(g),
                Seconds(g).Select(static s => (long?)s).Max()))
            .OrderByDescending(static n => n.AverageSeconds ?? -1)
            .ThenByDescending(static n => n.Handled)
            .ThenBy(static n => n.DefinitionName, StringComparer.Ordinal)
            .ThenBy(static n => n.NodeId, StringComparer.Ordinal)
            .ToList();

        // 按审批人汇总：办得多的在前，一样多时用时短的在前
        var byUser = handled.GroupBy(static r => r.UserId).ToList();
        var names = await users.FindInSideAsync(side, byUser.Select(static g => g.Key).ToList(), cancellationToken).ConfigureAwait(false);
        var approvers = byUser
            .Select(g =>
            {
                names.TryGetValue(g.Key, out var user);
                return new WorkflowApproverStatistics(
                    g.Key,
                    user?.UserName,
                    user?.DisplayName,
                    g.Count(),
                    g.Count(static r => r.Action == WorkflowTaskRecordAction.Returned),
                    g.Count(static r => r.Action == WorkflowTaskRecordAction.Transferred),
                    Average(g));
            })
            .OrderByDescending(static a => a.Handled)
            .ThenBy(static a => a.AverageSeconds ?? long.MaxValue)
            .ThenBy(static a => a.UserId)
            .ToList();

        var summary = new WorkflowStatisticsSummary(counts[0], counts[1], counts[2], counts[3], counts[4], handled.Count, Average(handled), counts[5]);
        return new WorkflowStatisticsResponse(summary, nodes, approvers);
    }

    /// <summary>
    /// 能算用时的记录各自的用时（秒）
    /// </summary>
    /// <remarks>
    /// 到达晚于办理的按 0 计
    /// </remarks>
    /// <param name="rows">办理记录</param>
    /// <returns>每条一个数；没记到达时间的不在里面</returns>
    private static IEnumerable<long> Seconds(IEnumerable<HandledRow> rows)
        => rows.Where(static r => r.ArrivedAt is not null).Select(static r => Math.Max(0L, (long)(r.CreatedAt - r.ArrivedAt!.Value).TotalSeconds));

    /// <summary>
    /// 平均用时（秒）
    /// </summary>
    /// <param name="rows">办理记录</param>
    /// <returns>四舍五入到整秒；一条能算用时的都没有时为空</returns>
    private static long? Average(IEnumerable<HandledRow> rows)
    {
        var seconds = Seconds(rows).ToList();
        return seconds.Count == 0 ? null : (long)Math.Round(seconds.Average(), MidpointRounding.AwayFromZero);
    }

    /// <summary>
    /// 统计用到的记录列
    /// </summary>
    private sealed class HandledRow
    {
        /// <summary>
        /// 流程定义名
        /// </summary>
        public string DefinitionName { get; set; } = string.Empty;

        /// <summary>
        /// 节点 ID
        /// </summary>
        public string NodeId { get; set; } = string.Empty;

        /// <summary>
        /// 办理时的节点名
        /// </summary>
        public string NodeName { get; set; } = string.Empty;

        /// <summary>
        /// 办理人
        /// </summary>
        public Guid UserId { get; set; }

        /// <summary>
        /// 动作
        /// </summary>
        public WorkflowTaskRecordAction Action { get; set; }

        /// <summary>
        /// 办理时间
        /// </summary>
        public DateTimeOffset CreatedAt { get; set; }

        /// <summary>
        /// 待办到达的时间，没记过时为空
        /// </summary>
        public DateTimeOffset? ArrivedAt { get; set; }
    }
}
