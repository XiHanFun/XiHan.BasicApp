// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts;

/// <summary>
/// 跨包的消息主题
/// </summary>
/// <remarks>
/// 格式 <c>basicapp.&lt;包&gt;.&lt;事件&gt;</c>（方案 D7）。领域事件由发出的包经 <c>AddDomainEvent</c> 登记、随业务写入进发件箱，
/// 订阅的包以 <c>AddMessageHandler</c> 订阅（竞争消费，按消息 ID 幂等）；载荷是 Contracts 里的记录。给插件的公开事件另在 <see cref="Events.PublicEvents"/> 列出，包内自用的主题（如 Realtime 的断开连接广播）不在这里
/// </remarks>
public static class Topics
{
    /// <summary>
    /// 用户的部门归属变了（加入或移出部门）
    /// </summary>
    /// <remarks>
    /// Organization 发出，载荷 <see cref="Organization.MembershipChanged"/>；Chat 据此同步部门群成员
    /// </remarks>
    public const string OrganizationMembershipChanged = "basicapp.organization.membership-changed";

    /// <summary>
    /// 部门的名称或负责人变了
    /// </summary>
    /// <remarks>
    /// Organization 发出，载荷 <see cref="Organization.DepartmentChanged"/>；Chat 据此对齐部门群的名称与群主。包间自用，不是公开事件
    /// </remarks>
    public const string OrganizationDepartmentChanged = "basicapp.organization.department-changed";

    /// <summary>
    /// 建了一个用户
    /// </summary>
    /// <remarks>
    /// Identity 发出，载荷 <see cref="Users.UserCreated"/>
    /// </remarks>
    public const string IdentityUserCreated = "basicapp.identity.user-created";

    /// <summary>
    /// 用户的账号状态变了（停用、启用、锁定、解锁、注销）
    /// </summary>
    /// <remarks>
    /// Identity 发出，载荷 <see cref="Users.UserStatusChanged"/>
    /// </remarks>
    public const string IdentityUserStatusChanged = "basicapp.identity.user-status-changed";

    /// <summary>
    /// 开通了一个租户
    /// </summary>
    /// <remarks>
    /// Tenancy 发出，载荷 <see cref="MultiTenancy.TenantCreated"/>
    /// </remarks>
    public const string TenancyTenantCreated = "basicapp.tenancy.tenant-created";

    /// <summary>
    /// 一张单据的审批走到了结论
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的实例完成事件后转发（不经发件箱），载荷 <see cref="Workflow.ApprovalCompleted"/>
    /// </remarks>
    public const string WorkflowApprovalCompleted = "basicapp.workflow.approval-completed";

    /// <summary>
    /// 一条待办到了受理人手里
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的任务到达事件（含加签、按代理转交前的那一条）后转发（不经发件箱），载荷 <see cref="Workflow.WorkflowTaskChanged"/>
    /// </remarks>
    public const string WorkflowTaskCreated = "basicapp.workflow.task-created";

    /// <summary>
    /// 一条待办办理了
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的任务办理事件，带结论与意见后转发（不经发件箱），载荷 <see cref="Workflow.WorkflowTaskChanged"/>
    /// </remarks>
    public const string WorkflowTaskCompleted = "basicapp.workflow.task-completed";

    /// <summary>
    /// 一条待办退回了
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的任务退回事件，节点是退回到的那个后转发（不经发件箱），载荷 <see cref="Workflow.WorkflowTaskChanged"/>
    /// </remarks>
    public const string WorkflowTaskReturned = "basicapp.workflow.task-returned";

    /// <summary>
    /// 一条待办转办了
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的任务转办事件（含按审批代理转交与管理员改派）后转发（不经发件箱），载荷 <see cref="Workflow.WorkflowTaskChanged"/>
    /// </remarks>
    public const string WorkflowTaskTransferred = "basicapp.workflow.task-transferred";

    /// <summary>
    /// 一条待办被催办了
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的任务催办事件，带催办的话后转发（不经发件箱），载荷 <see cref="Workflow.WorkflowTaskChanged"/>
    /// </remarks>
    public const string WorkflowTaskUrged = "basicapp.workflow.task-urged";

    /// <summary>
    /// 一条待办撤下了
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的任务撤下事件（减签减掉的人，撤销让下一步重新等待时作废的待办）后转发（不经发件箱），载荷 <see cref="Workflow.WorkflowTaskChanged"/>
    /// </remarks>
    public const string WorkflowTaskRemoved = "basicapp.workflow.task-removed";

    /// <summary>
    /// 审批人撤销了自己的审批意见
    /// </summary>
    /// <remarks>
    /// Workflow 收到框架的撤销事件后转发（不经发件箱），载荷 <see cref="Workflow.WorkflowTaskChanged"/>；节点重新等待办理，待办是撤销的人重新拿到的那条
    /// </remarks>
    public const string WorkflowTaskRevoked = "basicapp.workflow.task-revoked";

    /// <summary>
    /// 用户的在线状态变了（在某一侧上线或离线）
    /// </summary>
    /// <remarks>
    /// Realtime 在连接登记变化时直接发布（没有业务写入，不经发件箱），载荷 <see cref="Realtime.PresenceChanged"/>；Chat 据此把在线状态推给相关的人
    /// </remarks>
    public const string RealtimePresenceChanged = "basicapp.realtime.presence-changed";
}
