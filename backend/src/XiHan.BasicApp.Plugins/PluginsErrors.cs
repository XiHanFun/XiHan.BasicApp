// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Plugins;

/// <summary>
/// 插件模块的错误码
/// </summary>
/// <remarks>
/// 与框架插件宿主的错误码同一个前缀 <c>PLUGINS_</c>：框架占 001 段，BasicApp 自己的各类从 101 起编，前端按码就分得清是谁报的
/// 框架的失败（清单读不出的 <c>KERNEL_VALIDATION_*</c>、加载时的 <c>PLUGINS_*_001</c> 段）原样返回，不另起码
/// </remarks>
public static class PluginsErrors
{
    /// <summary>
    /// 插件不存在
    /// </summary>
    public const string PluginNotFound = "PLUGINS_NOTFOUND_101";

    /// <summary>
    /// 插件没有这个版本
    /// </summary>
    public const string VersionNotFound = "PLUGINS_NOTFOUND_102";

    /// <summary>
    /// 插件的前端文件不存在
    /// </summary>
    /// <remarks>
    /// 插件没加载、版本不是当前加载的、没有脚本页面，或者 <c>web/</c> 下没有这个文件，都按不存在
    /// </remarks>
    public const string WebFileNotFound = "PLUGINS_NOTFOUND_103";

    /// <summary>
    /// 本节点没有这个插件小组件
    /// </summary>
    public const string WidgetNotFound = "PLUGINS_NOTFOUND_104";

    /// <summary>
    /// 插件包读不出、过大或结构不对
    /// </summary>
    public const string PackageInvalid = "PLUGINS_VALIDATION_101";

    /// <summary>
    /// 旁挂清单读不出或不合规则
    /// </summary>
    public const string DescriptorInvalid = "PLUGINS_VALIDATION_102";

    /// <summary>
    /// 框架清单的种类、隔离级别或贡献不被接受
    /// </summary>
    public const string ManifestRejected = "PLUGINS_VALIDATION_103";

    /// <summary>
    /// 短名不合文法或是保留名
    /// </summary>
    public const string NameInvalid = "PLUGINS_VALIDATION_104";

    /// <summary>
    /// 贡献的操作、权限码、页面或回调不合命名规则
    /// </summary>
    public const string ContributionInvalid = "PLUGINS_VALIDATION_105";

    /// <summary>
    /// 授予里有不认得的项
    /// </summary>
    public const string GrantInvalid = "PLUGINS_VALIDATION_106";

    /// <summary>
    /// 列表不支持该筛选或排序
    /// </summary>
    public const string QueryUnsupported = "PLUGINS_VALIDATION_107";

    /// <summary>
    /// 加载后插件的消息目录缺少分组或资源标签的显示名
    /// </summary>
    public const string CatalogIncomplete = "PLUGINS_VALIDATION_108";

    /// <summary>
    /// 签名文件读不出或签名与包内容不符
    /// </summary>
    public const string SignatureInvalid = "PLUGINS_VALIDATION_109";

    /// <summary>
    /// 升级用的包是另一个插件
    /// </summary>
    public const string UpgradeMismatch = "PLUGINS_VALIDATION_110";

    /// <summary>
    /// 旁挂清单 <c>extends</c> 的一项不合它所在扩展点的规则
    /// </summary>
    public const string ExtensionInvalid = "PLUGINS_VALIDATION_111";

    /// <summary>
    /// 插件的打印数据源定义不合打印数据源的规则
    /// </summary>
    public const string PrintDataSourceInvalid = "PLUGINS_VALIDATION_112";

    /// <summary>
    /// 审批业务的回调操作对外发布了或要了权限码
    /// </summary>
    /// <remarks>
    /// 回调操作只给宿主以调用方的凭据嵌套调用，加载之后核对
    /// </remarks>
    public const string ApprovalOperationPublished = "PLUGINS_VALIDATION_113";

    /// <summary>
    /// 握手里订阅了没批准的公开事件，或者不是竞争方式
    /// </summary>
    /// <remarks>
    /// 订阅来自握手，安装时看不到，加载之后核对
    /// </remarks>
    public const string SubscriptionNotApproved = "PLUGINS_VALIDATION_114";

    /// <summary>
    /// 清单 ID 或短名已经安装过
    /// </summary>
    public const string AlreadyInstalled = "PLUGINS_CONFLICT_101";

    /// <summary>
    /// 贡献的操作或权限码与已登记的重复
    /// </summary>
    public const string ContributionConflict = "PLUGINS_CONFLICT_102";

    /// <summary>
    /// 升级用的版本不比当前版本新
    /// </summary>
    public const string VersionNotNewer = "PLUGINS_CONFLICT_103";

    /// <summary>
    /// 升级用的版本以前上传过
    /// </summary>
    public const string VersionUploaded = "PLUGINS_CONFLICT_104";

    /// <summary>
    /// 要换回的版本已经是当前版本
    /// </summary>
    public const string VersionCurrent = "PLUGINS_CONFLICT_105";

    /// <summary>
    /// 插件申请的授予没有全部批准
    /// </summary>
    public const string GrantsMissing = "PLUGINS_DENIED_101";

    /// <summary>
    /// 插件包没有签名，且不放行没有签名的包
    /// </summary>
    public const string PackageUnsigned = "PLUGINS_DENIED_102";

    /// <summary>
    /// 签名的公钥不在受信任的发布者里，且不放行
    /// </summary>
    public const string PublisherUntrusted = "PLUGINS_DENIED_103";

    /// <summary>
    /// 带脚本页面的插件没有受信任的签名
    /// </summary>
    /// <remarks>
    /// 放行没有签名的包时也一样：脚本页面一律要求已签名、发布者受信任
    /// </remarks>
    public const string ScriptUntrusted = "PLUGINS_DENIED_104";

    /// <summary>
    /// 审批业务不是调用方插件贡献的
    /// </summary>
    public const string ApprovalNotOwned = "PLUGINS_DENIED_105";

    /// <summary>
    /// 宿主没有装这个隔离级别的插件宿主
    /// </summary>
    public const string IsolationUnavailable = "PLUGINS_UNAVAILABLE_101";

    /// <summary>
    /// 版本的包文件不在了或与安装时的散列不一致
    /// </summary>
    public const string PackageUnavailable = "PLUGINS_UNAVAILABLE_102";

    /// <summary>
    /// 插件小组件的取数应答读不出
    /// </summary>
    /// <remarks>
    /// 应答要与内置小组件同一形状（<c>WorkbenchWidgetData</c>）
    /// </remarks>
    public const string WidgetUnreadable = "PLUGINS_UNAVAILABLE_103";

    /// <summary>
    /// 插件小组件取数要以调用方的身份调插件的操作，这次调用没有带凭据
    /// </summary>
    public const string WidgetCredentialMissing = "PLUGINS_UNAVAILABLE_104";

    /// <summary>
    /// 宿主没有开审批（工作流模块关着）
    /// </summary>
    public const string ApprovalUnavailable = "PLUGINS_UNAVAILABLE_105";

    /// <summary>
    /// 插件交回的单据数据不是 JSON 对象
    /// </summary>
    public const string ApprovalDataUnreadable = "PLUGINS_UNAVAILABLE_106";

    /// <summary>
    /// 包解不到本机的解包目录
    /// </summary>
    /// <remarks>
    /// 目录建不出、没有写权限或磁盘满了；具体原因在日志里
    /// </remarks>
    public const string CacheUnwritable = "PLUGINS_UNAVAILABLE_107";
}
