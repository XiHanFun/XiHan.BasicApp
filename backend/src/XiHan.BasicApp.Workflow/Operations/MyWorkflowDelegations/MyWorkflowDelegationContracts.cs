// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;

namespace XiHan.BasicApp.Workflow.Operations.MyWorkflowDelegations;

/// <summary>
/// <c>my-workflow-delegations.list</c> 的请求
/// </summary>
public sealed record MyWorkflowDelegationsRequest;

/// <summary>
/// 本人的一条审批代理
/// </summary>
/// <param name="Id">代理设置</param>
/// <param name="DelegateUserId">代理人</param>
/// <param name="DelegateUserName">代理人的显示名（注册在别处、又不再是本侧成员的为空）</param>
/// <param name="StartsAt">开始时间</param>
/// <param name="EndsAt">结束时间（不含）</param>
/// <param name="Remark">备注</param>
/// <param name="Status">现在的状态</param>
/// <param name="CreatedAt">创建时间</param>
public sealed record MyWorkflowDelegationResponse(Guid Id, Guid DelegateUserId, string? DelegateUserName, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Remark, WorkflowDelegationStatus Status, DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 从实体转
    /// </summary>
    /// <param name="delegation">代理设置</param>
    /// <param name="delegateName">代理人的显示名</param>
    /// <param name="now">现在</param>
    public static MyWorkflowDelegationResponse From(SysWorkflowDelegation delegation, string? delegateName, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(delegation);
        // 状态不存库，按现在落在时段的哪一边算出来；结束时刻不含
        var status = delegation.EndsAt <= now ? WorkflowDelegationStatus.Ended
            : delegation.StartsAt > now ? WorkflowDelegationStatus.Pending
            : WorkflowDelegationStatus.Active;
        return new(delegation.Id, delegation.DelegateUserId, delegateName, delegation.StartsAt, delegation.EndsAt, delegation.Remark, status, delegation.CreatedAt);
    }
}

/// <summary>
/// 本人的全部审批代理（开始时间倒序）
/// </summary>
/// <param name="Items">代理设置</param>
public sealed record MyWorkflowDelegationsResponse(IReadOnlyList<MyWorkflowDelegationResponse> Items);

/// <summary>
/// 新建审批代理
/// </summary>
/// <param name="DelegateUserId">代理人（这一侧的在用账号，不能是本人）</param>
/// <param name="StartsAt">开始时间（可以是过去，即刻生效）</param>
/// <param name="EndsAt">结束时间（不含，要晚于开始时间与现在）</param>
/// <param name="Remark">备注（随代理记录进审批轨迹）</param>
public sealed record CreateMyWorkflowDelegationRequest(Guid DelegateUserId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, [property: StringLength(500)] string? Remark = null)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    public WorkflowDelegationDraft ToDraft() => new(DelegateUserId, StartsAt, EndsAt, Remark);
}

/// <summary>
/// 修改审批代理
/// </summary>
/// <param name="Id">代理设置</param>
/// <param name="DelegateUserId">代理人（这一侧的在用账号，不能是本人）</param>
/// <param name="StartsAt">开始时间</param>
/// <param name="EndsAt">结束时间（不含，要晚于开始时间与现在）</param>
/// <param name="Remark">备注</param>
public sealed record UpdateMyWorkflowDelegationRequest(Guid Id, Guid DelegateUserId, DateTimeOffset StartsAt, DateTimeOffset EndsAt, [property: StringLength(500)] string? Remark = null)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    public WorkflowDelegationDraft ToDraft() => new(DelegateUserId, StartsAt, EndsAt, Remark);
}

/// <summary>
/// 删除审批代理
/// </summary>
/// <param name="Ids">代理设置</param>
public sealed record MyWorkflowDelegationIdsRequest([property: Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);

/// <summary>
/// 审批代理的状态
/// </summary>
public enum WorkflowDelegationStatus
{
    /// <summary>
    /// 还没开始
    /// </summary>
    Pending = 1,

    /// <summary>
    /// 生效中
    /// </summary>
    Active = 2,

    /// <summary>
    /// 已结束
    /// </summary>
    Ended = 3,
}
