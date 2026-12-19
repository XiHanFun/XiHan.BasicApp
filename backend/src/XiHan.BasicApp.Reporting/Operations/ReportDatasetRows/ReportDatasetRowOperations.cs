// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Operations.ReportDatasetRows;

/// <summary>
/// 报表数据集的分页明细
/// </summary>
/// <remarks>
/// <c>POST /api/report-dataset-rows:list</c>。导出中心以发起人的身份逐页调它把明细写成工作簿（每页最多 500 行），不受一次取数的行数上限限制；
/// 权限与参数的核对同 <c>report-datasets.query</c>（<see cref="ReportingPolicies.DatasetQuery"/> 加数据集自己的权限码）。数据行的键是数据集的字段名
/// </remarks>
/// <param name="gate">取数门卫</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = ReportingPolicies.DatasetQuery)]
public sealed class ListReportDatasetRows(ReportDatasetGate gate) : IOperation<ListReportDatasetRowsRequest, PageResult<IReadOnlyDictionary<string, JsonElement>>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "report-dataset-rows.list";

    /// <inheritdoc />
    public async ValueTask<Result<PageResult<IReadOnlyDictionary<string, JsonElement>>>> HandleAsync(ListReportDatasetRowsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 走分页取数：本来就一页一页取，不核对一次取数的行数上限
        var page = await gate.PageAsync(request.DatasetCode.Trim(), request.Parameters, request.Page.Skip, request.Page.Size, context).ConfigureAwait(false);
        return page.TryGetValue(out var rows) ? new PageResult<IReadOnlyDictionary<string, JsonElement>>(rows.Rows, rows.Total, request.Page) : page.Error!;
    }
}

/// <summary>
/// <c>report-dataset-rows.list</c> 的请求
/// </summary>
/// <param name="DatasetCode">数据集编码</param>
/// <param name="Page">分页（每页最多 500 行）</param>
/// <param name="Parameters">参数取值：参数名到值，多选参数是数组</param>
public sealed record ListReportDatasetRowsRequest(
    [Required, StringLength(100, MinimumLength = 1)] string DatasetCode,
    [Required] PageInfo Page,
    IReadOnlyDictionary<string, JsonElement>? Parameters = null);
