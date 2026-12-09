// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Contracts.Events;

/// <summary>
/// 插件可以订阅的公开事件
/// </summary>
/// <remarks>
/// 方案 D7 的首批领域事件与审批结束：插件在旁挂清单的 <c>events</c> 里申请，平台批准之后才收得到；<c>contracts export</c> 把它们导出成 <c>events.json</c>
/// 包关掉时它的事件不会发生，申请照样有效。包内自用的主题（如在线状态）不在这里
/// 显示名的键在发出它的包的消息目录里（<c>&lt;包&gt;Messages</c> 的常量，10 种区域都有），架构测试核对；发出它的包还要用 <c>AddPublicEvent</c> 登记，Webhook 订阅才列出它
/// </remarks>
public static class PublicEvents
{
    /// <summary>
    /// 全部公开事件，按主题
    /// </summary>
    public static IReadOnlyList<PublicEvent> All { get; } =
    [
        new(Topics.IdentityUserCreated, "identity", "identity.public_events.user_created", PublicEventsJsonContext.Default.UserCreated, "A user was created by an administrator, an import, self-registration or the initialization of a tenant; users created by seeding are not included."),
        new(Topics.IdentityUserStatusChanged, "identity", "identity.public_events.user_status_changed", PublicEventsJsonContext.Default.UserStatusChanged, "The account status of a user changed: disabled, enabled, locked, unlocked or closed by the user."),
        new(Topics.OrganizationMembershipChanged, "organization", "organization.public_events.membership_changed", PublicEventsJsonContext.Default.MembershipChanged, "A user joined or left a department."),
        new(Topics.TenancyTenantCreated, "tenancy", "tenancy.public_events.tenant_created", PublicEventsJsonContext.Default.TenantCreated, "A tenant was created on the platform side; the envelope carries no tenant."),
        new(Topics.WorkflowApprovalCompleted, "workflow", "workflow.public_events.approval_completed", PublicEventsJsonContext.Default.ApprovalCompleted, "The approval of a business document reached an outcome; only top-level instances of approval businesses."),
        new(Topics.WorkflowTaskCreated, "workflow", "workflow.public_events.task_created", PublicEventsJsonContext.Default.WorkflowTaskChanged, "A task reached its assignee, including tasks added by add-sign; a task forwarded by a delegation shows up again as transferred."),
        new(Topics.WorkflowTaskCompleted, "workflow", "workflow.public_events.task_completed", PublicEventsJsonContext.Default.WorkflowTaskChanged, "An assignee handled a task, with the outcome and comment."),
        new(Topics.WorkflowTaskReturned, "workflow", "workflow.public_events.task_returned", PublicEventsJsonContext.Default.WorkflowTaskChanged, "An assignee returned a task to an earlier node; the node is the one it went back to."),
        new(Topics.WorkflowTaskTransferred, "workflow", "workflow.public_events.task_transferred", PublicEventsJsonContext.Default.WorkflowTaskChanged, "A task moved to another assignee: transferred by its assignee, forwarded by a delegation or reassigned by an administrator."),
        new(Topics.WorkflowTaskUrged, "workflow", "workflow.public_events.task_urged", PublicEventsJsonContext.Default.WorkflowTaskChanged, "The starter urged the assignee of a task, with the message."),
        new(Topics.WorkflowTaskRemoved, "workflow", "workflow.public_events.task_removed", PublicEventsJsonContext.Default.WorkflowTaskChanged, "A task was withdrawn before it was handled: its assignee was removed from the node, or a revoked approval sent the flow back to the node before it."),
        new(Topics.WorkflowTaskRevoked, "workflow", "workflow.public_events.task_revoked", PublicEventsJsonContext.Default.WorkflowTaskChanged, "An assignee revoked their own approval; the node waits again and the task is the one handed back to them."),
    ];

    /// <summary>
    /// 按主题找公开事件
    /// </summary>
    /// <param name="topic">主题</param>
    /// <returns>不是公开事件为空</returns>
    public static PublicEvent? Find(string topic) => All.FirstOrDefault(e => string.Equals(e.Topic, topic, StringComparison.Ordinal));
}
