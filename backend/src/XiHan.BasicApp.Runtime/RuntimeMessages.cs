// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Runtime;

/// <summary>
/// 运行时的消息目录
/// </summary>
/// <remarks>
/// 各区域文案在 <c>Localization/&lt;区域&gt;.json</c>；除下面的消息（含公开事件的显示名）外是权限显示名（约定键 <c>permissions.&lt;权限码&gt;.name</c>）
/// </remarks>
public static class RuntimeMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.runtime";

    /// <summary>
    /// 后台逐侧遍历有一处没有处理成功
    /// </summary>
    public const string SweepIncomplete = "runtime.sweep.incomplete";

    /// <summary>
    /// 租户的独立库没有升级到当前结构版本
    /// </summary>
    public const string TenantSchemaUnavailable = "runtime.schema.tenant_unavailable";

    /// <summary>
    /// 公开事件「用户已创建」的显示名
    /// </summary>
    /// <remarks>
    /// 公开事件登记在 Contracts，显示名放在常驻的运行时目录：发出事件的包关掉时名字照样取得到
    /// </remarks>
    public const string PublicEventUserCreated = "runtime.public_events.identity_user_created";

    /// <summary>
    /// 公开事件「用户状态已变更」的显示名
    /// </summary>
    public const string PublicEventUserStatusChanged = "runtime.public_events.identity_user_status_changed";

    /// <summary>
    /// 公开事件「部门成员已变更」的显示名
    /// </summary>
    public const string PublicEventMembershipChanged = "runtime.public_events.organization_membership_changed";

    /// <summary>
    /// 公开事件「租户已创建」的显示名
    /// </summary>
    public const string PublicEventTenantCreated = "runtime.public_events.tenancy_tenant_created";

    /// <summary>
    /// 公开事件「审批已结束」的显示名
    /// </summary>
    public const string PublicEventApprovalCompleted = "runtime.public_events.workflow_approval_completed";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(RuntimeMessages)));

    /// <summary>
    /// 运行时的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
