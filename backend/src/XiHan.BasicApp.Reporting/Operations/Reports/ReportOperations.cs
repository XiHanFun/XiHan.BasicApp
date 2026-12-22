// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Reporting.Queries;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Operations.Reports;

/// <summary>
/// 报表列表
/// </summary>
/// <remarks>
/// <c>POST /api/reports:list</c>。作用域用筛选 <c>scope</c>（<c>eq</c>，<c>Tenant</c> / <c>Global</c>）：平台一侧只有全局报表（全部状态，用 <c>Tenant</c> 即 <c>REPORTING_VALIDATION_004</c>）；
/// 租户一侧缺省看本租户的报表，<c>Global</c> 看启用、发布过且开放的全局报表。筛选与排序见 <see cref="ReportQueries"/>
/// </remarks>
/// <param name="queries">报表查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsRead)]
public sealed class ListReports(ReportQueries queries) : IOperation<PageRequest, PageResult<ReportResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<ReportResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 报表详情
/// </summary>
/// <remarks>
/// <c>GET /api/reports/{id}</c>。带草稿 JSON。本侧的报表都能看；租户看全局报表须已启用且向租户开放，否则 <c>REPORTING_DENIED_002</c>；别的租户的当作不存在
/// </remarks>
/// <param name="reports">报表仓储</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsRead)]
public sealed class GetReport(IRepository<SysReport, Guid> reports) : IOperation<ReportIdRequest, ReportDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.get";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDetailResponse>> HandleAsync(ReportIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        if (!(await reports.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var report))
        {
            return ReportService.NotFound(request.Id);
        }

        // 自己一侧的报表，什么状态都能看
        if (string.Equals(report.OwnerTenantId, side, StringComparison.Ordinal))
        {
            return ReportDetailResponse.From(report);
        }

        // 不是自己一侧的，只有全局报表可能给看，别的租户的当作不存在
        if (!TenantIds.IsPlatform(report.OwnerTenantId))
        {
            return ReportService.NotFound(request.Id);
        }

        // 全局报表启用且向租户开放才给看，否则明说没有开放
        return report is { Status: ReportStatus.Active, AllowTenantUse: true }
            ? ReportDetailResponse.From(report)
            : Error.Denied(ReportingErrors.GlobalNotOpen, ReportingMessages.GlobalNotOpen, MessageArguments.Of(("code", report.ReportCode)));
    }
}

/// <summary>
/// 新建报表
/// </summary>
/// <remarks>
/// <c>POST /api/reports</c>。写在调用方这一侧，平台一侧还要全局管理权限（<c>REPORTING_DENIED_001</c>）；编码本侧已有 <c>REPORTING_CONFLICT_001</c>（并发重复由部分唯一索引兜住）；
/// 分类不是启用的项 <c>REPORTING_VALIDATION_005</c>，草稿不合格式 <c>REPORTING_VALIDATION_002</c>、数据集对不上 <c>REPORTING_VALIDATION_003</c> / <c>008</c>；租户报表的「向租户开放」恒为否
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="service">报表规则</param>
/// <param name="validator">定义校验</param>
/// <param name="cache">共享缓存（失效「没有」的那一项）</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsCreate)]
public sealed class CreateReport(IRepository<SysReport, Guid> reports, ReportService service, ReportDefinitionValidator validator, ISharedCache cache, IIdGenerator<Guid> ids) : IOperation<CreateReportRequest, ReportDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.create";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDetailResponse>> HandleAsync(CreateReportRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var writable = await service.EnsureWritableAsync(context).ConfigureAwait(false);
        if (writable.IsFailure)
        {
            return writable.Error!;
        }

        var side = SideRows.SideOf(context);
        var code = request.ReportCode.Trim();
        var category = await service.CategoryOfAsync(request.CategoryCode, null, context.CancellationToken).ConfigureAwait(false);
        if (!category.TryGetValue(out var categoryCode))
        {
            return category.Error!;
        }

        // 租户报表不带「向租户开放」，免得误判可见范围
        var open = TenantIds.IsPlatform(side) && request.AllowTenantUse;
        var definition = validator.Validate(request.DraftJson, side, open);
        if (!definition.TryGetValue(out var info))
        {
            return definition.Error!;
        }

        // 预检给出友好的冲突，两个并发的新建之间以部分唯一索引为准
        if (await service.CodeTakenAsync(side, code, context.CancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict(ReportingErrors.ReportCodeTaken, ReportingMessages.ReportCodeTaken, MessageArguments.Of(("code", code)));
        }

        var report = new SysReport
        {
            Id = ids.NewId(),
            OwnerTenantId = side,
            ReportCode = code,
            ReportName = request.ReportName.Trim(),
            CategoryCode = categoryCode.TryGetValue(out var chosen) ? chosen : null,
            BodyType = info.BodyType,
            DraftJson = request.DraftJson,
            DraftDirty = true,
            RefreshSeconds = request.RefreshSeconds,
            AllowTenantUse = open,
            Status = request.Status,
            Order = request.Order,
            Remark = Texts.Trimmed(request.Remark),
        };
        var added = await reports.AddAsync(report, context.CancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        await ReportResolver.InvalidateAsync(cache, report, context.CancellationToken).ConfigureAwait(false);
        return ReportDetailResponse.From(report);
    }
}

/// <summary>
/// 修改报表
/// </summary>
/// <remarks>
/// <c>PUT /api/reports/{id}</c>。只改本侧的报表（别的一侧的当作不存在），平台一侧还要全局管理权限；编码不可改；保存的是草稿，已发布的版本照旧可看
/// 草稿与最新版本不同即标「有改动」；开放给租户时最新版本也不能用只在平台一侧的数据集（<c>REPORTING_VALIDATION_008</c>）。交回的并发戳与当前的不同即冲突；写入后失效解析缓存
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="service">报表规则</param>
/// <param name="validator">定义校验</param>
/// <param name="versions">版本规则</param>
/// <param name="cache">共享缓存</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsUpdate)]
public sealed class UpdateReport(IRepository<SysReport, Guid> reports, ReportService service, ReportDefinitionValidator validator, ReportVersionService versions, ISharedCache cache) : IOperation<UpdateReportRequest, ReportDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.update";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDetailResponse>> HandleAsync(UpdateReportRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先过权限与归属：平台一侧还要全局管理权限，别的一侧的报表当作不存在
        var writable = await service.EnsureWritableAsync(context).ConfigureAwait(false);
        if (writable.IsFailure)
        {
            return writable.Error!;
        }

        var found = await service.FindOwnedAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var report))
        {
            return found.Error!;
        }

        // 分类没改就照旧（停用了也行），改了须是启用的项
        var category = await service.CategoryOfAsync(request.CategoryCode, report.CategoryCode, context.CancellationToken).ConfigureAwait(false);
        if (!category.TryGetValue(out var categoryCode))
        {
            return category.Error!;
        }

        // 「向租户开放」只对全局报表有意义，租户报表恒为否
        var open = TenantIds.IsPlatform(report.OwnerTenantId) && request.AllowTenantUse;
        var definition = validator.Validate(request.DraftJson, report.OwnerTenantId, open);
        if (!definition.TryGetValue(out var info))
        {
            return definition.Error!;
        }

        // 上面核对的是草稿；一开放，租户看到的是最新发布的那一版，它同样不能用只在平台一侧的数据集
        if (open)
        {
            var published = versions.EnsureOpenable(report);
            if (published.IsFailure)
            {
                return published.Error!;
            }
        }

        // 草稿变了才重算「有改动」，改回与最新版本一样即清掉
        if (!string.Equals(report.DraftJson, request.DraftJson, StringComparison.Ordinal))
        {
            report.DraftDirty = await versions.DiffersFromPublishedAsync(report, request.DraftJson, context.CancellationToken).ConfigureAwait(false);
        }

        // 带上读到的并发戳：与当前行不同即由仓储报冲突
        report.ConcurrencyStamp = request.ConcurrencyStamp;
        report.ReportName = request.ReportName.Trim();
        report.CategoryCode = categoryCode.TryGetValue(out var chosen) ? chosen : null;
        report.BodyType = info.BodyType;
        report.DraftJson = request.DraftJson;
        report.RefreshSeconds = request.RefreshSeconds;
        report.AllowTenantUse = open;
        report.Order = request.Order;
        report.Remark = Texts.Trimmed(request.Remark);
        var updated = await reports.UpdateAsync(report, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 名称、分类、是否开放都在解析缓存里，写完即失效
        await ReportResolver.InvalidateAsync(cache, report, context.CancellationToken).ConfigureAwait(false);
        return ReportDetailResponse.From(report);
    }
}

/// <summary>
/// 启用或停用报表
/// </summary>
/// <remarks>
/// <c>POST /api/reports/{id}:set-status</c>。只改本侧的报表，平台一侧还要全局管理权限；交回的并发戳与当前的不同即冲突；给了备注即替换备注。写入后失效解析缓存
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="service">报表规则</param>
/// <param name="cache">共享缓存</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsStatus)]
public sealed class SetReportStatus(IRepository<SysReport, Guid> reports, ReportService service, ISharedCache cache) : IOperation<SetReportStatusRequest, ReportDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDetailResponse>> HandleAsync(SetReportStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 平台一侧还要全局管理权限，别的一侧的报表当作不存在
        var writable = await service.EnsureWritableAsync(context).ConfigureAwait(false);
        if (writable.IsFailure)
        {
            return writable.Error!;
        }

        var found = await service.FindOwnedAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var report))
        {
            return found.Error!;
        }

        // 启用与停用可以来回切；没写备注就留着原来的
        report.ConcurrencyStamp = request.ConcurrencyStamp;
        report.Status = request.Status;
        report.Remark = Texts.Trimmed(request.Remark) ?? report.Remark;
        var updated = await reports.UpdateAsync(report, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 停用的不再可查看，启用的重新可查看，解析缓存都要失效
        await ReportResolver.InvalidateAsync(cache, report, context.CancellationToken).ConfigureAwait(false);
        return ReportDetailResponse.From(report);
    }
}

/// <summary>
/// 批量删除报表
/// </summary>
/// <remarks>
/// <c>DELETE /api/reports?ids=...</c>。平台一侧要全局管理权限（整批拒绝）；逐项：不是本侧的或不存在 <c>REPORTING_NOTFOUND_001</c>，仍在启用 <c>REPORTING_CONFLICT_002</c>（须先停用）
/// 软删除，同编码可以重建，版本留着但不再能读到；删除后失效解析缓存
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="service">报表规则</param>
/// <param name="cache">共享缓存</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsDelete)]
public sealed class DeleteReports(IRepository<SysReport, Guid> reports, ReportService service, ISharedCache cache) : IOperation<ReportIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ReportIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var writable = await service.EnsureWritableAsync(context).ConfigureAwait(false);
        if (writable.IsFailure)
        {
            return writable.Error!;
        }

        var side = SideRows.SideOf(context);
        var found = (await reports.FindManyAsync(request.Ids, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static r => r.Id);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in request.Ids.Distinct())
        {
            // 找不到或属于别的一侧：这一条记失败，其余照常
            if (!found.TryGetValue(id, out var report) || !string.Equals(report.OwnerTenantId, side, StringComparison.Ordinal))
            {
                failed.Add(new BatchFailure(id, ReportingErrors.ReportNotFound, ReportingMessages.ReportNotFound.L(("id", id))));
                continue;
            }

            // 启用中的不能删，要先停用
            if (report.Status != ReportStatus.Disabled)
            {
                failed.Add(new BatchFailure(id, ReportingErrors.ReportEnabled, ReportingMessages.ReportEnabled.L(("name", report.ReportName))));
                continue;
            }

            var removed = await reports.RemoveAsync(report, context.CancellationToken).ConfigureAwait(false);
            // 删除本身失败就整批失败，前面删掉的随事务回滚
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            await ReportResolver.InvalidateAsync(cache, report, context.CancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
