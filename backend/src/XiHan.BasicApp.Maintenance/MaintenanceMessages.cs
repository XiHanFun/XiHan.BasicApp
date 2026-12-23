// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Maintenance;

/// <summary>
/// 运维包的消息键
/// </summary>
public static class MaintenanceMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.maintenance";

    /// <summary>
    /// 操作 <c>jobs.list</c> 的说明
    /// </summary>
    public const string ListJobsDescription = "jobs.list.description";

    /// <summary>
    /// 操作 <c>jobs.get</c> 的说明
    /// </summary>
    public const string GetJobDescription = "jobs.get.description";

    /// <summary>
    /// 操作 <c>jobs.pause</c> 的说明
    /// </summary>
    public const string PauseJobsDescription = "jobs.pause.description";

    /// <summary>
    /// 操作 <c>jobs.resume</c> 的说明
    /// </summary>
    public const string ResumeJobsDescription = "jobs.resume.description";

    /// <summary>
    /// 操作 <c>jobs.trigger</c> 的说明
    /// </summary>
    public const string TriggerJobDescription = "jobs.trigger.description";

    /// <summary>
    /// 操作 <c>jobs.validate-schedule</c> 的说明
    /// </summary>
    public const string ValidateScheduleDescription = "jobs.validate_schedule.description";

    /// <summary>
    /// 操作 <c>jobs.reschedule</c> 的说明
    /// </summary>
    public const string RescheduleJobDescription = "jobs.reschedule.description";

    /// <summary>
    /// 操作 <c>jobs.restore</c> 的说明
    /// </summary>
    public const string RestoreJobsDescription = "jobs.restore.description";

    /// <summary>
    /// 操作 <c>jobs.types</c> 的说明
    /// </summary>
    public const string ListJobTypesDescription = "jobs.types.description";

    /// <summary>
    /// 操作 <c>caches.namespaces</c> 的说明
    /// </summary>
    public const string ListCacheNamespacesDescription = "caches.namespaces.description";

    /// <summary>
    /// 操作 <c>caches.keys</c> 的说明
    /// </summary>
    public const string ListCacheKeysDescription = "caches.keys.description";

    /// <summary>
    /// 操作 <c>caches.inspect</c> 的说明
    /// </summary>
    public const string InspectCacheEntryDescription = "caches.inspect.description";

    /// <summary>
    /// 操作 <c>caches.update</c> 的说明
    /// </summary>
    public const string UpdateCacheEntryDescription = "caches.update.description";

    /// <summary>
    /// 操作 <c>caches.delete</c> 的说明
    /// </summary>
    public const string DeleteCacheEntriesDescription = "caches.delete.description";

    /// <summary>
    /// 操作 <c>caches.delete-by-prefix</c> 的说明
    /// </summary>
    public const string DeleteCacheByPrefixDescription = "caches.delete_by_prefix.description";

    /// <summary>
    /// 操作 <c>server.get</c> 的说明
    /// </summary>
    public const string GetServerInfoDescription = "server.get.description";

    /// <summary>
    /// 操作 <c>server.packages</c> 的说明
    /// </summary>
    public const string GetServerPackagesDescription = "server.packages.description";

    /// <summary>
    /// 操作 <c>jobs.create</c> 的说明
    /// </summary>
    public const string CreateJobDescription = "jobs.create.description";

    /// <summary>
    /// 操作 <c>jobs.delete</c> 的说明
    /// </summary>
    public const string DeleteJobsDescription = "jobs.delete.description";

    /// <summary>
    /// 同名作业已存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string JobExists = "maintenance.jobs.exists";

    /// <summary>
    /// 作业名不合规
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string JobNameInvalid = "maintenance.jobs.name_invalid";

    /// <summary>
    /// 作业参数不是 JSON 对象
    /// </summary>
    public const string JobDataInvalid = "maintenance.jobs.data_invalid";

    /// <summary>
    /// 操作 <c>job-runs.list</c> 的说明
    /// </summary>
    public const string ListJobRunsDescription = "job_runs.list.description";

    /// <summary>
    /// 操作 <c>versions.list</c> 的说明
    /// </summary>
    public const string ListVersionsDescription = "versions.list.description";

    /// <summary>
    /// 操作 <c>versions.get</c> 的说明
    /// </summary>
    public const string GetVersionDescription = "versions.get.description";

    /// <summary>
    /// 操作 <c>versions.plan</c> 的说明
    /// </summary>
    public const string PlanVersionDescription = "versions.plan.description";

    /// <summary>
    /// 操作 <c>versions.upgrade</c> 的说明
    /// </summary>
    public const string UpgradeVersionDescription = "versions.upgrade.description";

    /// <summary>
    /// 操作 <c>versions.release-lock</c> 的说明
    /// </summary>
    public const string ReleaseVersionLockDescription = "versions.release_lock.description";

    /// <summary>
    /// 操作 <c>migrations.list</c> 的说明
    /// </summary>
    public const string ListMigrationsDescription = "migrations.list.description";

    /// <summary>
    /// 操作 <c>migrations.get</c> 的说明
    /// </summary>
    public const string GetMigrationDescription = "migrations.get.description";

    /// <summary>
    /// 只能在平台一侧调用
    /// </summary>
    public const string PlatformOnly = "maintenance.platform_only";

    /// <summary>
    /// 筛选字段或运算符不支持
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>、<c>operator</c>
    /// </remarks>
    public const string FilterUnsupported = "maintenance.query.filter_unsupported";

    /// <summary>
    /// 排序字段不支持
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string SortUnsupported = "maintenance.query.sort_unsupported";

    /// <summary>
    /// 计划写得不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>expression</c>
    /// </remarks>
    public const string ScheduleInvalid = "maintenance.jobs.schedule_invalid";

    /// <summary>
    /// 作业类型没登记
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>、<c>type</c>
    /// </remarks>
    public const string JobTypeUnknown = "maintenance.jobs.type_unknown";

    /// <summary>
    /// 作业有多个触发器
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>、<c>count</c>
    /// </remarks>
    public const string JobTriggersMany = "maintenance.jobs.triggers_many";

    /// <summary>
    /// 不在开放的缓存命名空间里
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string CacheNamespaceDenied = "maintenance.caches.namespace_denied";

    /// <summary>
    /// 缓存命名空间只读
    /// </summary>
    /// <remarks>
    /// 参数 <c>prefix</c>
    /// </remarks>
    public const string CacheReadOnly = "maintenance.caches.read_only";

    /// <summary>
    /// 缓存项不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string CacheEntryNotFound = "maintenance.caches.not_found";

    /// <summary>
    /// 缓存项的值不是文本
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string CacheValueNotText = "maintenance.caches.not_text";

    /// <summary>
    /// 缓存存储不支持键管理
    /// </summary>
    public const string CacheInspectorUnavailable = "maintenance.caches.inspector_unavailable";

    /// <summary>
    /// 列缓存键的续页标记认不出
    /// </summary>
    public const string CacheContinuationInvalid = "maintenance.caches.continuation_invalid";

    /// <summary>
    /// 没有装运行信息
    /// </summary>
    public const string HostMonitorUnavailable = "maintenance.server.monitor_unavailable";

    /// <summary>
    /// 作业不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string JobNotFound = "maintenance.jobs.not_found";

    /// <summary>
    /// 代码登记的作业不能删除
    /// </summary>
    /// <remarks>
    /// 批量结果的逐项错误码 <c>MAINTENANCE_CONFLICT_004</c> 的文案
    /// </remarks>
    public const string JobFromCode = "maintenance.jobs.from_code";

    /// <summary>
    /// 版本台账或执行记录不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SchemaRecordNotFound = "maintenance.schema.not_found";

    /// <summary>
    /// 平台库不能在维护页里重试升级
    /// </summary>
    public const string PlatformUpgradeAtStartup = "maintenance.schema.platform_upgrade_at_startup";

    /// <summary>
    /// 升级锁不在指定的节点手里
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>、<c>node</c>
    /// </remarks>
    public const string SchemaLockNotHeld = "maintenance.schema.lock_not_held";

    /// <summary>
    /// HTTP 调用作业的参数不合规
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string HttpCallInvalid = "maintenance.http_call.invalid";

    /// <summary>
    /// HTTP 调用作业的密钥请求头解不开
    /// </summary>
    /// <remarks>
    /// 参数 <c>header</c>
    /// </remarks>
    public const string HttpCallSecretUnreadable = "maintenance.http_call.secret_unreadable";

    /// <summary>
    /// HTTP 调用作业的对方回了 2xx 以外的状态码
    /// </summary>
    /// <remarks>
    /// 参数 <c>status</c>
    /// </remarks>
    public const string HttpCallFailed = "maintenance.http_call.failed";

    /// <summary>
    /// HTTP 调用作业连不上对方
    /// </summary>
    /// <remarks>
    /// 参数 <c>host</c>、<c>reason</c>
    /// </remarks>
    public const string HttpCallUnreachable = "maintenance.http_call.unreachable";

    /// <summary>
    /// HTTP 调用作业在时限内没有响应
    /// </summary>
    /// <remarks>
    /// 参数 <c>seconds</c>
    /// </remarks>
    public const string HttpCallTimedOut = "maintenance.http_call.timed_out";

    /// <summary>
    /// 作业失败告警的参数写错
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string JobAlertSettingsInvalid = "maintenance.job_alert.invalid";

    /// <summary>
    /// 作业失败告警的标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>job</c>
    /// </remarks>
    public const string JobAlertTitle = "maintenance.job_alert.title";

    /// <summary>
    /// 作业失败告警的正文：运行失败
    /// </summary>
    /// <remarks>
    /// 参数 <c>job</c>、<c>attempt</c>、<c>reason</c>
    /// </remarks>
    public const string JobAlertFailed = "maintenance.job_alert.failed";

    /// <summary>
    /// 作业失败告警的正文：运行随节点失联
    /// </summary>
    /// <remarks>
    /// 参数 <c>job</c>、<c>node</c>
    /// </remarks>
    public const string JobAlertLost = "maintenance.job_alert.lost";

    /// <summary>
    /// 作业类型 <c>http-call</c> 的名称
    /// </summary>
    public const string HttpCallJobTypeTitle = "job_types.http_call.title";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(MaintenanceMessages)));

    /// <summary>
    /// 本包的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
