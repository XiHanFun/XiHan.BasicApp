// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Access;

/// <summary>
/// 授权包的错误码：<c>ACCESS_&lt;KIND&gt;_&lt;NNN&gt;</c>
/// </summary>
public static class AccessErrors
{
    /// <summary>
    /// 角色不存在（或不在当前主体的作用侧）
    /// </summary>
    public const string RoleNotFound = "ACCESS_NOTFOUND_001";

    /// <summary>
    /// 用户不存在或不在角色所属的租户
    /// </summary>
    public const string MemberNotFound = "ACCESS_NOTFOUND_002";

    /// <summary>
    /// 角色码在该作用侧已被占用
    /// </summary>
    public const string RoleCodeTaken = "ACCESS_CONFLICT_001";

    /// <summary>
    /// 内建角色不能删除
    /// </summary>
    public const string BuiltInRole = "ACCESS_CONFLICT_002";

    /// <summary>
    /// 权限码不在权限目录里
    /// </summary>
    public const string PermissionUnknown = "ACCESS_VALIDATION_001";

    /// <summary>
    /// 权限的作用侧与角色所在侧不符
    /// </summary>
    /// <remarks>
    /// 平台角色只能授平台 / 两侧权限，租户角色只能授租户 / 两侧权限
    /// </remarks>
    public const string PermissionScopeMismatch = "ACCESS_VALIDATION_002";

    /// <summary>
    /// 列表的筛选或排序字段不受支持
    /// </summary>
    public const string QueryUnsupported = "ACCESS_VALIDATION_003";

    /// <summary>
    /// 平台角色的数据范围只能是全部、不能带自定义部门
    /// </summary>
    public const string DataScopeNotApplicable = "ACCESS_VALIDATION_004";

    /// <summary>
    /// 自定义数据范围至少要有一个部门
    /// </summary>
    public const string CustomScopeEmpty = "ACCESS_VALIDATION_005";

    /// <summary>
    /// 自定义数据范围里的部门不在当前租户
    /// </summary>
    public const string DepartmentNotFound = "ACCESS_NOTFOUND_003";

    /// <summary>
    /// 租户主体要看平台侧的权限目录
    /// </summary>
    public const string PlatformSideDenied = "ACCESS_DENIED_001";

    /// <summary>
    /// 菜单只能在平台侧管理
    /// </summary>
    public const string MenuPlatformOnly = "ACCESS_DENIED_002";

    /// <summary>
    /// 菜单节点不存在
    /// </summary>
    public const string MenuNotFound = "ACCESS_NOTFOUND_004";

    /// <summary>
    /// 菜单编码已被占用
    /// </summary>
    public const string MenuCodeTaken = "ACCESS_CONFLICT_003";

    /// <summary>
    /// 页面菜单由页面登记生成，不能删除
    /// </summary>
    public const string MenuBuiltIn = "ACCESS_CONFLICT_004";

    /// <summary>
    /// 目录下还有节点，不能删除
    /// </summary>
    public const string MenuHasChildren = "ACCESS_CONFLICT_005";

    /// <summary>
    /// 上级节点不合规
    /// </summary>
    public const string MenuParentInvalid = "ACCESS_VALIDATION_006";

    /// <summary>
    /// 外链地址不合规（外链须是 http / https 绝对地址，目录不能有）
    /// </summary>
    public const string MenuUrlInvalid = "ACCESS_VALIDATION_007";

    /// <summary>
    /// 页面菜单的来源字段（新建、路由、组件、权限、外链）归页面登记
    /// </summary>
    public const string MenuPageManaged = "ACCESS_VALIDATION_008";

    /// <summary>
    /// 目录与外链必须有标题
    /// </summary>
    public const string MenuTitleRequired = "ACCESS_VALIDATION_009";

    /// <summary>
    /// 只有页面菜单能恢复默认
    /// </summary>
    public const string MenuNotPage = "ACCESS_VALIDATION_010";

    /// <summary>
    /// 有效期不合法：到期须晚于生效
    /// </summary>
    public const string WindowInvalid = "ACCESS_VALIDATION_011";

    /// <summary>
    /// 用户级数据范围只在租户侧设置
    /// </summary>
    public const string UserDataScopeTenantOnly = "ACCESS_VALIDATION_012";

    /// <summary>
    /// 用户级自定义数据范围要列出部门，其他范围不能带部门
    /// </summary>
    public const string UserDataScopeDepartments = "ACCESS_VALIDATION_013";

    /// <summary>
    /// 字段安全规则不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string FieldRuleNotFound = "ACCESS_NOTFOUND_005";

    /// <summary>
    /// 这一侧这个目标在这个字段上已有规则
    /// </summary>
    /// <remarks>
    /// 参数 <c>entity</c>、<c>field</c>
    /// </remarks>
    public const string FieldRuleTaken = "ACCESS_CONFLICT_006";

    /// <summary>
    /// 实体没有登记字段安全
    /// </summary>
    /// <remarks>
    /// 参数 <c>entity</c>
    /// </remarks>
    public const string FieldEntityUnknown = "ACCESS_VALIDATION_014";

    /// <summary>
    /// 实体没有这个可配置字段
    /// </summary>
    /// <remarks>
    /// 参数 <c>entity</c>、<c>field</c>
    /// </remarks>
    public const string FieldUnknown = "ACCESS_VALIDATION_015";

    /// <summary>
    /// 读取方式不适用于这个字段
    /// </summary>
    /// <remarks>
    /// 非文本只能明文或隐藏，不可空的不能隐藏
    /// 参数 <c>field</c>、<c>strategy</c>
    /// </remarks>
    public const string FieldStrategyNotApplicable = "ACCESS_VALIDATION_016";

    /// <summary>
    /// 明文且可改写的规则什么都没限制
    /// </summary>
    public const string FieldRuleNoEffect = "ACCESS_VALIDATION_017";

    /// <summary>
    /// 部分脱敏的保留位数不合规
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string FieldKeepInvalid = "ACCESS_VALIDATION_018";

    /// <summary>
    /// 固定文本缺失或过长
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string FieldReplacementInvalid = "ACCESS_VALIDATION_019";

    /// <summary>
    /// 部门目标只在租户侧
    /// </summary>
    public const string FieldTargetTenantOnly = "ACCESS_VALIDATION_020";

    /// <summary>
    /// 目标（角色或部门）已停用
    /// </summary>
    /// <remarks>
    /// 参数 <c>kind</c>、<c>id</c>
    /// </remarks>
    public const string FieldTargetDisabled = "ACCESS_VALIDATION_021";

    /// <summary>
    /// 角色不能继承自己
    /// </summary>
    public const string RoleSelfParent = "ACCESS_VALIDATION_022";

    /// <summary>
    /// 内置角色不参与继承
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string InheritanceBuiltIn = "ACCESS_VALIDATION_023";

    /// <summary>
    /// 停用的角色不能设为上级
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string ParentDisabled = "ACCESS_VALIDATION_024";

    /// <summary>
    /// 设为上级会形成环路
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string InheritanceCycle = "ACCESS_VALIDATION_025";

    /// <summary>
    /// 已经间接继承，不必再直接继承
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string InheritanceRedundant = "ACCESS_VALIDATION_026";

    /// <summary>
    /// 委托人与被委托人是同一人
    /// </summary>
    public const string DelegationSelf = "ACCESS_VALIDATION_027";

    /// <summary>
    /// 委托须且只能指定一个权限码或一个角色
    /// </summary>
    public const string DelegationTargetInvalid = "ACCESS_VALIDATION_028";

    /// <summary>
    /// 委托的到期时间须晚于当前时间与生效时间
    /// </summary>
    public const string DelegationWindowInvalid = "ACCESS_VALIDATION_029";

    /// <summary>
    /// 委托人此刻没有所委托的权限或角色
    /// </summary>
    /// <remarks>
    /// 参数 <c>target</c>
    /// </remarks>
    public const string DelegatorNotHolding = "ACCESS_VALIDATION_030";

    /// <summary>
    /// 委托的角色停用或是内置角色
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string DelegationRoleInvalid = "ACCESS_VALIDATION_031";

    /// <summary>
    /// 已有一条相同且未到期的委托
    /// </summary>
    public const string DelegationTaken = "ACCESS_CONFLICT_007";

    /// <summary>
    /// 角色仍被其他角色继承，不能删除
    /// </summary>
    public const string RoleHasChildren = "ACCESS_CONFLICT_008";

    /// <summary>
    /// 委托已撤销或已到期
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string DelegationClosed = "ACCESS_CONFLICT_009";

    /// <summary>
    /// 委托不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string DelegationNotFound = "ACCESS_NOTFOUND_006";

    /// <summary>
    /// 主体在权限码上没有这条授予或拒绝
    /// </summary>
    /// <remarks>
    /// 参数 <c>permission</c>、<c>action</c>
    /// </remarks>
    public const string ConditionBindingMissing = "ACCESS_VALIDATION_032";

    /// <summary>
    /// 角色停用或是内置角色，不能挂条件
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string ConditionSubjectInvalid = "ACCESS_VALIDATION_033";

    /// <summary>
    /// 一个绑定的条件组超出上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string ConditionGroupsExceeded = "ACCESS_VALIDATION_034";

    /// <summary>
    /// 一个条件组的子句超出上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string ConditionClausesExceeded = "ACCESS_VALIDATION_035";

    /// <summary>
    /// 权限条件不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string ConditionNotFound = "ACCESS_NOTFOUND_007";

    /// <summary>
    /// 当前条件下不允许此操作
    /// </summary>
    /// <remarks>
    /// 参数 <c>permission</c>
    /// </remarks>
    public const string ConditionNotMet = "ACCESS_DENIED_003";

    /// <summary>
    /// 客户端地址写错（试算、解封）
    /// </summary>
    /// <remarks>
    /// 参数 <c>ip</c>
    /// </remarks>
    public const string TrialIpInvalid = "ACCESS_VALIDATION_036";

    /// <summary>
    /// 访问策略编码含空白
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string PolicyCodeInvalid = "ACCESS_VALIDATION_037";

    /// <summary>
    /// 访问策略没有条件
    /// </summary>
    public const string PolicyConditionsRequired = "ACCESS_VALIDATION_038";

    /// <summary>
    /// 访问策略的条件组或条件超过上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>maxGroups</c>、<c>maxConditions</c>
    /// </remarks>
    public const string PolicyConditionsExceeded = "ACCESS_VALIDATION_039";

    /// <summary>
    /// 访问策略的失效时间不晚于生效时间
    /// </summary>
    public const string PolicyWindowInvalid = "ACCESS_VALIDATION_040";

    /// <summary>
    /// 启用中的拒绝策略会拦下当前这次请求（防自锁）
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string PolicySelfLockout = "ACCESS_VALIDATION_041";

    /// <summary>
    /// 访问策略的模板不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string PolicyTemplateUnknown = "ACCESS_VALIDATION_042";

    /// <summary>
    /// 访问策略编码在这一侧已存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string PolicyCodeTaken = "ACCESS_CONFLICT_010";

    /// <summary>
    /// 访问策略不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string PolicyNotFound = "ACCESS_NOTFOUND_008";

    /// <summary>
    /// 调用被访问策略拒绝
    /// </summary>
    public const string PolicyDenied = "ACCESS_DENIED_004";

    /// <summary>
    /// 登录被登录时机的访问策略拒绝
    /// </summary>
    public const string PolicyLoginDenied = "ACCESS_DENIED_005";

    /// <summary>
    /// 登录失败自动封禁的参数写错
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string LoginAutoBanInvalid = "ACCESS_VALIDATION_043";

    /// <summary>
    /// 要解封的地址没有被封禁
    /// </summary>
    /// <remarks>
    /// 参数 <c>ip</c>
    /// </remarks>
    public const string LoginBanNotFound = "ACCESS_NOTFOUND_009";

    /// <summary>
    /// 来源地址因登录失败次数过多被暂时封禁
    /// </summary>
    /// <remarks>
    /// 参数 <c>retryAfter</c>（秒）
    /// </remarks>
    public const string LoginBanned = "ACCESS_UNAVAILABLE_001";

    /// <summary>
    /// 约束规则编码含空白
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string ConstraintCodeInvalid = "ACCESS_VALIDATION_044";

    /// <summary>
    /// 约束类型用不了这种目标类型
    /// </summary>
    /// <remarks>
    /// 参数 <c>type</c>、<c>targetType</c>
    /// </remarks>
    public const string ConstraintTargetMismatch = "ACCESS_VALIDATION_045";

    /// <summary>
    /// 规则项太少
    /// </summary>
    /// <remarks>
    /// 参数 <c>min</c>
    /// </remarks>
    public const string ConstraintItemsTooFew = "ACCESS_VALIDATION_046";

    /// <summary>
    /// 规则项目标重复
    /// </summary>
    /// <remarks>
    /// 参数 <c>target</c>
    /// </remarks>
    public const string ConstraintItemDuplicate = "ACCESS_VALIDATION_047";

    /// <summary>
    /// 规则项目标不在这一侧或不可用
    /// </summary>
    /// <remarks>
    /// 参数 <c>target</c>
    /// </remarks>
    public const string ConstraintTargetInvalid = "ACCESS_VALIDATION_048";

    /// <summary>
    /// 条件类约束没有条件，或条件超过上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>maxGroups</c>、<c>maxConditions</c>
    /// </remarks>
    public const string ConstraintConditionsRequired = "ACCESS_VALIDATION_049";

    /// <summary>
    /// 要激活的角色此刻不持有
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string ActivationRoleNotHeld = "ACCESS_VALIDATION_050";

    /// <summary>
    /// 约束规则编码在这一侧已存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string ConstraintCodeTaken = "ACCESS_CONFLICT_011";

    /// <summary>
    /// 违反了拦截类的约束规则，这次变更没做
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>、<c>name</c>
    /// </remarks>
    public const string ConstraintViolated = "ACCESS_CONFLICT_012";

    /// <summary>
    /// 约束规则不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string ConstraintRuleNotFound = "ACCESS_NOTFOUND_010";

    /// <summary>
    /// 会话角色记录不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SessionRoleNotFound = "ACCESS_NOTFOUND_011";

    /// <summary>
    /// 字段受字段安全保护，不能筛选、排序或关键字搜索
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string FieldProtected = "ACCESS_DENIED_006";

    /// <summary>
    /// 字段对调用方只读，不能填写或修改
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string FieldReadOnly = "ACCESS_DENIED_007";

    /// <summary>
    /// 授权申请不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string PermissionRequestNotFound = "ACCESS_NOTFOUND_012";

    /// <summary>
    /// 数据范围维度没有登记
    /// </summary>
    /// <remarks>
    /// 参数 <c>dimension</c>
    /// </remarks>
    public const string DataScopeDimensionNotFound = "ACCESS_NOTFOUND_014";

    /// <summary>
    /// 授权申请没有指定角色或权限
    /// </summary>
    public const string PermissionRequestTargetRequired = "ACCESS_VALIDATION_051";

    /// <summary>
    /// 申请的权限不存在或不属于这一侧
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string PermissionRequestPermissionUnknown = "ACCESS_VALIDATION_052";

    /// <summary>
    /// 期望失效时间不晚于现在
    /// </summary>
    public const string PermissionRequestExpiryPassed = "ACCESS_VALIDATION_053";

    /// <summary>
    /// 手工只能把申请置为已驳回或已撤回
    /// </summary>
    /// <remarks>
    /// 审批通过必须走审批流程并自动授权。参数 <c>status</c>
    /// </remarks>
    public const string PermissionRequestStatusInvalid = "ACCESS_VALIDATION_054";

    /// <summary>
    /// 申请的角色已停用
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string PermissionRequestRoleDisabled = "ACCESS_VALIDATION_055";

    /// <summary>
    /// 角色与权限同时申请
    /// </summary>
    /// <remarks>
    /// 二选一，提交与修改重提都校验
    /// </remarks>
    public const string PermissionRequestTargetExclusive = "ACCESS_VALIDATION_056";

    /// <summary>
    /// 动态职责分离的规则选了「需审批」
    /// </summary>
    /// <remarks>
    /// 动态职责分离在激活会话角色时判定，没有可审批的变更
    /// </remarks>
    public const string ConstraintApprovalUnsupported = "ACCESS_VALIDATION_057";

    /// <summary>
    /// 给角色或用户挑的数据范围维度没有登记
    /// </summary>
    /// <remarks>
    /// 参数 <c>dimension</c>
    /// </remarks>
    public const string DataScopeDimensionUnknown = "ACCESS_VALIDATION_061";

    /// <summary>
    /// 数据范围维度的键不合法
    /// </summary>
    /// <remarks>
    /// 键为空白、超过 128 个字符，或一个维度超过上限个键；参数 <c>dimension</c>、<c>max</c>
    /// </remarks>
    public const string DataScopeDimensionKeysInvalid = "ACCESS_VALIDATION_062";

    /// <summary>
    /// 没有用户级覆盖却给了维度取值
    /// </summary>
    public const string UserDataScopeDimensionsWithoutOverride = "ACCESS_VALIDATION_063";

    /// <summary>
    /// 给外部账号授予了不对外开放的权限码
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string PermissionNotExternal = "ACCESS_VALIDATION_064";

    /// <summary>
    /// 委托给外部账号的权限码不对外开放
    /// </summary>
    /// <remarks>
    /// 参数 <c>count</c>（不对外开放的个数）、<c>codes</c>（列出的码，过多时只列前几个）
    /// </remarks>
    public const string DelegationNotExternal = "ACCESS_VALIDATION_065";

    /// <summary>
    /// 同一对象已有待审批的申请
    /// </summary>
    public const string PermissionRequestDuplicate = "ACCESS_CONFLICT_013";

    /// <summary>
    /// 申请已经完结
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>、<c>status</c>
    /// </remarks>
    public const string PermissionRequestNotPending = "ACCESS_CONFLICT_014";

    /// <summary>
    /// 审批通过了，但指派或直授没有执行
    /// </summary>
    /// <remarks>
    /// 如违反约束规则、申请人已不在这一侧；结束节点随之故障、申请保持待审批，处理后重试流程。参数 <c>code</c>（指派或直授给的错误码）
    /// </remarks>
    public const string PermissionRequestGrantFailed = "ACCESS_CONFLICT_015";

    /// <summary>
    /// 模仿会话里不能对授权申请做写操作
    /// </summary>
    /// <remarks>
    /// 提交、修改重提、撤回、手工处理，以及授权申请审批单上的办理、转办、加签、撤回、取消、终止、重试、挂起与恢复
    /// </remarks>
    public const string PermissionRequestImpersonating = "ACCESS_CONFLICT_016";

    /// <summary>
    /// 导入用户时没能给新用户指派角色
    /// </summary>
    /// <remarks>
    /// 校验之后、写入之前角色或约束规则变了；整批导入回滚
    /// </remarks>
    public const string RoleImportFailed = "ACCESS_CONFLICT_017";

    /// <summary>
    /// 违反了要求审批的约束规则，这次变更没做
    /// </summary>
    /// <remarks>
    /// 给用户指派角色与直授权限会转为授权申请（<see cref="ConstraintApprovalSubmitted"/>）；别的变更没有审批的载体，导入时也不转，即这个错误。参数 <c>code</c>、<c>name</c>
    /// </remarks>
    public const string ConstraintApprovalRequired = "ACCESS_CONFLICT_018";

    /// <summary>
    /// 违反了要求审批的约束规则，已替用户发起授权申请
    /// </summary>
    /// <remarks>
    /// 批量结果里的一项：这一项此刻没有生效，审批通过后按原内容生效。参数 <c>code</c>、<c>name</c>、<c>requestId</c>
    /// </remarks>
    public const string ConstraintApprovalSubmitted = "ACCESS_CONFLICT_019";

    /// <summary>
    /// 只能维护自己的申请
    /// </summary>
    public const string PermissionRequestNotOwner = "ACCESS_DENIED_008";

    /// <summary>
    /// 不能审批或处理自己的申请
    /// </summary>
    public const string PermissionRequestSelfHandled = "ACCESS_DENIED_009";

    /// <summary>
    /// 处理人无权授出申请的对象
    /// </summary>
    /// <remarks>
    /// 角色要持有 <c>access.roles.assign</c>，权限要持有 <c>access.user-grants.grant</c>。参数 <c>permission</c>
    /// </remarks>
    public const string PermissionRequestCannotGrant = "ACCESS_DENIED_010";

    /// <summary>
    /// 申请人不是这一侧的在用账号
    /// </summary>
    public const string PermissionRequestRequesterInactive = "ACCESS_DENIED_011";

    /// <summary>
    /// 代他人委托时操作者自己没有所委托的权限或角色
    /// </summary>
    public const string DelegationNotEntitled = "ACCESS_DENIED_012";

    /// <summary>
    /// 审批未启用
    /// </summary>
    /// <remarks>
    /// Workflow 模块关掉时提交与重新提交授权申请即这个错误，列表照常、进度为空
    /// </remarks>
    public const string ApprovalUnavailable = "ACCESS_UNAVAILABLE_002";

    /// <summary>
    /// 某一侧的库读不出，列不全对权限码的引用
    /// </summary>
    public const string PermissionReferencesUnavailable = "ACCESS_UNAVAILABLE_003";

    /// <summary>
    /// 二次验证规则不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string StepUpRuleNotFound = "ACCESS_NOTFOUND_013";

    /// <summary>
    /// 这个操作已有二次验证规则
    /// </summary>
    /// <remarks>
    /// 参数 <c>operationId</c>
    /// </remarks>
    public const string StepUpRuleTaken = "ACCESS_CONFLICT_020";

    /// <summary>
    /// 二次验证规则指向的操作不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>operationId</c>
    /// </remarks>
    public const string StepUpOperationUnknown = "ACCESS_VALIDATION_058";

    /// <summary>
    /// 这个操作不能配置二次验证
    /// </summary>
    /// <remarks>
    /// 匿名操作与 <c>auth</c> 资源的操作（登录、续签、二次验证本身）。参数 <c>operationId</c>
    /// </remarks>
    public const string StepUpOperationIneligible = "ACCESS_VALIDATION_059";

    /// <summary>
    /// 规则的有效期不比代码声明的短，只能加严
    /// </summary>
    /// <remarks>
    /// 参数 <c>operationId</c>、<c>declared</c>（代码声明的秒数）
    /// </remarks>
    public const string StepUpRuleNotStricter = "ACCESS_VALIDATION_060";

    /// <summary>
    /// 只有外部主体的主账号能管理子账号
    /// </summary>
    public const string SubAccountMasterOnly = "ACCESS_DENIED_013";

    /// <summary>
    /// 子账号不存在，或不是本主体下的子账号
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SubAccountNotFound = "ACCESS_NOTFOUND_015";

    /// <summary>
    /// 子账号数到了上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>
    /// </remarks>
    public const string SubAccountLimitReached = "ACCESS_CONFLICT_021";

    /// <summary>
    /// 勾给子账号的权限没能授予或撤销，整个保存不成立
    /// </summary>
    /// <remarks>
    /// 被约束规则拦下，或规则要求审批。参数 <c>permission</c>（权限名称）、<c>reason</c>
    /// </remarks>
    public const string SubAccountPermissionRejected = "ACCESS_CONFLICT_022";

    /// <summary>
    /// 子账号被管理员锁定，主账号不能启停
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string SubAccountLocked = "ACCESS_CONFLICT_023";

    /// <summary>
    /// 勾了不能给这个子账号的权限
    /// </summary>
    /// <remarks>
    /// 主账号自己没有，或管理员对这个子账号明确禁止了。参数 <c>permissions</c>（权限名称，过多时只列前几个）
    /// </remarks>
    public const string SubAccountPermissionNotGrantable = "ACCESS_VALIDATION_066";

    /// <summary>
    /// 子账号的系统参数写得不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string SubAccountSettingsInvalid = "ACCESS_VALIDATION_067";
}
