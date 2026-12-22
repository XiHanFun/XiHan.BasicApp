// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Reporting.Queries;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Operations.Reports;

/// <summary>
/// 报表目录
/// </summary>
/// <remarks>
/// <c>GET /api/reports:browse</c>。报表中心与数据大屏的目录：本侧启用且发布过的报表，加上租户一侧开放的全局报表（同编码以本租户的为准），
/// 只列调用方能取最新版本里全部数据集的；可按分类与主体种类（按最新版本）筛。判定本身失败（授予存储不可达等）原样返回
/// </remarks>
/// <param name="queries">报表查询</param>
/// <param name="gate">取数门卫</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ReportingPermissions.ReportsView)]
public sealed class BrowseReports(ReportQueries queries, ReportDatasetGate gate) : IOperation<BrowseReportsRequest, ReportCatalogResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.browse";

    /// <inheritdoc />
    public async ValueTask<Result<ReportCatalogResponse>> HandleAsync(BrowseReportsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先算出调用方能取数的数据集
        var usable = await gate.UsableAsync(context).ConfigureAwait(false);
        if (!usable.TryGetValue(out var datasets))
        {
            return usable.Error!;
        }

        // 再列已发布的报表，只留全部数据集都能取的：少一个，打开时也会被拒绝
        var codes = datasets.Select(static d => d.Code).ToHashSet(StringComparer.Ordinal);
        var rows = await queries.PublishedAsync(request.CategoryCode, request.BodyType, context).ConfigureAwait(false);
        return new ReportCatalogResponse([.. rows
            .Where(r => ReportService.DatasetCodesOf(r.PublishedDatasetCodes).All(codes.Contains))
            .Select(static r => new ReportCatalogItemResponse(r.Id, r.ReportCode, r.ReportName, r.CategoryCode, r.PublishedBodyType ?? r.BodyType, r.RefreshSeconds, TenantIds.IsPlatform(r.OwnerTenantId), r.PublishedVersion, r.Order))]);
    }
}

/// <summary>
/// 按编码与作用域解析可查看的报表
/// </summary>
/// <remarks>
/// <c>GET /api/reports:resolve?reportCode=&amp;scope=</c>。报表中心、大屏与业务页面经它取最新发布的定义，解析规则与缓存见 <see cref="ReportResolver"/>；
/// 平台用 <c>Tenant</c> 即 <c>REPORTING_VALIDATION_004</c>，解析不到 <c>REPORTING_NOTFOUND_002</c>；报表里有调用方取不了数的数据集即 <c>REPORTING_DENIED_003</c> / <c>004</c>（一次说清，不等到逐张卡片取数时才报）
/// </remarks>
/// <param name="resolver">解析器</param>
/// <param name="gate">取数门卫</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ReportingPermissions.ReportsView)]
public sealed class ResolveReport(ReportResolver resolver, ReportDatasetGate gate) : IOperation<ResolveReportRequest, ResolvedReportResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.resolve";

    /// <inheritdoc />
    public async ValueTask<Result<ResolvedReportResponse>> HandleAsync(ResolveReportRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先按编码与作用域解析出该看哪张报表
        var resolved = await resolver.ResolveAsync(request.ReportCode.Trim(), request.Scope, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var hit))
        {
            return resolved.Error!;
        }

        // 交出定义之前逐个核对数据集能不能取，缺一个就整张拒绝
        var (report, scope) = hit;
        foreach (var code in ReportService.DatasetCodesOf(report.DatasetCodes))
        {
            var access = await gate.AccessAsync(code, context).ConfigureAwait(false);
            if (access.IsFailure)
            {
                return access.Error!;
            }
        }

        return new ResolvedReportResponse(report.Id, report.ReportCode, report.ReportName, report.CategoryCode, report.BodyType, report.RefreshSeconds, report.Version, report.ReportJson, request.Scope, scope, report.PublishedAt);
    }
}
