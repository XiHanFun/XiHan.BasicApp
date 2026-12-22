// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Operations.Reports;

/// <summary>
/// 发布报表
/// </summary>
/// <remarks>
/// <c>POST /api/reports/{id}:publish</c>。把草稿冻成新的版本（版本号加一），报表中心、大屏与按编码解析从此用它；只改本侧的报表，平台一侧还要全局管理权限
/// 发布前按当前登记的数据集再核对一遍草稿；草稿与最新版本相同即 <c>REPORTING_CONFLICT_003</c>。交回的并发戳与当前的不同即冲突；写入后失效解析缓存
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="versions">版本仓储</param>
/// <param name="service">报表规则</param>
/// <param name="validator">定义校验</param>
/// <param name="cache">共享缓存</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsPublish)]
public sealed class PublishReport(IRepository<SysReport, Guid> reports, IRepository<SysReportVersion, Guid> versions, ReportService service, ReportDefinitionValidator validator, ISharedCache cache, IIdGenerator<Guid> ids) : IOperation<PublishReportRequest, ReportDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.publish";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDetailResponse>> HandleAsync(PublishReportRequest request, InvocationContext context)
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

        // 草稿与最新版本一样就没有可发布的，没发布过的第一次总能发
        if (!report.DraftDirty && report.PublishedVersion > 0)
        {
            return Error.Conflict(ReportingErrors.NothingToPublish, ReportingMessages.NothingToPublish, MessageArguments.Of(("name", report.ReportName)));
        }

        // 保存草稿之后数据集的登记可能变了（改了字段、关了模块），发布前再核对一遍
        var definition = validator.Validate(report.DraftJson, report.OwnerTenantId, report.AllowTenantUse);
        if (!definition.TryGetValue(out var info))
        {
            return definition.Error!;
        }

        // 把草稿原样冻成新版本，版本号接着最新的加一
        var version = new SysReportVersion
        {
            Id = ids.NewId(),
            ReportId = report.Id,
            OwnerTenantId = report.OwnerTenantId,
            Version = report.PublishedVersion + 1,
            ReportJson = report.DraftJson,
            Note = Texts.Trimmed(request.Note),
        };
        var added = await versions.AddAsync(version, context.CancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 带上读到的并发戳：两个并发的发布只有一个能改到报表，另一个连同它的版本一起回滚
        report.ConcurrencyStamp = request.ConcurrencyStamp;
        report.PublishedVersion = version.Version;
        report.PublishedBodyType = info.BodyType;
        report.PublishedDatasetCodes = info.JoinedDatasetCodes;
        report.BodyType = info.BodyType;
        report.DraftDirty = false;
        var updated = await reports.UpdateAsync(report, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 解析缓存里还是上一版，失效后才按新版本查看
        await ReportResolver.InvalidateAsync(cache, report, context.CancellationToken).ConfigureAwait(false);
        return ReportDetailResponse.From(report);
    }
}

/// <summary>
/// 报表的版本列表
/// </summary>
/// <remarks>
/// <c>GET /api/reports/{id}:list-versions</c>。只看本侧的报表（别的一侧的当作不存在），新的在前，不带定义 JSON
/// </remarks>
/// <param name="service">报表规则</param>
/// <param name="versions">版本规则</param>
[Operation(Id, Stability = Stability.Preview, ReadOnly = true, Expose = Expose.Http, Permission = ReportingPermissions.ReportsRead)]
public sealed class ListReportVersions(ReportService service, ReportVersionService versions) : IOperation<ReportIdRequest, ReportVersionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.list-versions";

    /// <inheritdoc />
    public async ValueTask<Result<ReportVersionsResponse>> HandleAsync(ReportIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindOwnedAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var report))
        {
            return found.Error!;
        }

        // 最新发布的那一版另标出来
        var rows = await versions.ListAsync(report, context.CancellationToken).ConfigureAwait(false);
        return new ReportVersionsResponse([.. rows.Select(v => new ReportVersionResponse(v.Id, v.Version, v.Note, v.Version == report.PublishedVersion, v.CreatedAt, v.CreatedBy))]);
    }
}

/// <summary>
/// 把某个版本恢复到草稿
/// </summary>
/// <remarks>
/// <c>POST /api/reports/{id}:restore-version</c>。把版本的定义 JSON 抄回草稿（已发布的版本与最新版本号不变，要再发布才生效）；只改本侧的报表，平台一侧还要全局管理权限
/// 版本不存在 <c>REPORTING_NOTFOUND_003</c>；版本里的数据集与现在登记的对不上即 <c>REPORTING_VALIDATION_003</c>（草稿总要能保存）；交回的并发戳与当前的不同即冲突
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="service">报表规则</param>
/// <param name="versions">版本规则</param>
/// <param name="validator">定义校验</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = ReportingPermissions.ReportsUpdate)]
public sealed class RestoreReportVersion(IRepository<SysReport, Guid> reports, ReportService service, ReportVersionService versions, ReportDefinitionValidator validator) : IOperation<RestoreReportVersionRequest, ReportDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "reports.restore-version";

    /// <inheritdoc />
    public async ValueTask<Result<ReportDetailResponse>> HandleAsync(RestoreReportVersionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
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

        var version = await versions.FindAsync(report, request.Version, context.CancellationToken).ConfigureAwait(false);
        if (!version.TryGetValue(out var snapshot))
        {
            return version.Error!;
        }

        var definition = validator.Validate(snapshot.ReportJson, report.OwnerTenantId, report.AllowTenantUse);
        if (!definition.TryGetValue(out var info))
        {
            return definition.Error!;
        }

        // 只动草稿：已发布的版本不变，解析缓存不用失效
        report.ConcurrencyStamp = request.ConcurrencyStamp;
        report.DraftJson = snapshot.ReportJson;
        report.BodyType = info.BodyType;
        report.DraftDirty = snapshot.Version != report.PublishedVersion;
        var updated = await reports.UpdateAsync(report, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : ReportDetailResponse.From(report);
    }
}
