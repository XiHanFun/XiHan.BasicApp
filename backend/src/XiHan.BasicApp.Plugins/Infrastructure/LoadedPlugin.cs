// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Printing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Plugins.Domain.Packages;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 一个已加载插件交给宿主的运行期贡献
/// </summary>
/// <param name="ManifestId">清单 ID（也是插件主体的 ID）</param>
/// <param name="Name">短名（权限码与页面码的首段）</param>
/// <param name="Version">加载的版本</param>
/// <param name="PluginApi">旁挂清单的插件接口大版本：脚本页面要与前端运行时的大版本一致</param>
/// <param name="Permissions">插件贡献的权限描述（作用侧与审计取自旁挂清单）</param>
/// <param name="Pages">插件的页面，带视图描述</param>
/// <param name="Widgets">插件贡献的工作台小组件</param>
/// <param name="PrintDataSources">插件贡献的打印数据源</param>
/// <param name="Businesses">插件贡献的审批业务</param>
/// <param name="Texts">插件的前端文案：按区域，键是点号连接的路径</param>
/// <param name="Callbacks">平台批准的回调权限码：插件主体持有的宿主权限码</param>
/// <param name="UnrestrictedData">平台批准了 <c>data-scope:all</c>：插件主体不受数据范围限制</param>
/// <param name="WebRoot">脚本页面、审批单据组件与它们的前端资源所在的本地目录（解开的包里的 <c>web/</c>）；没有脚本为空，前端资源端点只读这里</param>
public sealed record LoadedPlugin(
    string ManifestId,
    string Name,
    string Version,
    string PluginApi,
    IReadOnlyList<PermissionDescriptor> Permissions,
    IReadOnlyList<LoadedPluginPage> Pages,
    IReadOnlyList<PluginWidgetExtension> Widgets,
    IReadOnlyList<PrintDataSourceDefinition> PrintDataSources,
    IReadOnlyList<LoadedPluginBusiness> Businesses,
    IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Texts,
    IReadOnlyList<string> Callbacks,
    bool UnrestrictedData,
    string? WebRoot);
