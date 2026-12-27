// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Runtime;

/// <summary>
/// 运行时的消息目录
/// </summary>
/// <remarks>
/// 各区域文案在 <c>Localization/&lt;区域&gt;.json</c>；除下面的消息外是权限显示名（约定键 <c>permissions.&lt;权限码&gt;.name</c>）
/// </remarks>
public static class RuntimeMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.runtime";

    /// <summary>
    /// 只读演示环境不能修改数据
    /// </summary>
    public const string DemoReadOnly = "runtime.demo.read_only";

    /// <summary>
    /// 后台逐侧遍历有一处没有处理成功
    /// </summary>
    public const string SweepIncomplete = "runtime.sweep.incomplete";

    /// <summary>
    /// 没有处理成功的一处：哪一侧、什么原因
    /// </summary>
    public const string SweepFailure = "runtime.sweep.failure";

    /// <summary>
    /// 没有逐处写出来的还有多少处
    /// </summary>
    public const string SweepMore = "runtime.sweep.more";

    /// <summary>
    /// 平台一侧的叫法
    /// </summary>
    public const string SweepPlatform = "runtime.sweep.platform";

    /// <summary>
    /// 租户的独立库没有升级到当前结构版本
    /// </summary>
    public const string TenantSchemaUnavailable = "runtime.schema.tenant_unavailable";

    /// <summary>
    /// 租户配了独立库，还没有初始化就绪
    /// </summary>
    public const string TenantDatabaseNotReady = "runtime.schema.tenant_not_ready";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(RuntimeMessages)));

    /// <summary>
    /// 运行时的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
