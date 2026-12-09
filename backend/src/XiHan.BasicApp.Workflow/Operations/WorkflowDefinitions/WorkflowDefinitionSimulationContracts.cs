// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.Framework.Workflow.Abstractions.Simulation;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowDefinitions;

/// <summary>
/// 推演流程定义
/// </summary>
/// <param name="Id">定义 ID（草稿或已发布的都可以）</param>
/// <param name="Variables">起始变量（JSON 对象文本），与发起时一样补缺省值、核对必填</param>
/// <param name="StarterId">发起人（不填即调用方）</param>
/// <param name="Outcomes">假定的审批结论（没给的审批节点按同意）</param>
/// <param name="Document">设计器里还没保存的整份定义（WorkflowJson）；不给即按已保存的推演</param>
public sealed record SimulateWorkflowDefinitionRequest(
    Guid Id,
    [property: StringLength(65536)] string? Variables = null,
    Guid? StarterId = null,
    [property: MaxLength(200)] IReadOnlyList<WorkflowSimulationOutcomeRequest>? Outcomes = null,
    [property: StringLength(WorkflowDefinitionLimits.MaxDocumentLength, MinimumLength = 2)] string? Document = null);

/// <summary>
/// 一个审批节点假定的结论
/// </summary>
/// <param name="NodeId">节点 ID</param>
/// <param name="Outcome">结论（<c>approved</c> / <c>rejected</c> 或节点允许的其他结论）</param>
public sealed record WorkflowSimulationOutcomeRequest(
    [property: Required, StringLength(100, MinimumLength = 1)] string NodeId,
    [property: Required, StringLength(64, MinimumLength = 1)] string Outcome);

/// <summary>
/// 推演结果
/// </summary>
/// <param name="End">怎样结束：走到结束节点、终止、出错、会循环（再次到达走过的节点）或停在汇合处</param>
/// <param name="Outcome">走到的结束节点的结论</param>
/// <param name="StoppedAtNodeId">停下的节点（循环时是再次到达的节点，出错时是出错的节点，停在汇合处时是那个汇合）</param>
/// <param name="StoppedAtNodeName">停下的节点名</param>
/// <param name="Steps">按到达先后经过的节点</param>
public sealed record WorkflowSimulationResponse(
    WorkflowSimulationEnd End,
    string? Outcome,
    string? StoppedAtNodeId,
    string? StoppedAtNodeName,
    IReadOnlyList<WorkflowSimulationStepResponse> Steps);

/// <summary>
/// 推演经过的一个节点
/// </summary>
/// <param name="NodeId">节点 ID</param>
/// <param name="NodeName">节点名</param>
/// <param name="ActivityType">活动类型</param>
/// <param name="Assignees">审批节点解析出的受理人（别的节点为空）</param>
/// <param name="Outcome">走出这个节点的结论（审批节点是假定的或无人时自动处理的结论）</param>
/// <param name="Simulated">是否按规则推演过；HTTP、子流程、等待信号、延时等有外部作用的节点不执行，只按出边走过</param>
/// <param name="FaultMessage">在这一步出的错（找不到受理人、条件算不出、没有可走的出边）</param>
public sealed record WorkflowSimulationStepResponse(
    string NodeId,
    string NodeName,
    string ActivityType,
    IReadOnlyList<WorkflowSimulationAssigneeResponse> Assignees,
    string? Outcome,
    bool Simulated,
    string? FaultMessage);

/// <summary>
/// 推演解析出的一位受理人
/// </summary>
/// <param name="UserId">用户 ID（不是用户的标识为空）</param>
/// <param name="Name">显示名（没有时是原样的标识）</param>
public sealed record WorkflowSimulationAssigneeResponse(Guid? UserId, string Name);
