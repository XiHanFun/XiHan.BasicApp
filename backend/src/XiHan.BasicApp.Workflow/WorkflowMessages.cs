// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Workflow;

/// <summary>
/// 工作流包的消息键与目录
/// </summary>
/// <remarks>
/// 主题避开框架 <c>workflow</c> 目录用过的单数主题（<c>workflow.definition</c>、<c>workflow.instance</c> 等），两个目录不撞键
/// </remarks>
public static class WorkflowMessages
{
    /// <summary>
    /// 目录名
    /// </summary>
    public const string CatalogName = "basicapp.workflow";

    /// <summary>
    /// 定义列表的说明
    /// </summary>
    public const string ListDefinitionsDescription = "workflow_definitions.list.description";

    /// <summary>
    /// 定义详情的说明
    /// </summary>
    public const string GetDefinitionDescription = "workflow_definitions.get.description";

    /// <summary>
    /// 新建定义的说明
    /// </summary>
    public const string CreateDefinitionDescription = "workflow_definitions.create.description";

    /// <summary>
    /// 改草稿的说明
    /// </summary>
    public const string UpdateDefinitionDescription = "workflow_definitions.update.description";

    /// <summary>
    /// 发布定义的说明
    /// </summary>
    public const string PublishDefinitionDescription = "workflow_definitions.publish.description";

    /// <summary>
    /// 新版本的说明
    /// </summary>
    public const string NewDefinitionVersionDescription = "workflow_definitions.new_version.description";

    /// <summary>
    /// 停用定义的说明
    /// </summary>
    public const string DisableDefinitionsDescription = "workflow_definitions.disable.description";

    /// <summary>
    /// 归档定义的说明
    /// </summary>
    public const string ArchiveDefinitionsDescription = "workflow_definitions.archive.description";

    /// <summary>
    /// 删除草稿的说明
    /// </summary>
    public const string DeleteDefinitionsDescription = "workflow_definitions.delete.description";

    /// <summary>
    /// 复制定义的说明
    /// </summary>
    public const string CopyDefinitionDescription = "workflow_definitions.copy.description";

    /// <summary>
    /// 导出定义的说明
    /// </summary>
    public const string ExportDefinitionsDescription = "workflow_definitions.export.description";

    /// <summary>
    /// 推演定义的说明
    /// </summary>
    public const string SimulateDefinitionDescription = "workflow_definitions.simulate.description";

    /// <summary>
    /// 导入定义的说明
    /// </summary>
    public const string ImportDefinitionsDescription = "workflow_definitions.import.description";

    /// <summary>
    /// 审批效率统计的说明
    /// </summary>
    public const string StatisticsDescription = "workflow_instances.statistics.description";

    /// <summary>
    /// 审批业务目录的说明
    /// </summary>
    public const string BusinessTypesDescription = "workflow_definitions.business_types.description";

    /// <summary>
    /// 活动类型目录的说明
    /// </summary>
    public const string ActivityTypesDescription = "workflow_definitions.activity_types.description";

    /// <summary>
    /// 实例列表的说明
    /// </summary>
    public const string ListInstancesDescription = "workflow_instances.list.description";

    /// <summary>
    /// 实例详情的说明
    /// </summary>
    public const string GetInstanceDescription = "workflow_instances.get.description";

    /// <summary>
    /// 发起流程的说明
    /// </summary>
    public const string StartInstanceDescription = "workflow_instances.start.description";

    /// <summary>
    /// 取消实例的说明
    /// </summary>
    public const string CancelInstancesDescription = "workflow_instances.cancel.description";

    /// <summary>
    /// 终止实例的说明
    /// </summary>
    public const string TerminateInstancesDescription = "workflow_instances.terminate.description";

    /// <summary>
    /// 重试实例的说明
    /// </summary>
    public const string RetryInstancesDescription = "workflow_instances.retry.description";

    /// <summary>
    /// 挂起实例的说明
    /// </summary>
    public const string SuspendInstancesDescription = "workflow_instances.suspend.description";

    /// <summary>
    /// 恢复实例的说明
    /// </summary>
    public const string ResumeInstancesDescription = "workflow_instances.resume.description";

    /// <summary>
    /// 发信号的说明
    /// </summary>
    public const string SignalInstancesDescription = "workflow_instances.signal.description";

    /// <summary>
    /// 改派待办的说明
    /// </summary>
    public const string ReassignInstanceTaskDescription = "workflow_instances.reassign.description";

    /// <summary>
    /// 跳转流程实例的说明
    /// </summary>
    public const string JumpInstanceDescription = "workflow_instances.jump.description";

    /// <summary>
    /// 选用户的说明
    /// </summary>
    public const string AssigneeUsersDescription = "workflow_assignees.users.description";

    /// <summary>
    /// 选角色的说明
    /// </summary>
    public const string AssigneeRolesDescription = "workflow_assignees.roles.description";

    /// <summary>
    /// 选岗位的说明
    /// </summary>
    public const string AssigneePositionsDescription = "workflow_assignees.positions.description";

    /// <summary>
    /// 选部门的说明
    /// </summary>
    public const string AssigneeDepartmentsDescription = "workflow_assignees.departments.description";

    /// <summary>
    /// 流程定义不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string DefinitionNotFound = "workflow.definitions.not_found";

    /// <summary>
    /// 复制的目标名字已有流程定义
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string DefinitionNameTaken = "workflow.definitions.name_taken";

    /// <summary>
    /// 导入的内容不是流程定义导出文件
    /// </summary>
    public const string DefinitionImportInvalid = "workflow.definitions.import_invalid";

    /// <summary>
    /// 导入文件里的定义个数不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string DefinitionImportCount = "workflow.definitions.import_count";

    /// <summary>
    /// 统计的范围不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>days</c>
    /// </remarks>
    public const string StatisticsRangeInvalid = "workflow.statistics.range_invalid";

    /// <summary>
    /// 统计范围里的办理记录太多
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string StatisticsTooMany = "workflow.statistics.too_many";

    /// <summary>
    /// 流程实例不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string InstanceNotFound = "workflow.instances.not_found";

    /// <summary>
    /// 结束节点的结论不合法
    /// </summary>
    /// <remarks>
    /// 参数 <c>node</c>、<c>outcome</c>、<c>allowed</c>
    /// </remarks>
    public const string BusinessOutcomeInvalid = "workflow.business.outcome_invalid";

    /// <summary>
    /// 审批业务的定义里不许有终止节点
    /// </summary>
    /// <remarks>
    /// 参数 <c>node</c>
    /// </remarks>
    public const string BusinessTerminateForbidden = "workflow.business.terminate_forbidden";

    /// <summary>
    /// 变量或载荷要是 JSON 对象
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string JsonObjectRequired = "workflow.variables.object_required";

    /// <summary>
    /// 不支持的筛选字段
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string FilterUnsupported = "workflow.query.filter_unsupported";

    /// <summary>
    /// 不支持的排序字段
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string SortUnsupported = "workflow.query.sort_unsupported";

    /// <summary>
    /// 编码类受理人规则没给编码
    /// </summary>
    /// <remarks>
    /// 参数 <c>type</c>
    /// </remarks>
    public const string AssigneeCodesRequired = "workflow.assignees.codes_required";

    /// <summary>
    /// 主管类受理人规则的层级不合法
    /// </summary>
    /// <remarks>
    /// 参数 <c>type</c>、<c>value</c>、<c>max</c>
    /// </remarks>
    public const string AssigneeLevelInvalid = "workflow.assignees.level_invalid";

    /// <summary>
    /// 待办列表的说明
    /// </summary>
    public const string ListTasksDescription = "tasks.list.description";

    /// <summary>
    /// 办理待办的说明
    /// </summary>
    public const string CompleteTaskDescription = "tasks.complete.description";

    /// <summary>
    /// 转办的说明
    /// </summary>
    public const string TransferTaskDescription = "tasks.transfer.description";

    /// <summary>
    /// 加签的说明
    /// </summary>
    public const string AddTaskAssigneesDescription = "tasks.add_assignees.description";

    /// <summary>
    /// 退回的说明
    /// </summary>
    public const string ReturnTaskDescription = "tasks.return.description";

    /// <summary>
    /// 减签的说明
    /// </summary>
    public const string RemoveTaskAssigneesDescription = "tasks.remove_assignees.description";

    /// <summary>
    /// 重新提交的说明
    /// </summary>
    public const string ResubmitTaskDescription = "tasks.resubmit.description";

    /// <summary>
    /// 批量同意的说明
    /// </summary>
    public const string ApproveTasksDescription = "tasks.approve.description";

    /// <summary>
    /// 我已审批的说明
    /// </summary>
    public const string ListDoneApprovalsDescription = "approvals.list_done.description";

    /// <summary>
    /// 抄送我的说明
    /// </summary>
    public const string ListCcApprovalsDescription = "approvals.list_cc.description";

    /// <summary>
    /// 我发起的说明
    /// </summary>
    public const string ListStartedApprovalsDescription = "approvals.list_started.description";

    /// <summary>
    /// 审批详情的说明
    /// </summary>
    public const string GetApprovalDescription = "approvals.get.description";

    /// <summary>
    /// 撤回的说明
    /// </summary>
    public const string WithdrawApprovalDescription = "approvals.withdraw.description";

    /// <summary>
    /// 催办的说明
    /// </summary>
    public const string UrgeApprovalDescription = "approvals.urge.description";

    /// <summary>
    /// 撤销审批意见的说明
    /// </summary>
    public const string RevokeApprovalDescription = "approvals.revoke.description";

    /// <summary>
    /// 列出本人审批代理的说明
    /// </summary>
    public const string ListMyDelegationsDescription = "my_workflow_delegations.list.description";

    /// <summary>
    /// 新建审批代理的说明
    /// </summary>
    public const string CreateMyDelegationDescription = "my_workflow_delegations.create.description";

    /// <summary>
    /// 修改审批代理的说明
    /// </summary>
    public const string UpdateMyDelegationDescription = "my_workflow_delegations.update.description";

    /// <summary>
    /// 删除审批代理的说明
    /// </summary>
    public const string DeleteMyDelegationsDescription = "my_workflow_delegations.delete.description";

    /// <summary>
    /// 列出本人常用意见的说明
    /// </summary>
    public const string ListMyOpinionsDescription = "my_workflow_opinions.list.description";

    /// <summary>
    /// 新建常用意见的说明
    /// </summary>
    public const string CreateMyOpinionDescription = "my_workflow_opinions.create.description";

    /// <summary>
    /// 修改常用意见的说明
    /// </summary>
    public const string UpdateMyOpinionDescription = "my_workflow_opinions.update.description";

    /// <summary>
    /// 删除常用意见的说明
    /// </summary>
    public const string DeleteMyOpinionsDescription = "my_workflow_opinions.delete.description";

    /// <summary>
    /// 待办不存在、已办理或不归调用方
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string TaskNotFound = "workflow.tasks.not_found";

    /// <summary>
    /// 目标不能作为受理人
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>（只随 details 返回，文案不显示）
    /// </remarks>
    public const string AssigneeUnavailable = "workflow.assignees.unavailable";

    /// <summary>
    /// 这条待办前面没有可以退回到的节点
    /// </summary>
    public const string ReturnTargetMissing = "workflow.tasks.return_none";

    /// <summary>
    /// 不能退回到所选的节点
    /// </summary>
    /// <remarks>
    /// 参数 <c>node</c>（只随 details 返回，文案不显示）
    /// </remarks>
    public const string ReturnTargetInvalid = "workflow.tasks.return_invalid";

    /// <summary>
    /// 审批业务没有登记
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string BusinessNotRegistered = "workflow.business.not_registered";

    /// <summary>
    /// 审批业务的实例缺少单据 ID
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>
    /// </remarks>
    public const string BusinessIdMissing = "workflow.business.id_missing";

    /// <summary>
    /// 一次查询的单据太多
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string ProgressTooMany = "workflow.business.progress_too_many";

    /// <summary>
    /// 审批发起即故障
    /// </summary>
    /// <remarks>
    /// 参数 <c>reason</c>
    /// </remarks>
    public const string StartFaulted = "workflow.business.start_faulted";

    /// <summary>
    /// 子流程不能单独撤回
    /// </summary>
    public const string WithdrawSubWorkflow = "workflow.approvals.withdraw_sub_workflow";

    /// <summary>
    /// 流程已结束，不能撤回
    /// </summary>
    public const string WithdrawFinished = "workflow.approvals.withdraw_finished";

    /// <summary>
    /// 只能撤回自己发起的流程
    /// </summary>
    public const string WithdrawNotStarter = "workflow.approvals.withdraw_not_starter";

    /// <summary>
    /// 撤回没写原因时的原因
    /// </summary>
    public const string WithdrawReason = "workflow.approvals.withdraw_reason";

    /// <summary>
    /// 没有查看这条审批的权限
    /// </summary>
    public const string ApprovalHidden = "workflow.approvals.hidden";

    /// <summary>
    /// 只能催办自己发起的流程
    /// </summary>
    public const string UrgeNotStarter = "workflow.approvals.urge_not_starter";

    /// <summary>
    /// 流程没有在等人办理，没有可催办的待办
    /// </summary>
    public const string UrgeNotWaiting = "workflow.approvals.urge_not_waiting";

    /// <summary>
    /// 没有可以撤销的审批意见
    /// </summary>
    public const string RevokeNothing = "workflow.approvals.revoke_nothing";

    /// <summary>
    /// 退回给发起人时开始节点在轨迹与待办里的名字
    /// </summary>
    public const string ReturnStarterTarget = "workflow.approvals.starter_target";

    /// <summary>
    /// 刚催办过，冷却中
    /// </summary>
    /// <remarks>
    /// 参数 <c>minutes</c>（还要等多少分钟）
    /// </remarks>
    public const string UrgeCoolingDown = "workflow.approvals.urge_cooling_down";

    /// <summary>
    /// 审批代理不存在或不是本人的
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string DelegationNotFound = "workflow.delegations.not_found";

    /// <summary>
    /// 代理的结束时间要晚于开始时间
    /// </summary>
    public const string DelegationPeriodInvalid = "workflow.delegations.period_invalid";

    /// <summary>
    /// 代理的结束时间已过
    /// </summary>
    public const string DelegationEnded = "workflow.delegations.ended";

    /// <summary>
    /// 不能代理给自己
    /// </summary>
    public const string DelegationToSelf = "workflow.delegations.to_self";

    /// <summary>
    /// 与本人别的代理时间重叠
    /// </summary>
    public const string DelegationOverlaps = "workflow.delegations.overlaps";

    /// <summary>
    /// 调用方不是用户，不能设置审批代理
    /// </summary>
    public const string DelegationNoUser = "workflow.delegations.no_user";

    /// <summary>
    /// 常用意见不存在或不是本人的
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string OpinionNotFound = "workflow.opinions.not_found";

    /// <summary>
    /// 常用意见已到上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string OpinionLimitReached = "workflow.opinions.limit_reached";

    /// <summary>
    /// 本人已有内容相同的常用意见
    /// </summary>
    public const string OpinionDuplicate = "workflow.opinions.duplicate";

    /// <summary>
    /// 调用方不是用户，不能设置常用意见
    /// </summary>
    public const string OpinionNoUser = "workflow.opinions.no_user";

    /// <summary>
    /// 跳转的目标不是这个定义里的审批节点或并行网关
    /// </summary>
    /// <remarks>
    /// 参数 <c>node</c>
    /// </remarks>
    public const string JumpTargetInvalid = "workflow.instances.jump_target_invalid";

    /// <summary>
    /// 待办通知的标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>title</c>（任务标题）
    /// </remarks>
    public const string NotifyTodoTitle = "workflow.notify.todo_title";

    /// <summary>
    /// 待办通知的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>（实例标题）
    /// </remarks>
    public const string NotifyTodoContent = "workflow.notify.todo_content";

    /// <summary>
    /// 退回给发起人、等重新提交的通知标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>title</c>（待办标题）
    /// </remarks>
    public const string NotifyResubmitTitle = "workflow.notify.resubmit_title";

    /// <summary>
    /// 退回给发起人、等重新提交的通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>（实例标题）
    /// </remarks>
    public const string NotifyResubmitContent = "workflow.notify.resubmit_content";

    /// <summary>
    /// 抄送通知的标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>title</c>（任务标题）
    /// </remarks>
    public const string NotifyCcTitle = "workflow.notify.cc_title";

    /// <summary>
    /// 抄送通知的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>（实例标题）
    /// </remarks>
    public const string NotifyCcContent = "workflow.notify.cc_content";

    /// <summary>
    /// 转办通知的标题
    /// </summary>
    public const string NotifyTransferTitle = "workflow.notify.transfer_title";

    /// <summary>
    /// 转办通知的正文
    /// </summary>
    public const string NotifyTransferContent = "workflow.notify.transfer_content";

    /// <summary>
    /// 转办通知带意见的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>comment</c>
    /// </remarks>
    public const string NotifyTransferContentWithComment = "workflow.notify.transfer_content_comment";

    /// <summary>
    /// 催办通知的标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>title</c>（任务标题）
    /// </remarks>
    public const string NotifyUrgeTitle = "workflow.notify.urge_title";

    /// <summary>
    /// 催办通知的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>（实例标题）
    /// </remarks>
    public const string NotifyUrgeContent = "workflow.notify.urge_content";

    /// <summary>
    /// 催办通知带催办的话的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>（实例标题）、<c>comment</c>
    /// </remarks>
    public const string NotifyUrgeContentWithComment = "workflow.notify.urge_content_comment";

    /// <summary>
    /// 代理待办通知的标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>title</c>（任务标题）
    /// </remarks>
    public const string NotifyDelegateTitle = "workflow.notify.delegate_title";

    /// <summary>
    /// 代理待办通知的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>user</c>（委托人）、<c>instance</c>（实例标题）
    /// </remarks>
    public const string NotifyDelegateContent = "workflow.notify.delegate_content";

    /// <summary>
    /// 故障通知的标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>（实例标题）
    /// </remarks>
    public const string NotifyFaultTitle = "workflow.notify.fault_title";

    /// <summary>
    /// 故障通知的正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>instance</c>（实例标题）、<c>reason</c>（故障原因）
    /// </remarks>
    public const string NotifyFaultContent = "workflow.notify.fault_content";

    /// <summary>
    /// 作业 <c>workflow.receipts.cleanup</c> 的显示名
    /// </summary>
    public const string ReceiptCleanupJobTitle = "jobs.workflow.receipts.cleanup.title";

    /// <summary>
    /// 作业 <c>workflow.receipts.cleanup</c> 的说明
    /// </summary>
    public const string ReceiptCleanupJobDescription = "jobs.workflow.receipts.cleanup.description";

    /// <summary>
    /// 公开事件「审批已结束」的显示名
    /// </summary>
    /// <remarks>
    /// Contracts 的 <c>PublicEvents</c> 里这个事件的 <c>NameKey</c>；Webhook 订阅选事件时按调用方区域显示
    /// </remarks>
    public const string PublicEventApprovalCompleted = "workflow.public_events.approval_completed";

    /// <summary>
    /// 表单绑定的写法不对
    /// </summary>
    public const string FormBindingInvalid = "workflow.form.binding_invalid";

    /// <summary>
    /// 节点字段权限的写法不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>node</c>
    /// </remarks>
    public const string FormFieldsInvalid = "workflow.form.fields_invalid";

    /// <summary>
    /// 没绑定表单的节点写了字段权限
    /// </summary>
    /// <remarks>
    /// 参数 <c>node</c>
    /// </remarks>
    public const string FormFieldsUnbound = "workflow.form.fields_unbound";

    /// <summary>
    /// 字段不在绑定的模板里
    /// </summary>
    /// <remarks>
    /// 参数 <c>node</c>、<c>field</c>、<c>template</c>、<c>version</c>
    /// </remarks>
    public const string FormFieldUnknown = "workflow.form.field_unknown";

    /// <summary>
    /// 表单模块没开时不能绑定
    /// </summary>
    public const string FormsDisabled = "workflow.form.forms_disabled";

    /// <summary>
    /// 审批业务的定义不能绑定表单
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>（定义名）
    /// </remarks>
    public const string FormBusinessForbidden = "workflow.form.business_forbidden";

    /// <summary>
    /// 模板没有可用的已发布版本
    /// </summary>
    /// <remarks>
    /// 参数 <c>template</c>
    /// </remarks>
    public const string FormTemplateUnavailable = "workflow.form.template_unavailable";

    /// <summary>
    /// 模板的这个版本不可用
    /// </summary>
    /// <remarks>
    /// 参数 <c>template</c>、<c>version</c>
    /// </remarks>
    public const string FormVersionUnavailable = "workflow.form.version_unavailable";

    /// <summary>
    /// 表单模块没开时不能发起或提交
    /// </summary>
    public const string FormsUnavailable = "workflow.form.unavailable";

    /// <summary>
    /// 可发起范围的写法不对
    /// </summary>
    public const string StartersInvalid = "workflow.launch.starters_invalid";

    /// <summary>
    /// 绑定了表单的流程要从发起中心发起
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string LaunchRequired = "workflow.launch.required";

    /// <summary>
    /// 发起中心没有这个流程
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string LaunchNotFound = "workflow.launch.not_found";

    /// <summary>
    /// 流程实例没有表单单据
    /// </summary>
    public const string FormRecordMissing = "workflow.form.record_missing";

    /// <summary>
    /// 调用方不在可发起范围里
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string LaunchDenied = "workflow.launch.denied";

    /// <summary>
    /// 设计器可选表单模板的说明
    /// </summary>
    public const string ListFormTemplatesDescription = "workflow_definitions.list_form_templates.description";

    /// <summary>
    /// 发起中心列表的说明
    /// </summary>
    public const string ListLaunchesDescription = "workflow_launches.list.description";

    /// <summary>
    /// 发起表单的说明
    /// </summary>
    public const string GetLaunchDescription = "workflow_launches.get_form.description";

    /// <summary>
    /// 从发起中心发起的说明
    /// </summary>
    public const string StartLaunchDescription = "workflow_launches.start.description";

    /// <summary>
    /// 办理页表单的说明
    /// </summary>
    public const string GetApprovalFormDescription = "approvals.get_form.description";

    /// <summary>
    /// 取审批表单附件地址的说明
    /// </summary>
    public const string PresignApprovalAttachmentDescription = "approvals.presign_attachment.description";

    /// <summary>
    /// 公开事件「待办到达」的显示名
    /// </summary>
    public const string PublicEventTaskCreated = "workflow.public_events.task_created";

    /// <summary>
    /// 公开事件「待办已办理」的显示名
    /// </summary>
    public const string PublicEventTaskCompleted = "workflow.public_events.task_completed";

    /// <summary>
    /// 公开事件「待办已退回」的显示名
    /// </summary>
    public const string PublicEventTaskReturned = "workflow.public_events.task_returned";

    /// <summary>
    /// 公开事件「待办已转办」的显示名
    /// </summary>
    public const string PublicEventTaskTransferred = "workflow.public_events.task_transferred";

    /// <summary>
    /// 公开事件「待办被催办」的显示名
    /// </summary>
    public const string PublicEventTaskUrged = "workflow.public_events.task_urged";

    /// <summary>
    /// 公开事件「待办已撤下」的显示名
    /// </summary>
    public const string PublicEventTaskRemoved = "workflow.public_events.task_removed";

    /// <summary>
    /// 公开事件「审批意见已撤销」的显示名
    /// </summary>
    public const string PublicEventTaskRevoked = "workflow.public_events.task_revoked";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(WorkflowMessages)));

    /// <summary>
    /// 本包的消息目录
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
