// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;
using SecurityPolicies = XiHan.BasicApp.Contracts.Security.Policies;

namespace XiHan.BasicApp.Workbench.Operations.Workbench;

/// <summary>
/// <c>workbench.widgets</c> 的请求（没有参数）
/// </summary>
public sealed record WorkbenchWidgetsRequest;

/// <summary>
/// 调用方看得到的一个小组件
/// </summary>
/// <remarks>
/// 运行期小组件（插件贡献的）另带按调用方区域翻译好的标题与说明、图标与缺省宽度；内置小组件这几项为空，前端按键找自己的定义
/// </remarks>
/// <param name="Key">键</param>
/// <param name="Kind">取数形态</param>
/// <param name="Title">运行期小组件的标题</param>
/// <param name="Description">运行期小组件的说明</param>
/// <param name="Icon">运行期小组件的图标</param>
/// <param name="Span">运行期小组件的缺省宽度（12 栅格）</param>
public sealed record WorkbenchWidgetResponse(string Key, WorkbenchWidgetKind Kind, string? Title = null, string? Description = null, string? Icon = null, int? Span = null)
{
    /// <summary>
    /// 由登记的小组件给出，运行期小组件的文案按调用方区域翻译
    /// </summary>
    /// <param name="widget">登记的小组件</param>
    /// <param name="context">调用上下文</param>
    /// <returns>小组件的响应</returns>
    public static WorkbenchWidgetResponse From(WorkbenchWidget widget, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(widget);
        ArgumentNullException.ThrowIfNull(context);
        // 运行期小组件前端不认得，带上翻译好的展示信息；内置小组件只给键与形态
        return widget.Display is { } display
            ? new WorkbenchWidgetResponse(widget.Key, widget.Kind, context.Localize(display.TitleKey), display.DescriptionKey is { } description ? context.Localize(description) : null, display.Icon, display.Span)
            : new WorkbenchWidgetResponse(widget.Key, widget.Kind);
    }
}

/// <summary>
/// 调用方看得到的小组件
/// </summary>
/// <param name="Items">小组件，按键排序</param>
public sealed record WorkbenchWidgetsResponse(IReadOnlyList<WorkbenchWidgetResponse> Items);

/// <summary>
/// <c>workbench.widget-data</c> 的请求
/// </summary>
/// <param name="Key">小组件的键</param>
/// <param name="Days">统计最近几天，含今天（趋势、构成类用，缺省 30）</param>
/// <param name="Offset">查看者所在时区相对 UTC 的分钟数（东八区为 480），「今天」与按日分桶据此算</param>
public sealed record WorkbenchWidgetDataRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Key,
    [Range(1, 366)] int Days = 30,
    [Range(-840, 840)] int Offset = 0);

/// <summary>
/// 各包登记的小组件与权限判定
/// </summary>
/// <param name="providers">各包的小组件提供者</param>
/// <param name="permissions">权限判定</param>
public sealed class WidgetCatalog(IEnumerable<IWorkbenchWidgetProvider> providers, IPermissionChecker permissions)
{
    /// <summary>
    /// 调用方看得到的小组件
    /// </summary>
    /// <remarks>
    /// 权限判定本身失败（授予存储读不到）时整个列表失败，不把部件悄悄隐藏掉
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>看得到的小组件，按键排序</returns>
    public async ValueTask<Result<IReadOnlyList<WorkbenchWidget>>> VisibleAsync(InvocationContext context)
    {
        var security = context.GetSecurity();
        var visible = new List<WorkbenchWidget>();
        foreach (var widget in providers.SelectMany(static p => p.Widgets))
        {
            // 没声明权限的登录就能看；声明了的，没有权限就不列出来
            if (widget.Permission is not null)
            {
                var granted = await permissions.HasPermissionAsync(security, widget.Permission, context.CancellationToken).ConfigureAwait(false);
                if (!granted.TryGetValue(out var allowed))
                {
                    return granted.Error!;
                }

                if (!allowed)
                {
                    continue;
                }
            }

            visible.Add(widget);
        }

        return Result.Success<IReadOnlyList<WorkbenchWidget>>(visible.OrderBy(static w => w.Key, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// 按键找到小组件与登记它的提供者，并核对权限
    /// </summary>
    /// <param name="key">小组件的键</param>
    /// <param name="context">调用上下文</param>
    /// <returns>登记它的提供者；没有这个键、或没有权限即失败</returns>
    public async ValueTask<Result<IWorkbenchWidgetProvider>> ResolveAsync(string key, InvocationContext context)
    {
        foreach (var provider in providers)
        {
            // 不是这个包登记的，接着看下一个包
            if (provider.Widgets.FirstOrDefault(w => string.Equals(w.Key, key, StringComparison.Ordinal)) is not { } widget)
            {
                continue;
            }

            // 取数时再核一遍权限：列表里看不见不等于调不到
            if (widget.Permission is not null)
            {
                var granted = await permissions.HasPermissionAsync(context.GetSecurity(), widget.Permission, context.CancellationToken).ConfigureAwait(false);
                if (!granted.TryGetValue(out var allowed))
                {
                    return granted.Error!;
                }

                if (!allowed)
                {
                    return Error.Denied(WorkbenchErrors.WidgetDenied, WorkbenchMessages.WidgetDenied, MessageArguments.Of(("key", key)));
                }
            }

            return Result.Success(provider);
        }

        return Error.NotFound(WorkbenchErrors.WidgetNotFound, WorkbenchMessages.WidgetNotFound, MessageArguments.Of(("key", key)));
    }
}

/// <summary>
/// 列出调用方看得到的工作台小组件
/// </summary>
/// <remarks>
/// <c>GET /api/workbench:widgets</c>（自助操作，只要求已认证）。汇总各包登记的小组件，没声明权限的人人可见，声明了的按调用方的权限筛
/// </remarks>
/// <param name="catalog">小组件目录</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Policy = SecurityPolicies.Authenticated)]
public sealed class ListWidgets(WidgetCatalog catalog) : IOperation<WorkbenchWidgetsRequest, WorkbenchWidgetsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workbench.widgets";

    /// <inheritdoc />
    public async ValueTask<Result<WorkbenchWidgetsResponse>> HandleAsync(WorkbenchWidgetsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var visible = await catalog.VisibleAsync(context).ConfigureAwait(false);
        return visible.Map(widgets => new WorkbenchWidgetsResponse(widgets.Select(w => WorkbenchWidgetResponse.From(w, context)).ToList()));
    }
}

/// <summary>
/// 取一个工作台小组件的数据
/// </summary>
/// <remarks>
/// <c>GET /api/workbench:widget-data</c>（自助操作，只要求已认证）。先核对小组件声明的权限，再交给登记它的包取当前一侧的数据；
/// 没有这个键 <c>WORKBENCH_NOTFOUND_001</c>，没有权限 <c>WORKBENCH_DENIED_001</c>
/// </remarks>
/// <param name="catalog">小组件目录</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Policy = SecurityPolicies.Authenticated)]
public sealed class GetWidgetData(WidgetCatalog catalog) : IOperation<WorkbenchWidgetDataRequest, WorkbenchWidgetData>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workbench.widget-data";

    /// <inheritdoc />
    public async ValueTask<Result<WorkbenchWidgetData>> HandleAsync(WorkbenchWidgetDataRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var resolved = await catalog.ResolveAsync(request.Key, context).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var provider))
        {
            return resolved.Error!;
        }

        // 键与权限都核过，交给登记它的包取当前一侧的数据
        return await provider.GetAsync(request.Key, new WorkbenchWidgetQuery(request.Days, TimeSpan.FromMinutes(request.Offset)), context).ConfigureAwait(false);
    }
}
