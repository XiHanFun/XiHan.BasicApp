// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Workflow;

namespace XiHan.BasicApp.Plugins.Operations.PluginApprovals;

/// <summary>
/// <c>plugin-approvals.start</c> 的请求
/// </summary>
/// <param name="BusinessCode">业务码：调用方插件贡献的审批业务</param>
/// <param name="BusinessId">单据 ID</param>
/// <param name="Title">实例标题</param>
/// <param name="StarterId">发起人：提交单据的用户（插件从调用元数据的 <c>xihan.principal</c> 得到）</param>
/// <param name="Variables">流程变量</param>
public sealed record StartPluginApprovalRequest(
    [Required, StringLength(64, MinimumLength = 1)] string BusinessCode,
    [Required, StringLength(128, MinimumLength = 1)] string BusinessId,
    [Required, StringLength(200, MinimumLength = 1)] string Title,
    Guid StarterId,
    JsonObject? Variables = null);

/// <summary>
/// <c>plugin-approvals.start</c> 的应答
/// </summary>
/// <param name="InstanceId">实例 ID</param>
/// <param name="Status">状态</param>
/// <param name="Outcome">发起即走完时的结论</param>
public sealed record StartPluginApprovalResponse(Guid InstanceId, WorkflowBusinessStatus Status, string? Outcome);

/// <summary>
/// <c>plugin-approvals.withdraw</c> 的请求
/// </summary>
/// <param name="BusinessCode">业务码：调用方插件贡献的审批业务</param>
/// <param name="BusinessId">单据 ID</param>
/// <param name="Reason">原因</param>
public sealed record WithdrawPluginApprovalRequest(
    [Required, StringLength(64, MinimumLength = 1)] string BusinessCode,
    [Required, StringLength(128, MinimumLength = 1)] string BusinessId,
    [StringLength(500)] string? Reason = null);

/// <summary>
/// <c>plugin-approvals.withdraw</c> 的应答
/// </summary>
/// <param name="Withdrawn">是否撤回了进行中的实例；没有进行中的为假</param>
public sealed record WithdrawPluginApprovalResponse(bool Withdrawn);
