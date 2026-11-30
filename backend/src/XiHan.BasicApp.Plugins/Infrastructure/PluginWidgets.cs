// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 插件贡献的工作台小组件
/// </summary>
/// <remarks>
/// 本节点加载着的插件旁挂清单里的 <c>workbench.widget</c>：看它要的权限码取取数操作要的权限码（工作台按它判定可见与取数），展示信息带标题与说明的消息键；
/// 取数是一次嵌套调用：新的作用域、调用方的凭据与区域，经完整管道调插件的操作（授权、租户、套餐门控与审计照常），应答按内置小组件的形状读
/// </remarks>
/// <param name="catalog">运行期目录</param>
/// <param name="registry">操作登记表</param>
/// <param name="scopes">服务作用域工厂</param>
/// <param name="localization">本地化配置</param>
public sealed class PluginWidgets(PluginRuntimeCatalog catalog, OperationRegistry registry, IServiceScopeFactory scopes, LocalizationOptions localization) : IWorkbenchWidgetProvider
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

        if (!context.FindCredential().TryGetValue(out var credential))
        {
            return Error.Unavailable(PluginsErrors.WidgetCredentialMissing, PluginsMessages.WidgetCredentialMissing, MessageArguments.Of(("key", key)));
        }

        // 同一作用域里再经管道会撞上已经开始的工作单元：嵌套调用自开作用域
        await using var scope = scopes.CreateAsyncScope();
        var nested = App.CreateContext(scope.ServiceProvider, new InvocationContextOptions { Baggage = new Dictionary<string, string>(StringComparer.Ordinal) { [BaggageKeys.Locale] = localization.Resolve(context) } }, context.CancellationToken);
        nested.SetCredential(credential);
        var request = new JsonObject { ["days"] = query.Days, ["offset"] = (int)query.Offset.TotalMinutes };
        var response = await scope.ServiceProvider.GetRequiredService<IOperationInvoker>().InvokeAsync(nested, new OperationRequest(widget.Operation, Encoding.UTF8.GetBytes(request.ToJsonString()))).ConfigureAwait(false);
        if (!response.IsSuccess)
        {
            return response.Outcome.Error!;
        }

        try
        {
            return JsonSerializer.Deserialize(response.Payload.Span, PluginsJsonContext.Default.WorkbenchWidgetData) is { } data
                ? data
                : WidgetUnreadable(key);
        }
        catch (JsonException)
        {
            return WidgetUnreadable(key);
        }
    }

    private string? PermissionOf(string operation) => registry.Find(operation).TryGetValue(out var descriptor) ? descriptor.Contract.Permission : null;

    private static Error WidgetUnreadable(string key)
        => Error.Unavailable(PluginsErrors.WidgetUnreadable, PluginsMessages.WidgetUnreadable, MessageArguments.Of(("key", key)));
}
