// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Tenancy;

/// <summary>
/// 租户包的消息键
/// </summary>
/// <remarks>
/// 各区域文案在 <c>Localization/&lt;区域&gt;.json</c>。操作说明用约定键 <c>&lt;操作 ID&gt;.description</c>（<c>-</c> 换成 <c>_</c>）
/// </remarks>
public static class TenancyMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.tenancy";

    /// <summary>
    /// 操作 <c>tenants.create</c> 的说明
    /// </summary>
    public const string CreateTenantDescription = "tenants.create.description";

    /// <summary>
    /// 操作 <c>tenants.get</c> 的说明
    /// </summary>
    public const string GetTenantDescription = "tenants.get.description";

    /// <summary>
    /// 操作 <c>tenants.list</c> 的说明
    /// </summary>
    public const string ListTenantsDescription = "tenants.list.description";

    /// <summary>
    /// 操作 <c>tenants.update</c> 的说明
    /// </summary>
    public const string UpdateTenantDescription = "tenants.update.description";

    /// <summary>
    /// 操作 <c>tenants.suspend</c> 的说明
    /// </summary>
    public const string SuspendTenantsDescription = "tenants.suspend.description";

    /// <summary>
    /// 操作 <c>tenants.resume</c> 的说明
    /// </summary>
    public const string ResumeTenantsDescription = "tenants.resume.description";

    /// <summary>
    /// 操作 <c>tenants.delete</c> 的说明
    /// </summary>
    public const string DeleteTenantsDescription = "tenants.delete.description";

    /// <summary>
    /// 操作 <c>tenants.initialize-admin</c> 的说明
    /// </summary>
    public const string InitializeAdminDescription = "tenants.initialize_admin.description";

    /// <summary>
    /// 操作 <c>tenants.transfer-owner</c> 的说明
    /// </summary>
    public const string TransferOwnerDescription = "tenants.transfer_owner.description";

    /// <summary>
    /// 操作 <c>tenants.configure-database</c> 的说明
    /// </summary>
    public const string ConfigureDatabaseDescription = "tenants.configure_database.description";

    /// <summary>
    /// 操作 <c>tenants.initialize-database</c> 的说明
    /// </summary>
    public const string InitializeDatabaseDescription = "tenants.initialize_database.description";

    /// <summary>
    /// 租户不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string TenantNotFound = "tenancy.tenant.not_found";

    /// <summary>
    /// 免费套餐不能标价
    /// </summary>
    public const string FreeEditionPriced = "tenancy.edition.free_priced";

    /// <summary>
    /// 租户存储空间不足（已用、上限与这次需要，MB）
    /// </summary>
    public const string StorageQuotaExceeded = "tenancy.quota.storage";

    /// <summary>
    /// 租户席位已达上限（已用与上限）
    /// </summary>
    public const string SeatQuotaExceeded = "tenancy.quota.seats";

    /// <summary>
    /// 订阅属于租户，平台没有订阅
    /// </summary>
    public const string SubscriptionTenantOnly = "tenancy.subscription.tenant_only";

    /// <summary>
    /// 操作 <c>tenants.quotas</c> 的说明
    /// </summary>
    public const string ListTenantQuotasDescription = "tenants.quotas.description";

    /// <summary>
    /// 操作 <c>subscription.get</c> 的说明
    /// </summary>
    public const string GetSubscriptionDescription = "subscription.get.description";

    /// <summary>
    /// 租户 ID 已被占用
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string TenantIdTaken = "tenancy.tenant.id_taken";

    /// <summary>
    /// 自定义域名已被别的租户绑定
    /// </summary>
    /// <remarks>
    /// 参数 <c>domain</c>
    /// </remarks>
    public const string DomainTaken = "tenancy.tenant.domain_taken";

    /// <summary>
    /// 管理员已初始化
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string AdminInitialized = "tenancy.tenant.admin_initialized";

    /// <summary>
    /// 租户下还有用户
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>、<c>count</c>
    /// </remarks>
    public const string HasUsers = "tenancy.tenant.has_users";

    /// <summary>
    /// 租户已过到期时间，先延长到期时间再恢复
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string TenantExpired = "tenancy.tenant.expired";

    /// <summary>
    /// 只有平台主体能管理租户
    /// </summary>
    public const string PlatformOnly = "tenancy.tenant.platform_only";

    /// <summary>
    /// 列表筛选不受支持
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>、<c>operator</c>
    /// </remarks>
    public const string FilterUnsupported = "tenancy.tenant.filter_unsupported";

    /// <summary>
    /// 列表排序字段不受支持
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string SortUnsupported = "tenancy.tenant.sort_unsupported";

    /// <summary>
    /// 管理员登录名已被占用
    /// </summary>
    /// <remarks>
    /// 参数 <c>userName</c>
    /// </remarks>
    public const string AdminNameTaken = "tenancy.admin.name_taken";

    /// <summary>
    /// 没有租户初始化扩展
    /// </summary>
    public const string NoInitializer = "tenancy.tenant.no_initializer";

    /// <summary>
    /// 操作 <c>tenants.mine</c> 的说明
    /// </summary>
    public const string MyTenantsDescription = "tenants.mine.description";

    /// <summary>
    /// 操作 <c>tenant-members.list</c> 的说明（约定键把 <c>-</c> 换成 <c>_</c>）
    /// </summary>
    public const string ListTenantMembersDescription = "tenant_members.list.description";

    /// <summary>
    /// 操作 <c>tenant-members.create</c> 的说明
    /// </summary>
    public const string AddTenantMemberDescription = "tenant_members.create.description";

    /// <summary>
    /// 操作 <c>tenant-members.delete</c> 的说明
    /// </summary>
    public const string RemoveTenantMembersDescription = "tenant_members.delete.description";

    /// <summary>
    /// 用户已是该租户的成员
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>、<c>userId</c>、<c>user</c>（显示名）
    /// </remarks>
    public const string MemberExists = "tenancy.member.exists";

    /// <summary>
    /// 成员行不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string MemberNotFound = "tenancy.member.not_found";

    /// <summary>
    /// 要加为成员的用户不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>userId</c>
    /// </remarks>
    public const string MemberUserNotFound = "tenancy.member.user_not_found";

    /// <summary>
    /// 操作 <c>editions.list</c> 的说明
    /// </summary>
    public const string ListEditionsDescription = "editions.list.description";

    /// <summary>
    /// 操作 <c>editions.get</c> 的说明
    /// </summary>
    public const string GetEditionDescription = "editions.get.description";

    /// <summary>
    /// 操作 <c>editions.create</c> 的说明
    /// </summary>
    public const string CreateEditionDescription = "editions.create.description";

    /// <summary>
    /// 操作 <c>editions.update</c> 的说明
    /// </summary>
    public const string UpdateEditionDescription = "editions.update.description";

    /// <summary>
    /// 操作 <c>editions.set-permissions</c> 的说明
    /// </summary>
    /// <remarks>
    /// 约定键把 <c>-</c> 换成 <c>_</c>
    /// </remarks>
    public const string SetEditionPermissionsDescription = "editions.set_permissions.description";

    /// <summary>
    /// 操作 <c>editions.delete</c> 的说明
    /// </summary>
    public const string DeleteEditionsDescription = "editions.delete.description";

    /// <summary>
    /// 操作 <c>tenants.change-edition</c> 的说明
    /// </summary>
    public const string ChangeTenantEditionDescription = "tenants.change_edition.description";

    /// <summary>
    /// 套餐不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string EditionNotFound = "tenancy.edition.not_found";

    /// <summary>
    /// 套餐编码已被占用
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string EditionCodeTaken = "tenancy.edition.code_taken";

    /// <summary>
    /// 套餐还有租户在用
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string EditionInUse = "tenancy.edition.in_use";

    /// <summary>
    /// 套餐已停用，不能再分配给租户
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string EditionDisabled = "tenancy.edition.disabled";

    /// <summary>
    /// 缺省套餐必须启用
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string EditionDefaultDisabled = "tenancy.edition.default_disabled";

    /// <summary>
    /// 白名单里的权限不是租户能生效的
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string EditionPermissionInvalid = "tenancy.edition.permission_invalid";

    /// <summary>
    /// 没有缺省套餐
    /// </summary>
    public const string NoDefaultEdition = "tenancy.edition.no_default";
    /// <summary>
    /// 租户还没有所有者
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string OwnerMissing = "tenancy.owner.missing";

    /// <summary>
    /// 已经是所有者
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>、<c>userId</c>（<c>userId</c> 只随 details 返回）
    /// </remarks>
    public const string AlreadyOwner = "tenancy.owner.already";

    /// <summary>
    /// 所有者不能移出成员
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>、<c>user</c>（显示名）
    /// </remarks>
    public const string OwnerRemoval = "tenancy.owner.removal";

    /// <summary>
    /// 新所有者不合格
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>、<c>userId</c>（<c>userId</c> 只随 details 返回）
    /// </remarks>
    public const string OwnerIneligible = "tenancy.owner.ineligible";

    /// <summary>
    /// 成员类型与账号不符
    /// </summary>
    /// <remarks>
    /// 参数 <c>userId</c>、<c>user</c>（显示名）、<c>memberType</c>
    /// </remarks>
    public const string MemberTypeMismatch = "tenancy.member.type_mismatch";

    /// <summary>
    /// 成员的到期时间不晚于生效时间
    /// </summary>
    public const string MemberWindowInvalid = "tenancy.member.window_invalid";

    /// <summary>
    /// 独立库已就绪
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string DatabaseInitialized = "tenancy.database.initialized";

    /// <summary>
    /// 独立库还没就绪
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string DatabaseNotReady = "tenancy.database.not_ready";

    /// <summary>
    /// 独立库要给连接串
    /// </summary>
    public const string ConnectionRequired = "tenancy.database.connection_required";

    /// <summary>
    /// 租户是共库
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string NotIsolated = "tenancy.database.not_isolated";

    /// <summary>
    /// 租户在共库里已有业务数据
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>、<c>table</c>（查到数据的一张表）
    /// </remarks>
    public const string SharedDataExists = "tenancy.database.shared_data_exists";

    /// <summary>
    /// 到期作业的显示名
    /// </summary>
    public const string ExpiryJobTitle = "jobs.tenancy.tenants.expire.title";

    /// <summary>
    /// 到期作业的说明
    /// </summary>
    public const string ExpiryJobDescription = "jobs.tenancy.tenants.expire.description";

    /// <summary>
    /// 到期提醒作业的显示名
    /// </summary>
    public const string ReminderJobTitle = "jobs.tenancy.tenants.remind.title";

    /// <summary>
    /// 到期提醒作业的说明
    /// </summary>
    public const string ReminderJobDescription = "jobs.tenancy.tenants.remind.description";

    /// <summary>
    /// 到期提醒参数不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string ExpiryReminderSettingsInvalid = "tenancy.expiry_reminder.invalid";

    /// <summary>
    /// 租户没有可以接收到期提醒的管理员
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string ExpiryReminderNoRecipients = "tenancy.expiry_reminder.no_recipients";

    /// <summary>
    /// 到期提醒已开始投递，但结果没有记下
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenantId</c>
    /// </remarks>
    public const string ExpiryReminderOutcomeUnknown = "tenancy.expiry_reminder.outcome_unknown";

    /// <summary>
    /// 发给租户管理员的提醒标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>days</c>（还剩几天）
    /// </remarks>
    public const string ExpiryReminderTitle = "tenancy.expiry_reminder.title";

    /// <summary>
    /// 发给租户管理员的提醒正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenant</c>（名称）、<c>expiresAt</c>（按业务时区写好的到期时间）、<c>days</c>
    /// </remarks>
    public const string ExpiryReminderContent = "tenancy.expiry_reminder.content";

    /// <summary>
    /// 发给平台运营的提醒标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenant</c>（名称）、<c>days</c>
    /// </remarks>
    public const string ExpiryReminderPlatformTitle = "tenancy.expiry_reminder.platform_title";

    /// <summary>
    /// 发给平台运营的提醒正文：租户管理员已收到
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenant</c>、<c>tenantId</c>、<c>expiresAt</c>、<c>count</c>（送达人数）
    /// </remarks>
    public const string ExpiryReminderPlatformDelivered = "tenancy.expiry_reminder.platform_delivered";

    /// <summary>
    /// 发给平台运营的提醒正文：租户管理员没收到
    /// </summary>
    /// <remarks>
    /// 参数 <c>tenant</c>、<c>tenantId</c>、<c>expiresAt</c>、<c>reason</c>
    /// </remarks>
    public const string ExpiryReminderPlatformUndelivered = "tenancy.expiry_reminder.platform_undelivered";

    /// <summary>
    /// 公开事件「租户已创建」的显示名
    /// </summary>
    /// <remarks>
    /// Contracts 的 <c>PublicEvents</c> 里这个事件的 <c>NameKey</c>；Webhook 订阅选事件时按调用方区域显示
    /// </remarks>
    public const string PublicEventTenantCreated = "tenancy.public_events.tenant_created";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(TenancyMessages)));

    /// <summary>
    /// 本包的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
