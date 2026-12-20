// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Runtime;

/// <summary>
/// 运行时基座的错误码
/// </summary>
/// <remarks>
/// 格式 <c>RUNTIME_&lt;KIND&gt;_&lt;NNN&gt;</c>
/// </remarks>
public static class RuntimeErrors
{
    /// <summary>
    /// 数据库绑定 <c>XiHan:Bindings:db</c> 缺失或为空：数据库是启动硬要求
    /// </summary>
    public const string DatabaseBindingMissing = "RUNTIME_VALIDATION_001";

    /// <summary>
    /// 数据库绑定的 <c>provider</c> 属性不是支持的库类型
    /// </summary>
    public const string DatabaseProviderUnsupported = "RUNTIME_VALIDATION_002";

    /// <summary>
    /// 结构升级的脚本目录不对
    /// </summary>
    /// <remarks>
    /// 子目录名不是版本号、脚本没放进库类型目录，或库类型目录名不认识；目录不存在等于没有脚本
    /// </remarks>
    public const string SchemaScriptsInvalid = "RUNTIME_VALIDATION_003";

    /// <summary>
    /// 库的结构版本比应用带的脚本新
    /// </summary>
    public const string SchemaNewerThanApp = "RUNTIME_VALIDATION_004";

    /// <summary>
    /// 结构升级失败
    /// </summary>
    public const string SchemaUpgradeFailed = "RUNTIME_UNAVAILABLE_001";

    /// <summary>
    /// 等别的节点升级超时
    /// </summary>
    public const string SchemaUpgradeLocked = "RUNTIME_UNAVAILABLE_002";

    /// <summary>
    /// 维护模式：别的节点正在升级共享的库
    /// </summary>
    public const string MaintenanceMode = "RUNTIME_UNAVAILABLE_003";

    /// <summary>
    /// 租户连接串解不开
    /// </summary>
    /// <remarks>
    /// 密钥换了或密文被改过；不降级为共库
    /// </remarks>
    public const string ShardSecretUnreadable = "RUNTIME_UNAVAILABLE_004";

    /// <summary>
    /// 租户没有自己的库（没有配置分片连接）
    /// </summary>
    public const string TenantShardMissing = "RUNTIME_VALIDATION_005";

    /// <summary>
    /// 初始化或读取租户独立库失败
    /// </summary>
    public const string TenantDatabaseFailed = "RUNTIME_UNAVAILABLE_005";

    /// <summary>
    /// 后台逐侧遍历有一处没有处理成功
    /// </summary>
    public const string SweepIncomplete = "RUNTIME_UNAVAILABLE_006";

    /// <summary>
    /// 租户的独立库没有升级到当前结构版本，暂时不可用
    /// </summary>
    public const string TenantSchemaUnavailable = "RUNTIME_UNAVAILABLE_007";

    /// <summary>
    /// 租户配了独立库，还没有初始化就绪，暂时不可用
    /// </summary>
    public const string TenantDatabaseNotReady = "RUNTIME_UNAVAILABLE_008";

    /// <summary>
    /// 只读演示环境不能修改数据
    /// </summary>
    public const string DemoReadOnly = "RUNTIME_DENIED_001";
}
