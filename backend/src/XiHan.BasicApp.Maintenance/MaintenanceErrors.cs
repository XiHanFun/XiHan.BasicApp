// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Maintenance;

/// <summary>
/// 运维包的错误码
/// </summary>
public static class MaintenanceErrors
{
    /// <summary>
    /// 只能在平台一侧调用
    /// </summary>
    public const string PlatformOnly = "MAINTENANCE_DENIED_001";

    /// <summary>
    /// 查询的筛选或排序字段不支持
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>，筛选时另有 <c>operator</c>
    /// </remarks>
    public const string QueryUnsupported = "MAINTENANCE_VALIDATION_001";

    /// <summary>
    /// 计划写得不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>expression</c>
    /// </remarks>
    public const string ScheduleInvalid = "MAINTENANCE_VALIDATION_002";

    /// <summary>
    /// 作业不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string JobNotFound = "MAINTENANCE_NOTFOUND_001";

    /// <summary>
    /// 版本台账或执行记录不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SchemaRecordNotFound = "MAINTENANCE_NOTFOUND_002";

    /// <summary>
    /// 作业的类型不在作业类型登记里，不能改计划
    /// </summary>
    public const string JobTypeUnknown = "MAINTENANCE_CONFLICT_001";

    /// <summary>
    /// 作业有多个触发器，不能整体改计划
    /// </summary>
    public const string JobTriggersMany = "MAINTENANCE_CONFLICT_002";

    /// <summary>
    /// 键或前缀不在开放的缓存命名空间里
    /// </summary>
    public const string CacheNamespaceDenied = "MAINTENANCE_DENIED_002";

    /// <summary>
    /// 缓存命名空间只读，不能改写
    /// </summary>
    public const string CacheReadOnly = "MAINTENANCE_DENIED_003";

    /// <summary>
    /// 缓存项不存在
    /// </summary>
    public const string CacheEntryNotFound = "MAINTENANCE_NOTFOUND_003";

    /// <summary>
    /// 缓存项的值不是文本，不能改写
    /// </summary>
    public const string CacheValueNotText = "MAINTENANCE_VALIDATION_003";

    /// <summary>
    /// 缓存存储不支持键管理
    /// </summary>
    public const string CacheInspectorUnavailable = "MAINTENANCE_UNAVAILABLE_001";

    /// <summary>
    /// 没有装运行信息（IHostMonitor）
    /// </summary>
    public const string HostMonitorUnavailable = "MAINTENANCE_UNAVAILABLE_002";

    /// <summary>
    /// 同名作业已存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string JobExists = "MAINTENANCE_CONFLICT_003";

    /// <summary>
    /// 代码登记的作业不能删除
    /// </summary>
    /// <remarks>
    /// 运行时改过计划的也算代码登记，可用 <c>jobs.restore</c> 改回代码定义
    /// </remarks>
    public const string JobFromCode = "MAINTENANCE_CONFLICT_004";

    /// <summary>
    /// 作业名不合规
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string JobNameInvalid = "MAINTENANCE_VALIDATION_004";

    /// <summary>
    /// 作业参数不是 JSON 对象
    /// </summary>
    public const string JobDataInvalid = "MAINTENANCE_VALIDATION_005";

    /// <summary>
    /// 列缓存键的续页标记认不出
    /// </summary>
    /// <remarks>
    /// 标记里带着所在的层（对象缓存或字节存储），不是上一页给的、或那一层已不支持键管理时即此码
    /// </remarks>
    public const string CacheContinuationInvalid = "MAINTENANCE_VALIDATION_006";

    /// <summary>
    /// 平台库不能在维护页里重试升级
    /// </summary>
    /// <remarks>
    /// 平台库在节点启动时升级（或由 <c>schema upgrade</c>），实体在用的时候改平台库的结构不安全
    /// </remarks>
    public const string PlatformUpgradeAtStartup = "MAINTENANCE_VALIDATION_007";

    /// <summary>
    /// 升级锁不在指定的节点手里
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>（库名）、<c>node</c>：锁已释放，或已换了节点持有
    /// </remarks>
    public const string SchemaLockNotHeld = "MAINTENANCE_CONFLICT_005";

    /// <summary>
    /// HTTP 调用作业的参数不合规
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>：不合规的那一项（<c>url</c>、<c>method</c>、<c>headers</c>、<c>secretHeaders</c>、<c>body</c>、<c>timeoutSeconds</c>）
    /// </remarks>
    public const string HttpCallInvalid = "MAINTENANCE_VALIDATION_008";

    /// <summary>
    /// 作业失败告警的参数写错
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string JobAlertSettingsInvalid = "MAINTENANCE_VALIDATION_009";

    /// <summary>
    /// HTTP 调用作业的密钥请求头解不开
    /// </summary>
    /// <remarks>
    /// 参数 <c>header</c>：密钥环换过或密文被改动，要重新登记作业
    /// </remarks>
    public const string HttpCallSecretUnreadable = "MAINTENANCE_UNAVAILABLE_003";

    /// <summary>
    /// HTTP 调用作业的对方回了 2xx 以外的状态码
    /// </summary>
    /// <remarks>
    /// 参数 <c>status</c>
    /// </remarks>
    public const string HttpCallFailed = "MAINTENANCE_UNAVAILABLE_004";

    /// <summary>
    /// HTTP 调用作业连不上对方
    /// </summary>
    /// <remarks>
    /// 参数 <c>host</c>、<c>reason</c>；出站地址策略拒绝的地址也在这里
    /// </remarks>
    public const string HttpCallUnreachable = "MAINTENANCE_UNAVAILABLE_005";

    /// <summary>
    /// HTTP 调用作业在时限内没有响应
    /// </summary>
    /// <remarks>
    /// 参数 <c>seconds</c>
    /// </remarks>
    public const string HttpCallTimedOut = "MAINTENANCE_UNAVAILABLE_006";
}
