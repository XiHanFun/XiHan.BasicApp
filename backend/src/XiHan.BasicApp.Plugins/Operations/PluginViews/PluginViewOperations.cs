// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.BasicApp.Plugins.Infrastructure;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Http;
using XiHan.Framework.Security.Abstractions.Permissions;
using SecurityPolicies = XiHan.BasicApp.Contracts.Security.Policies;

namespace XiHan.BasicApp.Plugins.Operations.PluginViews;

/// <summary>
/// 列出调用方能打开的插件页面
/// </summary>
/// <remarks>
/// 方案 6.1：前端运行期据此把插件页面交给插件视图加载器、按操作 ID 找到要调的路由。只看本节点加载成功的插件；页面要的权限码按调用方当前的有效权限判定（含作用侧与套餐收窄），
/// 审批业务的单据组件不按权限（能看审批详情的人才会打开它，详情自己判定），既没有可见页面也没有单据组件的插件不列出
/// 操作路由与宿主发布的一致（显式覆盖与前缀都算上），只列发布到 HTTP 的；前端文案取调用方的区域，缺的键按 en-US 补上
/// </remarks>
/// <param name="catalog">已加载插件的运行期贡献</param>
/// <param name="registry">操作登记表</param>
/// <param name="http">HTTP 协议选项</param>
/// <param name="permissions">权限判定</param>
/// <param name="localization">本地化选项：协商调用方的区域</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Policy = SecurityPolicies.Authenticated)]
public sealed class ListPluginViews(PluginRuntimeCatalog catalog, OperationRegistry registry, HttpProtocolOptions http, IPermissionChecker permissions, LocalizationOptions localization) : IOperation<PluginViewsRequest, PluginViewsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "plugin-views.list";

    /// <inheritdoc />
    public async ValueTask<Result<PluginViewsResponse>> HandleAsync(PluginViewsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var security = context.GetSecurity();
        var locale = localization.Resolve(context);
        var plugins = new List<PluginViewResponse>();
        foreach (var plugin in catalog.Loaded)
        {
            // 页面要权限码的，按调用方此刻的有效权限判定，没有就不列；判定本身失败整个请求失败
            var pages = new List<PluginViewPageResponse>();
            foreach (var page in plugin.Pages.OrderBy(static p => p.Order).ThenBy(static p => p.Code, StringComparer.Ordinal))
            {
                if (page.Permission is { } code)
                {
                    var allowed = await permissions.HasPermissionAsync(security, code, context.CancellationToken).ConfigureAwait(false);
                    if (!allowed.TryGetValue(out var granted))
                    {
                        return allowed.Error!;
                    }

                    if (!granted)
                    {
                        continue;
                    }
                }

                pages.Add(new PluginViewPageResponse(page.Code, page.Route, page.Component, page.TitleKey, page.Icon, page.Order, page.Permission, page.ViewKind, page.ViewJson, page.Script is { } script ? PluginWeb.UrlOf(plugin, script) : null));
            }

            // 审批的单据组件不按权限筛：能看审批详情的人才会打开它，详情自己判定
            var forms = plugin.Businesses
                .OrderBy(static b => b.Extension.Code, StringComparer.Ordinal)
                .Select(b => new PluginViewFormResponse(b.Extension.Code, b.FormComponent, PluginWeb.UrlOf(plugin, b.Extension.Form)))
                .ToList();
            // 既没有可见页面也没有单据组件，前端用不上这个插件
            if (pages.Count == 0 && forms.Count == 0)
            {
                continue;
            }

            // 页面要调的操作：这个插件登记的、发布到 HTTP 的，路由与宿主实际发布的一致
            var operations = registry.All()
                .Where(d => string.Equals(d.OwnerId, plugin.ManifestId, StringComparison.Ordinal) && d.Contract.Expose.HasFlag(Expose.Http))
                .OrderBy(static d => d.Id, StringComparer.Ordinal)
                .Select(d =>
                {
                    var route = http.RouteFor(d);
                    return new PluginViewOperationResponse(d.Id, route.Method, route.Template, d.Contract.Permission);
                })
                .ToList();
            plugins.Add(new PluginViewResponse(plugin.Name, plugin.ManifestId, plugin.Version, plugin.PluginApi, pages, operations, forms, TextsFor(plugin, locale)));
        }

        return new PluginViewsResponse(plugins);
    }

    /// <summary>
    /// 一个区域的前端文案：en-US 打底，再盖上这个区域有的键
    /// </summary>
    /// <param name="plugin">已加载的插件</param>
    /// <param name="locale">调用方的区域</param>
    /// <returns>点号连接的键到文本</returns>
    private static Dictionary<string, string> TextsFor(LoadedPlugin plugin, string locale)
    {
        var texts = new Dictionary<string, string>(plugin.Texts.GetValueOrDefault(PluginInspector.SourceLocale) ?? new Dictionary<string, string>(), StringComparer.Ordinal);
        // 调用方就是 en-US，或者插件没有这个区域时，用打底的那份
        if (locale != PluginInspector.SourceLocale && plugin.Texts.TryGetValue(locale, out var localized))
        {
            foreach (var (key, text) in localized)
            {
                texts[key] = text;
            }
        }

        return texts;
    }
}
