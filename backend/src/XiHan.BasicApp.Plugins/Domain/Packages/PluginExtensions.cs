// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Workbench;

namespace XiHan.BasicApp.Plugins.Domain.Packages;

/// <summary>
/// 插件能接进的扩展点
/// </summary>
/// <remarks>
/// 旁挂清单 <c>extends</c> 的每一项按 <c>point</c> 分；还没开放的扩展点安装时即拒
/// </remarks>
public static class PluginExtensionPoints
{
    /// <summary>
    /// 工作台小组件：插件的一个操作给工作台小组件取数
    /// </summary>
    public const string WorkbenchWidget = "workbench.widget";

    /// <summary>
    /// 已开放的扩展点
    /// </summary>
    public static IReadOnlyList<string> Supported { get; } = [WorkbenchWidget];

    /// <summary>
    /// 一项扩展的扩展点
    /// </summary>
    /// <remarks>
    /// 不是对象或没写 <c>point</c> 为空串
    /// </remarks>
    /// <param name="extension">旁挂清单 <c>extends</c> 里的一项</param>
    public static string PointOf(JsonElement extension)
        => extension.ValueKind == JsonValueKind.Object && extension.TryGetProperty("point", out var point) && point.ValueKind == JsonValueKind.String
            ? point.GetString() ?? string.Empty
            : string.Empty;

    /// <summary>
    /// 旁挂清单里的工作台小组件
    /// </summary>
    /// <remarks>
    /// 安装时核对过；这里读不出说明旁挂清单被改过
    /// </remarks>
    /// <param name="descriptor">旁挂清单</param>
    public static IReadOnlyList<PluginWidgetExtension> WidgetsOf(PluginDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return [.. descriptor.Extends
            .Where(static e => PointOf(e) == WorkbenchWidget)
            .Select(static e => e.Deserialize(PluginsJsonContext.Default.PluginWidgetExtension) ?? throw new InvalidOperationException("A workbench widget extension is empty."))];
    }
}

/// <summary>
/// 插件贡献的工作台小组件
/// </summary>
/// <remarks>
/// 取数操作是插件自己的、按调用方的租户只读地返回数据；请求是 <c>{ "days", "offset" }</c>（区间天数、查看者相对 UTC 的分钟数），
/// 应答与内置小组件同一形状（<see cref="WorkbenchWidgetData"/>）。看它要的权限码取操作要的权限码，标题与说明取插件握手的消息目录
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PluginWidgetExtension
{
    /// <summary>
    /// 扩展点：<see cref="PluginExtensionPoints.WorkbenchWidget"/>
    /// </summary>
    public string Point { get; set; } = string.Empty;

    /// <summary>
    /// 小组件的键：<c>&lt;短名&gt;.&lt;名&gt;</c>，也是看板布局里存的键
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 取数的操作：本插件的操作 ID
    /// </summary>
    public string Operation { get; set; } = string.Empty;

    /// <summary>
    /// 取数形态
    /// </summary>
    public WorkbenchWidgetKind Kind { get; set; }

    /// <summary>
    /// 标题的消息键（插件握手的消息目录里要有 en-US）
    /// </summary>
    public string TitleKey { get; set; } = string.Empty;

    /// <summary>
    /// 添加面板里说明的消息键
    /// </summary>
    /// <remarks>
    /// 为空即没有说明
    /// </remarks>
    public string? DescriptionKey { get; set; }

    /// <summary>
    /// 图标（iconify 名）
    /// </summary>
    /// <remarks>
    /// 为空用形态的缺省图标
    /// </remarks>
    public string? Icon { get; set; }

    /// <summary>
    /// 缺省宽度（12 栅格，1 到 12）
    /// </summary>
    public int Span { get; set; } = 4;
}
