// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Workflow;

/// <summary>
/// 一张单据的审批走到了结论
/// </summary>
/// <remarks>
/// 主题 <see cref="Topics.WorkflowApprovalCompleted"/>，信封带审批所在的租户（平台一侧不带）。Workflow 收到框架的实例完成事件后转发，只转审批业务的顶层实例；
/// 业务的结论回写已经在实例完成的同一个事务里做过，这是给其余关心结果的一方
/// </remarks>
/// <param name="BusinessCode">业务码</param>
/// <param name="BusinessId">单据 ID</param>
/// <param name="InstanceId">实例 ID</param>
/// <param name="Outcome">结论</param>
/// <param name="StarterId">发起人；没有为空</param>
/// <param name="OccurredAt">转发时间（UTC）</param>
public sealed record ApprovalCompleted(string BusinessCode, string BusinessId, Guid InstanceId, string Outcome, Guid? StarterId, DateTimeOffset OccurredAt);
