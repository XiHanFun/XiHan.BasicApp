// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Simulation;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowDefinitions;

/// <summary>
/// 推演流程定义
/// </summary>
/// <remarks>
/// <c>POST /api/workflow-definitions/{id}:simulate</c>。按起始变量与假定的审批结论（没给的按同意）把定义走一遍，列出经过的节点、每个审批节点解析出的受理人与结论，
/// 不发起流程、不写任何数据。给了 <c>document</c> 时推演设计器里还没保存的内容。受理人在调用方这一侧解析，发起人不填即调用方
/// 定义不合法 <c>WORKFLOW_VALIDATION_001</c>；缺必填变量、假定的结论不在节点允许的范围 <c>WORKFLOW_VALIDATION_002</c>；推演中途的问题（找不到受理人、条件算不出）记在那一步上
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="simulator">推演</param>
/// <param name="lookup">人名</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Permission = WorkflowPermissions.DefinitionsRead)]
public sealed class SimulateWorkflowDefinition(IWorkflowDefinitionCatalog catalog, IWorkflowSimulator simulator, WorkflowLookup lookup) : IOperation<SimulateWorkflowDefinitionRequest, WorkflowSimulationResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-definitions.simulate";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowSimulationResponse>> HandleAsync(SimulateWorkflowDefinitionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var variables = WorkflowJsonText.ReadObject(request.Variables, "variables");
        if (!variables.TryGetValue(out var values))
        {
            return variables.Error!;
        }

        var found = await WorkflowDefinitions.FindAsync(catalog, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var stored))
        {
            return found.Error!;
        }

        var definition = stored;
        if (request.Document is { } document)
        {
            var parsed = WorkflowDefinitions.Parse(document, stored.Id);
            if (!parsed.TryGetValue(out var edited))
            {
                return parsed.Error!;
            }

            // 名字、版本与分区沿用已存的，与保存草稿同一口径
            definition = edited with { Name = stored.Name, Version = stored.Version, TenantId = stored.TenantId };
        }

        var outcomes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var assumed in request.Outcomes ?? [])
        {
            outcomes[assumed.NodeId.Trim()] = assumed.Outcome.Trim();
        }

        var starter = request.StarterId ?? WorkflowCaller.Of(context).UserId;
        var simulated = await simulator.SimulateAsync(new WorkflowSimulationRequest(definition)
        {
            Variables = values.TryGetValue(out var given) ? given : null,
            StarterId = starter is { } id ? WorkflowIds.ToEngineUser(id) : null,
            Outcomes = outcomes,
        }, context.CancellationToken).ConfigureAwait(false);
        if (!simulated.TryGetValue(out var result))
        {
            return simulated.Error!;
        }

        var names = await lookup.NamesAsync(result.Steps.SelectMany(static s => s.Assignees), context).ConfigureAwait(false);
        // 节点的显示名，定义里找不到的给节点 ID
        string NodeName(string nodeId) => definition.FindNode(nodeId).TryGetValue(out var node) ? node.Title : nodeId;
        var steps = result.Steps.Select(step => new WorkflowSimulationStepResponse(
            step.NodeId,
            NodeName(step.NodeId),
            step.ActivityType.Value,
            [.. step.Assignees.Select(a => new WorkflowSimulationAssigneeResponse(WorkflowIds.UserOf(a), names.GetValueOrDefault(a) ?? a))],
            step.Outcome,
            step.Simulated,
            step.Fault?.Localize())).ToList();
        return new WorkflowSimulationResponse(result.End, result.Outcome, result.StoppedAtNodeId, result.StoppedAtNodeId is { } stopped ? NodeName(stopped) : null, steps);
    }
}
