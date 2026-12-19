// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Printing;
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
    /// 打印数据源：插件包里的一份字段契约与样例，打印模板可以绑定它
    /// </summary>
    public const string PrintingDataSource = "printing.data-source";

    /// <summary>
    /// 打印数据源的定义文件在包里的目录
    /// </summary>
    public const string PrintsDirectory = "prints/";

    /// <summary>
    /// 审批业务：插件的一类单据走宿主的审批流，回调插件的操作取单据与回写结论
    /// </summary>
    public const string WorkflowBusiness = "workflow.business";

    /// <summary>
    /// 审批业务的缺省定义在包里的目录
    /// </summary>
    public const string WorkflowsDirectory = "workflows/";

    /// <summary>
    /// 已开放的扩展点
    /// </summary>
    public static IReadOnlyList<string> Supported { get; } = [WorkbenchWidget, PrintingDataSource, WorkflowBusiness];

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

    /// <summary>
    /// 旁挂清单里的打印数据源
    /// </summary>
    /// <remarks>
    /// 安装时核对过；这里读不出说明旁挂清单被改过
    /// </remarks>
    /// <param name="descriptor">旁挂清单</param>
    public static IReadOnlyList<PluginPrintExtension> PrintsOf(PluginDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return [.. descriptor.Extends
            .Where(static e => PointOf(e) == PrintingDataSource)
            .Select(static e => e.Deserialize(PluginsJsonContext.Default.PluginPrintExtension) ?? throw new InvalidOperationException("A print data source extension is empty."))];
    }

    /// <summary>
    /// 旁挂清单里的审批业务
    /// </summary>
    /// <remarks>
    /// 安装时核对过；这里读不出说明旁挂清单被改过
    /// </remarks>
    /// <param name="descriptor">旁挂清单</param>
    public static IReadOnlyList<PluginBusinessExtension> BusinessesOf(PluginDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        return [.. descriptor.Extends
            .Where(static e => PointOf(e) == WorkflowBusiness)
            .Select(static e => e.Deserialize(PluginsJsonContext.Default.PluginBusinessExtension) ?? throw new InvalidOperationException("A workflow business extension is empty."))];
    }

    /// <summary>
    /// 审批业务的单据组件路径
    /// </summary>
    /// <remarks>
    /// <c>plugins/&lt;短名&gt;/approvals/&lt;业务码去掉短名&gt;/index</c>：比插件页面多一段，两者不会重名；前端的插件视图来源按它找到单据的脚本模块
    /// </remarks>
    /// <param name="name">短名</param>
    /// <param name="code">业务码 <c>&lt;短名&gt;.&lt;名&gt;</c></param>
    public static string FormComponentOf(string name, string code)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        return $"plugins/{name}/approvals/{code[(name.Length + 1)..]}/index";
    }

    /// <summary>
    /// 扩展引用的包内文件
    /// </summary>
    /// <remarks>
    /// 读包时按它读入文本（打印数据源的定义与审批业务的缺省定义）；还没核对过，写错的项跳过，由安装核对报错
    /// </remarks>
    /// <param name="descriptor">旁挂清单</param>
    /// <returns>包内路径；包里有没有这个文件还不知道</returns>
    public static IEnumerable<string> FilesOf(PluginDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        foreach (var extension in descriptor.Extends)
        {
            // 引用包内文件的成员名随扩展点而定，工作台小组件不引用文件
            var member = PointOf(extension) switch
            {
                PrintingDataSource => "file",
                WorkflowBusiness => "definition",
                _ => null,
            };
            // 没写、不是文本或是空串的都跳过
            if (member is not null && extension.TryGetProperty(member, out var file) && file.ValueKind == JsonValueKind.String && file.GetString() is { Length: > 0 } path)
            {
                yield return path;
            }
        }
    }

    /// <summary>
    /// 把插件的数据源定义文件转成打印数据源
    /// </summary>
    /// <param name="code">数据源编码</param>
    /// <param name="file">定义文件</param>
    public static PrintDataSourceDefinition ToDefinition(string code, PluginPrintDataSourceFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return new PrintDataSourceDefinition(
            code,
            file.Name,
            [.. file.Fields.Select(static f => new PrintDataSourceField(
                f.Key,
                f.Label,
                f.Kind,
                f.Columns?.Select(static c => new PrintDataSourceTableColumn(c.Field, c.Title, c.Width, c.InputType, c.Placeholder)).ToList(),
                f.InputType,
                f.Placeholder))],
            file.Sample.ValueKind == JsonValueKind.Undefined ? string.Empty : file.Sample.GetRawText());
    }

    /// <summary>
    /// 读一份数据源定义文件
    /// </summary>
    /// <param name="json">文件原文</param>
    /// <exception cref="JsonException">读不出或有未知成员</exception>
    public static PluginPrintDataSourceFile ReadPrintFile(string json)
        => JsonSerializer.Deserialize(json, PluginsJsonContext.Default.PluginPrintDataSourceFile) ?? throw new JsonException("The print data source file is empty.");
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

/// <summary>
/// 插件贡献的打印数据源
/// </summary>
/// <remarks>
/// 字段契约与样例在包里的定义文件，打印模板可以绑定它；数据由打印的一方（如插件的脚本页面）交给打印服务
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PluginPrintExtension
{
    /// <summary>
    /// 扩展点：<see cref="PluginExtensionPoints.PrintingDataSource"/>
    /// </summary>
    public string Point { get; set; } = string.Empty;

    /// <summary>
    /// 数据源编码：<c>&lt;短名&gt;.&lt;名&gt;</c>
    /// </summary>
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 定义文件在包里的路径
    /// </summary>
    /// <remarks>
    /// 在 <c>prints/</c> 下的 <c>.json</c>，如 <c>prints/customer.json</c>
    /// </remarks>
    public string File { get; set; } = string.Empty;
}

/// <summary>
/// 插件的打印数据源定义文件
/// </summary>
/// <remarks>
/// 与内置数据源同一套规则（<see cref="PrintDataSourceRules"/>）；名称、字段名与列名是显示在设计器里的文本
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PluginPrintDataSourceFile
{
    /// <summary>
    /// 数据源名称
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 字段
    /// </summary>
    public IReadOnlyList<PluginPrintField> Fields { get; set; } = [];

    /// <summary>
    /// 样例数据：根为对象或数组
    /// </summary>
    public JsonElement Sample { get; set; }
}

/// <summary>
/// 数据源定义文件里的一个字段
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PluginPrintField
{
    /// <summary>
    /// 字段键
    /// </summary>
    public string Key { get; set; } = string.Empty;

    /// <summary>
    /// 字段名
    /// </summary>
    public string Label { get; set; } = string.Empty;

    /// <summary>
    /// 字段种类
    /// </summary>
    /// <remarks>
    /// <c>text</c>（缺省）、<c>image</c>、<c>barcode</c>、<c>qrcode</c> 或 <c>table</c>
    /// </remarks>
    public string Kind { get; set; } = PrintFieldKinds.Text;

    /// <summary>
    /// 明细表的列
    /// </summary>
    public IReadOnlyList<PluginPrintColumn>? Columns { get; set; }

    /// <summary>
    /// 样例表单里的控件
    /// </summary>
    public string? InputType { get; set; }

    /// <summary>
    /// 样例表单里的占位提示
    /// </summary>
    public string? Placeholder { get; set; }
}

/// <summary>
/// 明细表的一列
/// </summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PluginPrintColumn
{
    /// <summary>
    /// 行里的字段键
    /// </summary>
    public string Field { get; set; } = string.Empty;

    /// <summary>
    /// 列名
    /// </summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// 列宽
    /// </summary>
    public int? Width { get; set; }

    /// <summary>
    /// 样例表单里的控件
    /// </summary>
    public string? InputType { get; set; }

    /// <summary>
    /// 样例表单里的占位提示
    /// </summary>
    public string? Placeholder { get; set; }
}
