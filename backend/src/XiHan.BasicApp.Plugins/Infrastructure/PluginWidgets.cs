// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 插件贡献的工作台小组件
/// </summary>
/// <remarks>
/// 本节点加载着的插件旁挂清单里的 <c>workbench.widget</c>：看它要的权限码取取数操作要的权限码（工作台按它判定可见与取数），展示信息带标题与说明的消息键；
/// 取数是一次嵌套调用（<see cref="PluginInvocations"/>），要调用方的凭据，应答按内置小组件的形状读
/// </remarks>
/// <param name="catalog">运行期目录</param>
/// <param name="registry">操作登记表</param>
/// <param name="invocations">嵌套调用</param>
public sealed class PluginWidgets(PluginRuntimeCatalog catalog, OperationRegistry registry, PluginInvocations invocations) : IWorkbenchWidgetProvider
{
    /// <inheritdoc />
    public IReadOnlyList<WorkbenchWidget> Widgets
        => [.. catalog.Loaded.SelectMany(static p => p.Widgets).Select(w => new WorkbenchWidget(w.Code, w.Kind, PermissionOf(w.Operation), new WorkbenchWidgetDisplay(w.TitleKey, w.DescriptionKey, w.Icon, w.Span)))];

    /// <inheritdoc />
    public async ValueTask<Result<WorkbenchWidgetData>> GetAsync(string key, WorkbenchWidgetQuery query, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        var widget = catalog.Loaded.SelectMany(static p => p.Widgets).FirstOrDefault(w => string.Equals(w.Code, key, StringComparison.Ordinal));
        if (widget is null)
        {
            return Error.NotFound(PluginsErrors.WidgetNotFound, PluginsMessages.WidgetNotFound, MessageArguments.Of(("key", key)));
        }

        // 小组件按看的人取数：没有凭据就没有可取的数据
        if (!context.FindCredential().HasValue)
        {
            return Error.Unavailable(PluginsErrors.WidgetCredentialMissing, PluginsMessages.WidgetCredentialMissing, MessageArguments.Of(("key", key)));
        }

        // 以看的人的身份调插件的取数操作，应答要读得成内置小组件的形状
        var response = await invocations.InvokeAsync(widget.Operation, new JsonObject { ["days"] = query.Days, ["offset"] = (int)query.Offset.TotalMinutes }, context).ConfigureAwait(false);
        if (!response.TryGetValue(out var payload))
        {
            return response.Error!;
        }

        try
        {
            return JsonSerializer.Deserialize(payload.Span, PluginsJsonContext.Default.WorkbenchWidgetData) is { } data
                ? data
                : WidgetUnreadable(key);
        }
        catch (JsonException)
        {
            return WidgetUnreadable(key);
        }
    }

    /// <summary>
    /// 取数操作要的权限码
    /// </summary>
    /// <param name="operation">操作 ID</param>
    /// <returns>操作不要权限码或没登记上为空</returns>
    private string? PermissionOf(string operation) => registry.Find(operation).TryGetValue(out var descriptor) ? descriptor.Contract.Permission : null;

    /// <summary>
    /// 小组件的数据读不出的错误
    /// </summary>
    /// <param name="key">小组件的键</param>
    /// <returns><c>PLUGINS_UNAVAILABLE_103</c></returns>
    private static Error WidgetUnreadable(string key)
        => Error.Unavailable(PluginsErrors.WidgetUnreadable, PluginsMessages.WidgetUnreadable, MessageArguments.Of(("key", key)));
}
