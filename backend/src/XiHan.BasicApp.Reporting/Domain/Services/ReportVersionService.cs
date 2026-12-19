// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Domain.Services;

/// <summary>
/// 报表版本的读取与比较
/// </summary>
/// <remarks>
/// 版本只增不改，按报表 ID 与版本号取；草稿「有改动」是与最新发布版本的 JSON 逐字比较（没发布过恒为有改动）
/// </remarks>
/// <param name="versions">版本仓储</param>
/// <param name="registry">数据集注册表</param>
public sealed class ReportVersionService(IRepository<SysReportVersion, Guid> versions, ReportDatasetRegistry registry)
{
    /// <summary>
    /// 报表的某个版本
    /// </summary>
    /// <param name="report">报表</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>版本；不存在即 <c>REPORTING_NOTFOUND_003</c></returns>
    public async ValueTask<Result<SysReportVersion>> FindAsync(SysReport report, int version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        var reportId = report.Id;
        var rows = await versions.ListAsync(
            EntityQuery.All<SysReportVersion>().Where(new Specification<SysReportVersion>(v => v.ReportId == reportId && v.Version == version)).Page(0, 1),
            cancellationToken).ConfigureAwait(false);
        return rows.Count == 0
            ? Error.NotFound(ReportingErrors.VersionNotFound, ReportingMessages.VersionNotFound, MessageArguments.Of(("name", report.ReportName), ("version", version)))
            : rows[0];
    }

    /// <summary>
    /// 报表的全部版本
    /// </summary>
    /// <param name="report">报表</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新的在前</returns>
    public async ValueTask<IReadOnlyList<SysReportVersion>> ListAsync(SysReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        var reportId = report.Id;
        var rows = await versions.ListAsync(EntityQuery.All<SysReportVersion>().Where(new Specification<SysReportVersion>(v => v.ReportId == reportId)), cancellationToken).ConfigureAwait(false);
        return [.. rows.OrderByDescending(static v => v.Version)];
    }

    /// <summary>
    /// 一份草稿是否与最新发布的版本不同
    /// </summary>
    /// <param name="report">报表</param>
    /// <param name="draftJson">草稿 JSON</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不同或没发布过为 <see langword="true"/></returns>
    public async ValueTask<bool> DiffersFromPublishedAsync(SysReport report, string draftJson, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        // 没发布过就没有可比的，恒为有改动
        if (report.PublishedVersion == 0)
        {
            return true;
        }

        // 逐字比较 JSON，那一版读不到也算不同
        var published = await FindAsync(report, report.PublishedVersion, cancellationToken).ConfigureAwait(false);
        return !published.TryGetValue(out var version) || !string.Equals(version.ReportJson, draftJson, StringComparison.Ordinal);
    }

    /// <summary>
    /// 全局报表向租户开放时，最新发布的版本也只能用租户能用的数据集
    /// </summary>
    /// <param name="report">报表</param>
    /// <returns>能开放为成功，否则 <c>REPORTING_VALIDATION_008</c></returns>
    public Result EnsureOpenable(SysReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        // 看的是最新发布版本用到的数据集：一开放，租户看到的就是这一版
        foreach (var code in ReportService.DatasetCodesOf(report.PublishedDatasetCodes))
        {
            if (registry.Find(code) is { Definition.Scope: PermissionScope.Platform })
            {
                return Error.Validation(ReportingErrors.DatasetNotForTenants, ReportingMessages.DatasetNotForTenants, MessageArguments.Of(("dataset", code)));
            }
        }

        return Result.Success();
    }
}
