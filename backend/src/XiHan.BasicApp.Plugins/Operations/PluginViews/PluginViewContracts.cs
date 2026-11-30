// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Plugins.Operations.PluginViews;

/// <summary>
/// 列出插件页面的请求
/// </summary>
/// <remarks>
/// 没有参数：按调用方的身份与本节点加载的插件给出
/// </remarks>
public sealed record PluginViewsRequest;

/// <summary>
/// 调用方能打开的插件页面
/// </summary>
/// <param name="Plugins">有可见页面或审批单据组件的已加载插件，按短名</param>
public sealed record PluginViewsResponse(IReadOnlyList<PluginViewResponse> Plugins);

/// <summary>
/// 一个已加载插件的页面与操作路由
/// </summary>
/// <param name="Name">短名</param>
/// <param name="ManifestId">清单 ID</param>
/// <param name="Version">本节点加载的版本</param>
/// <param name="PluginApi">插件接口大版本：与前端运行时的大版本不一致时，脚本页面显示错误态、不加载脚本</param>
/// <param name="Pages">调用方能打开的页面，按次序与页面码</param>
/// <param name="Operations">插件发布到 HTTP 的操作，按操作 ID</param>
/// <param name="Forms">插件审批业务的单据组件，按业务码</param>
/// <param name="Texts">调用方区域的前端文案，键是点号连接的路径；缺的键按 en-US 补上</param>
public sealed record PluginViewResponse(
    string Name,
    string ManifestId,
    string Version,
    string PluginApi,
    IReadOnlyList<PluginViewPageResponse> Pages,
    IReadOnlyList<PluginViewOperationResponse> Operations,
    IReadOnlyList<PluginViewFormResponse> Forms,
    IReadOnlyDictionary<string, string> Texts);

/// <summary>
/// 插件的一个页面
/// </summary>
/// <param name="Code">页面码</param>
/// <param name="Route">路由</param>
/// <param name="Component">组件路径，与菜单节点上的一致</param>
/// <param name="TitleKey">标题的前端文案键</param>
/// <param name="Icon">图标</param>
/// <param name="Order">次序</param>
/// <param name="Permission">打开页面要的权限码；为空即登录可见</param>
/// <param name="ViewKind">视图种类：声明式页面 <c>schema</c> 或脚本页面 <c>script</c></param>
/// <param name="ViewJson">声明式页面的视图描述 JSON 原文；脚本页面为空</param>
/// <param name="Script">脚本页面的模块地址（含前缀，如 <c>/api/plugins/crm/1.0.0/web/board.js</c>）；声明式页面为空</param>
public sealed record PluginViewPageResponse(
    string Code,
    string Route,
    string Component,
    string TitleKey,
    string? Icon,
    int Order,
    string? Permission,
    string ViewKind,
    string? ViewJson,
    string? Script);

/// <summary>
/// 插件一个审批业务的单据组件
/// </summary>
/// <param name="Code">业务码</param>
/// <param name="Component">组件路径，与审批详情里业务的单据组件一致</param>
/// <param name="Script">单据组件的模块地址（含前缀，如 <c>/api/plugins/crm/1.0.0/web/discount-approval.js</c>）</param>
public sealed record PluginViewFormResponse(string Code, string Component, string Script);

/// <summary>
/// 插件一个操作的 HTTP 路由
/// </summary>
/// <param name="Id">操作 ID</param>
/// <param name="Method">HTTP 方法</param>
/// <param name="Path">路由模板（含前缀，如 <c>/api/crm-customers/{id}</c>）</param>
/// <param name="Permission">操作要的权限码；为空即没有权限要求</param>
public sealed record PluginViewOperationResponse(string Id, string Method, string Path, string? Permission);
