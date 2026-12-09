// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Workflow;

/// <summary>
/// 工作流包的错误码
/// </summary>
/// <remarks>
/// 与框架工作流的错误码同一个前缀 <c>WORKFLOW_</c>：框架占 001 段，BasicApp 自己的各类从 101 起编（设计稿 D5），前端按码就分得清是谁报的
/// 引擎、定义目录与任务服务的失败（<c>WORKFLOW_VALIDATION_001</c> 定义不合法等）原样返回，不另起码
/// </remarks>
public static class WorkflowErrors
{
    /// <summary>
    /// 流程定义不存在或在别的分区
    /// </summary>
    public const string DefinitionNotFound = "WORKFLOW_NOTFOUND_101";

    /// <summary>
    /// 流程实例不存在或在别的分区
    /// </summary>
    public const string InstanceNotFound = "WORKFLOW_NOTFOUND_102";

    /// <summary>
    /// 审批业务的结束节点结论不合法
    /// </summary>
    /// <remarks>
    /// 关联了审批业务的定义有带结论的结束节点，结论不在业务允许的范围里，或一个带结论的结束节点都没有
    /// </remarks>
    public const string BusinessOutcomeInvalid = "WORKFLOW_VALIDATION_101";

    /// <summary>
    /// 审批业务的定义里有终止节点
    /// </summary>
    public const string BusinessTerminateForbidden = "WORKFLOW_VALIDATION_102";

    /// <summary>
    /// 变量或信号载荷不是 JSON 对象
    /// </summary>
    public const string JsonObjectRequired = "WORKFLOW_VALIDATION_103";

    /// <summary>
    /// 列表的筛选或排序字段不受支持
    /// </summary>
    public const string QueryUnsupported = "WORKFLOW_VALIDATION_104";

    /// <summary>
    /// 组织类受理人规则的参数不合法
    /// </summary>
    /// <remarks>
    /// 编码类规则（角色、部门、部门负责人、岗位）至少给一个编码；主管类规则（发起人主管、主管链）至多给一个 1～10 的层级。发布定义时由框架的结构校验收进问题列表
    /// </remarks>
    public const string AssigneeRuleInvalid = "WORKFLOW_VALIDATION_105";

    /// <summary>
    /// 待办不存在、已办理或不归调用方
    /// </summary>
    public const string TaskNotFound = "WORKFLOW_NOTFOUND_103";

    /// <summary>
    /// 审批代理不存在或不是本人的
    /// </summary>
    public const string DelegationNotFound = "WORKFLOW_NOTFOUND_130";

    /// <summary>
    /// 常用意见不存在或不是本人的
    /// </summary>
    public const string OpinionNotFound = "WORKFLOW_NOTFOUND_131";

    /// <summary>
    /// 转办或加签的目标不能作为受理人
    /// </summary>
    /// <remarks>
    /// 目标不是当前一侧可见的在用账号（不存在、已停用、已删除或是运维支持成员）
    /// </remarks>
    public const string AssigneeUnavailable = "WORKFLOW_VALIDATION_106";

    /// <summary>
    /// 审批业务没有登记
    /// </summary>
    public const string BusinessNotRegistered = "WORKFLOW_VALIDATION_107";

    /// <summary>
    /// 子流程不能单独撤回
    /// </summary>
    public const string WithdrawSubWorkflow = "WORKFLOW_VALIDATION_108";

    /// <summary>
    /// 审批业务的实例缺少单据 ID
    /// </summary>
    /// <remarks>
    /// 名字等于业务码的顶层实例没有关联 ID，走到带结论的结束节点时回写不了单据，结束节点故障
    /// </remarks>
    public const string BusinessIdMissing = "WORKFLOW_VALIDATION_109";

    /// <summary>
    /// 一次查询的单据太多
    /// </summary>
    public const string ProgressTooMany = "WORKFLOW_VALIDATION_110";

    /// <summary>
    /// 这条待办前面没有可以退回到的节点
    /// </summary>
    public const string ReturnTargetMissing = "WORKFLOW_VALIDATION_130";

    /// <summary>
    /// 不能退回到所选的节点
    /// </summary>
    /// <remarks>
    /// 只能退回到审批详情待办里 <c>returnTargets</c> 列出的节点：走过的、在当前节点之前、执行时没有并行的别的分支
    /// </remarks>
    public const string ReturnTargetInvalid = "WORKFLOW_VALIDATION_131";

    /// <summary>
    /// 代理的结束时间要晚于开始时间
    /// </summary>
    public const string DelegationPeriodInvalid = "WORKFLOW_VALIDATION_132";

    /// <summary>
    /// 代理的结束时间已过
    /// </summary>
    public const string DelegationEnded = "WORKFLOW_VALIDATION_133";

    /// <summary>
    /// 不能代理给自己
    /// </summary>
    public const string DelegationToSelf = "WORKFLOW_VALIDATION_134";

    /// <summary>
    /// 跳转的目标不是这个定义里的审批节点或并行网关
    /// </summary>
    public const string JumpTargetInvalid = "WORKFLOW_VALIDATION_135";

    /// <summary>
    /// 待办的节点有要填写的表单字段，不能批量同意
    /// </summary>
    public const string TaskNeedsForm = "WORKFLOW_VALIDATION_136";

    /// <summary>
    /// 导入的内容不是流程定义导出文件
    /// </summary>
    public const string DefinitionImportInvalid = "WORKFLOW_VALIDATION_137";

    /// <summary>
    /// 导入文件里的定义个数不在 1 到上限之间
    /// </summary>
    public const string DefinitionImportCount = "WORKFLOW_VALIDATION_138";

    /// <summary>
    /// 统计的范围不对：止不晚于起，或相隔超过上限
    /// </summary>
    public const string StatisticsRangeInvalid = "WORKFLOW_VALIDATION_139";

    /// <summary>
    /// 统计范围里的办理记录超过上限
    /// </summary>
    public const string StatisticsTooMany = "WORKFLOW_VALIDATION_140";

    /// <summary>
    /// 审批发起即故障
    /// </summary>
    /// <remarks>
    /// 首个节点就故障（如审批节点找不到人），整单失败、随业务回滚，不留半截审批
    /// </remarks>
    public const string StartFaulted = "WORKFLOW_CONFLICT_101";

    /// <summary>
    /// 流程已结束，不能撤回
    /// </summary>
    public const string WithdrawFinished = "WORKFLOW_CONFLICT_102";

    /// <summary>
    /// 这个流程的每条待办都刚催办过，冷却中
    /// </summary>
    /// <remarks>
    /// 同一条待办两次催办之间至少隔 <c>BasicApp:Workflow:UrgeCooldownMinutes</c>
    /// </remarks>
    public const string UrgeCoolingDown = "WORKFLOW_CONFLICT_130";

    /// <summary>
    /// 流程没有在等人办理（不在运行或没有待办），不能催办
    /// </summary>
    public const string UrgeNotWaiting = "WORKFLOW_CONFLICT_131";

    /// <summary>
    /// 与本人别的代理时间重叠
    /// </summary>
    public const string DelegationOverlaps = "WORKFLOW_CONFLICT_132";

    /// <summary>
    /// 常用意见已到上限
    /// </summary>
    public const string OpinionLimitReached = "WORKFLOW_CONFLICT_133";

    /// <summary>
    /// 本人已有内容相同的常用意见
    /// </summary>
    public const string OpinionDuplicate = "WORKFLOW_CONFLICT_134";

    /// <summary>
    /// 复制的目标名字在这一侧已有流程定义
    /// </summary>
    public const string DefinitionNameTaken = "WORKFLOW_CONFLICT_135";

    /// <summary>
    /// 调用方在这个流程里没有可以撤销的审批意见
    /// </summary>
    /// <remarks>
    /// 只能撤销自己最近的一次办理：那个节点还在等别人，或已经完成、下一步还没人办理；流程不在运行中同样没有
    /// </remarks>
    public const string RevokeNothing = "WORKFLOW_CONFLICT_136";

    /// <summary>
    /// 没有查看这条审批的权限
    /// </summary>
    /// <remarks>
    /// 详情按参与关系鉴权：发起人、当前受理人、办理过（办理、退回、转办、加签）或被抄送过的人，或持有 <c>workflow.workflow-instances.read</c>
    /// </remarks>
    public const string ApprovalHidden = "WORKFLOW_DENIED_101";

    /// <summary>
    /// 只能撤回自己发起的流程
    /// </summary>
    public const string WithdrawNotStarter = "WORKFLOW_DENIED_102";

    /// <summary>
    /// 表单绑定写得不对
    /// </summary>
    /// <remarks>
    /// 定义的 <c>properties.form</c>、节点的 <c>FormFields</c> 写法不对，模板或版本不可用，字段不在模板里，审批业务的定义绑定了表单，或表单模块没开
    /// </remarks>
    public const string FormBindingInvalid = "WORKFLOW_VALIDATION_121";

    /// <summary>
    /// 可发起范围写得不对
    /// </summary>
    public const string StartersInvalid = "WORKFLOW_VALIDATION_122";

    /// <summary>
    /// 绑定了表单的流程要从发起中心发起
    /// </summary>
    public const string LaunchRequired = "WORKFLOW_VALIDATION_123";

    /// <summary>
    /// 发起中心没有这个流程
    /// </summary>
    /// <remarks>
    /// 没有已发布的版本、没有绑定表单，或是审批业务的流程
    /// </remarks>
    public const string LaunchNotFound = "WORKFLOW_NOTFOUND_121";

    /// <summary>
    /// 调用方不在可发起范围里
    /// </summary>
    public const string LaunchDenied = "WORKFLOW_DENIED_121";

    /// <summary>
    /// 表单模块没有开启
    /// </summary>
    /// <remarks>
    /// 绑定了表单的流程不能发起，也不能提交表单数据
    /// </remarks>
    public const string FormsUnavailable = "WORKFLOW_UNAVAILABLE_121";

    /// <summary>
    /// 只能催办自己发起的流程
    /// </summary>
    public const string UrgeNotStarter = "WORKFLOW_DENIED_130";

    /// <summary>
    /// 调用方不是用户，不能设置审批代理
    /// </summary>
    public const string DelegationNoUser = "WORKFLOW_DENIED_131";

    /// <summary>
    /// 调用方不是用户，不能设置常用意见
    /// </summary>
    public const string OpinionNoUser = "WORKFLOW_DENIED_132";
}
