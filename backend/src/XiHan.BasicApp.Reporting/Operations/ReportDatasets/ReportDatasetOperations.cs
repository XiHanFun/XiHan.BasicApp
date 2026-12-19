// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Operations.ReportDatasets;

/// <summary>
/// 报表数据集目录
/// </summary>
/// <remarks>
/// <c>GET /api/report-datasets</c>。调用方这一侧提供且持有全部所需权限码的数据集（带字段、参数、时间区间与有效行数上限），按编码排序；设计器的「从数据集目录添加」与校验规则取这一份
/// 持有报表的读取、新建、修改或查看其一即可（<see cref="ReportingPolicies.DatasetCatalog"/>）
/// </remarks>
/// <param name="gate">取数门卫</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = ReportingPolicies.DatasetCatalog)]
public sealed class ListReportDatasets(ReportDatasetGate gate) : IOperation<ListReportDatasetsRequest, ReportDatasetsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "report-datasets.list";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDatasetsResponse>> HandleAsync(ListReportDatasetsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只列这一侧提供、调用方又持有全部权限码的；行数上限取数据集自己的与模块配置里较小的
        var usable = await gate.UsableAsync(context).ConfigureAwait(false);
        return usable.TryGetValue(out var datasets)
            ? new ReportDatasetsResponse([.. datasets.Select(d => ReportDatasetResponse.From(d, gate.MaxRowsOf(d)))])
            : usable.Error!;
    }
}

/// <summary>
/// 从报表数据集取数
/// </summary>
/// <remarks>
/// <c>POST /api/report-datasets:query</c>。一次交回全部明细行，计算字段、筛选、分组与聚合都在浏览器里算；数据集没登记 <c>REPORTING_NOTFOUND_004</c>，不在这一侧 <c>REPORTING_DENIED_004</c>，
/// 缺它要的权限码 <c>REPORTING_DENIED_003</c>，参数与对调用方受保护的字段同名 <c>REPORTING_DENIED_005</c>，参数不合格 <c>REPORTING_VALIDATION_006</c>，超过行数上限 <c>REPORTING_VALIDATION_007</c>（收窄参数或改用导出中心）
/// 持有报表的查看、新建或修改其一即可调用（<see cref="ReportingPolicies.DatasetQuery"/>），数据集自己的权限码在这里另行核对
/// </remarks>
/// <param name="gate">取数门卫</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Policy = ReportingPolicies.DatasetQuery)]
public sealed class QueryReportDataset(ReportDatasetGate gate) : IOperation<QueryReportDatasetRequest, ReportDatasetRowsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "report-datasets.query";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDatasetRowsResponse>> HandleAsync(QueryReportDatasetRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 权限、参数与行数上限都由门卫核对，超过上限即报错、不截断
        var page = await gate.QueryAsync(request.DatasetCode.Trim(), request.Parameters, context).ConfigureAwait(false);
        return page.TryGetValue(out var rows) ? new ReportDatasetRowsResponse(rows.Rows, rows.Total) : page.Error!;
    }
}

/// <summary>
/// <c>report-datasets.list</c> 的请求：没有参数
/// </summary>
public sealed record ListReportDatasetsRequest;

/// <summary>
/// <c>report-datasets.query</c> 的请求
/// </summary>
/// <param name="DatasetCode">数据集编码</param>
/// <param name="Parameters">参数取值：参数名到值，多选参数是数组</param>
public sealed record QueryReportDatasetRequest(
    [Required, StringLength(100, MinimumLength = 1)] string DatasetCode,
    IReadOnlyDictionary<string, JsonElement>? Parameters = null);

/// <summary>
/// 取数的结果
/// </summary>
/// <param name="Rows">明细行：键是数据集的字段名</param>
/// <param name="Total">行数</param>
public sealed record ReportDatasetRowsResponse(IReadOnlyList<IReadOnlyDictionary<string, JsonElement>> Rows, long Total);

/// <summary>
/// 报表数据集目录
/// </summary>
/// <param name="Items">数据集，按编码排序</param>
public sealed record ReportDatasetsResponse(IReadOnlyList<ReportDatasetResponse> Items);

/// <summary>
/// 一个报表数据集
/// </summary>
/// <param name="Code">编码（报表定义里数据集的 <c>id</c>）</param>
/// <param name="Name">设计器里显示的名称</param>
/// <param name="Scope">哪一侧能用</param>
/// <param name="Fields">字段</param>
/// <param name="Parameters">参数</param>
/// <param name="TimeRange">时间区间：不给日期时按它取最近几天</param>
/// <param name="MaxRows">一次取数的有效行数上限</param>
public sealed record ReportDatasetResponse(
    string Code,
    string Name,
    PermissionScope Scope,
    IReadOnlyList<ReportDatasetFieldResponse> Fields,
    IReadOnlyList<ReportDatasetParameterResponse> Parameters,
    ReportDatasetTimeRangeResponse? TimeRange,
    int MaxRows)
{
    /// <summary>
    /// 从登记的定义投影
    /// </summary>
    /// <param name="definition">数据集定义</param>
    /// <param name="maxRows">有效行数上限</param>
    public static ReportDatasetResponse From(ReportDatasetDefinition definition, int maxRows)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return new ReportDatasetResponse(
            definition.Code,
            definition.Name,
            definition.Scope,
            [.. definition.Fields.Select(static f => new ReportDatasetFieldResponse(f.Name, f.Type, f.Title))],
            [.. (definition.Parameters ?? []).Select(static p => new ReportDatasetParameterResponse(p.Name, p.Type, p.Title, p.Required, p.Multiple, p.Options))],
            definition.TimeRange is { } range ? new ReportDatasetTimeRangeResponse(range.From, range.To, range.MaxDays, range.DefaultDays) : null,
            maxRows);
    }
}

/// <summary>
/// 报表数据集的一个字段
/// </summary>
/// <param name="Name">字段名</param>
/// <param name="Type">字段类型：string / number / boolean / date / datetime</param>
/// <param name="Title">标题</param>
public sealed record ReportDatasetFieldResponse(string Name, string Type, string Title);

/// <summary>
/// 报表数据集的一个参数
/// </summary>
/// <param name="Name">参数名</param>
/// <param name="Type">参数类型：string / number / boolean / date / datetime</param>
/// <param name="Title">标题</param>
/// <param name="Required">取数时必须给值</param>
/// <param name="Multiple">接受多个值</param>
/// <param name="Options">字符串参数允许的取值</param>
public sealed record ReportDatasetParameterResponse(string Name, string Type, string Title, bool Required, bool Multiple, IReadOnlyList<string>? Options);

/// <summary>
/// 报表数据集的时间区间
/// </summary>
/// <param name="From">起始日期的参数名</param>
/// <param name="To">结束日期的参数名</param>
/// <param name="MaxDays">最大跨度（天，含首尾）</param>
/// <param name="DefaultDays">不给日期时取最近几天</param>
public sealed record ReportDatasetTimeRangeResponse(string From, string To, int MaxDays, int DefaultDays);
