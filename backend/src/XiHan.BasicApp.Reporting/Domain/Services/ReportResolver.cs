// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Domain.Services;

/// <summary>
/// 按编码与作用域解析可查看的报表
/// </summary>
/// <remarks>
/// 只认启用且发布过的报表，取它最新发布的版本；解析顺序见 <see cref="ReportScope"/>：平台一侧只取全局报表、不要求开放，租户一侧的 <c>Auto</c> 先取本租户的、没有再取开放的全局报表，<c>Tenant</c> 与 <c>Global</c> 不回退
/// 各侧「某编码的可查看报表」进共享缓存（键 <c>reporting:reports:&lt;侧&gt;:&lt;编码&gt;</c>，30 分钟，「没有」也缓存），写入（修改、发布、恢复、启停、删除）后按所属一侧与编码失效、推到工作单元之后
/// 缓存的是报表元数据与发布的定义 JSON，不缓存数据
/// </remarks>
/// <param name="reports">报表仓储</param>
/// <param name="versions">版本仓储</param>
/// <param name="cache">共享缓存</param>
public sealed class ReportResolver(IRepository<SysReport, Guid> reports, IRepository<SysReportVersion, Guid> versions, ISharedCache cache)
{
    /// <summary>
    /// 缓存存活时间
    /// </summary>
    public static readonly TimeSpan CacheTimeToLive = TimeSpan.FromMinutes(30);

    /// <summary>
    /// 解析出报表
    /// </summary>
    /// <param name="code">报表编码</param>
    /// <param name="scope">作用域</param>
    /// <param name="side">请求所在的一侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>报表与实际命中的作用域；平台用 <c>Tenant</c> 即 <c>REPORTING_VALIDATION_004</c>，解析不到 <c>REPORTING_NOTFOUND_002</c></returns>
    public async ValueTask<Result<(CachedReport Report, ReportScope Resolved)>> ResolveAsync(string code, ReportScope scope, string side, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        // 平台一侧只有全局报表：不认 Tenant 作用域，也不看是否向租户开放
        if (ReportService.IsPlatform(side))
        {
            if (scope == ReportScope.Tenant)
            {
                return Error.Validation(ReportingErrors.ScopeInvalid, ReportingMessages.ScopeInvalid);
            }

            var global = await FindAsync(TenantIds.Platform, code, cancellationToken).ConfigureAwait(false);
            return global is null ? NoUsable(code, scope) : (global, ReportScope.Global);
        }

        // 租户一侧先取自己的：Tenant 找不到就到此为止，Auto 再往下找全局的
        if (scope != ReportScope.Global)
        {
            var own = await FindAsync(side, code, cancellationToken).ConfigureAwait(false);
            if (own is not null)
            {
                return (own, ReportScope.Tenant);
            }

            if (scope == ReportScope.Tenant)
            {
                return NoUsable(code, scope);
            }
        }

        // 全局报表要向租户开放才给，没开放的与不存在同样处理
        var shared = await FindAsync(TenantIds.Platform, code, cancellationToken).ConfigureAwait(false);
        return shared is { AllowTenantUse: true } ? (shared, ReportScope.Global) : NoUsable(code, scope);
    }

    /// <summary>
    /// 失效一张报表在缓存里的那一项
    /// </summary>
    /// <param name="cache">共享缓存</param>
    /// <param name="report">报表（编码与所属一侧不会变）</param>
    /// <param name="cancellationToken">取消令牌</param>
    public static ValueTask InvalidateAsync(ISharedCache cache, SysReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        return CacheInvalidation.RemoveAsync(cache, KeyOf(report.OwnerTenantId, report.ReportCode), cancellationToken);
    }

    /// <summary>
    /// 某一侧某编码在缓存里的键
    /// </summary>
    /// <param name="side">侧（租户 ID，平台为 <c>platform</c>）</param>
    /// <param name="code">报表编码</param>
    /// <returns>缓存键</returns>
    private static CacheKey KeyOf(string side, string code) => new($"reporting:reports:{side}:{code}");

    /// <summary>
    /// 没有可查看的报表的错误
    /// </summary>
    /// <param name="code">报表编码</param>
    /// <param name="scope">请求的作用域</param>
    /// <returns><c>REPORTING_NOTFOUND_002</c></returns>
    private static Error NoUsable(string code, ReportScope scope)
        => Error.NotFound(ReportingErrors.NoUsableReport, ReportingMessages.NoUsableReport, MessageArguments.Of(("code", code), ("scope", scope.ToString())));

    /// <summary>
    /// 某一侧某编码的可查看报表
    /// </summary>
    /// <remarks>
    /// 缓存值是报表的 JSON，没有即空串
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="code">报表编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可查看的报表；没有为 <see langword="null"/></returns>
    private async ValueTask<CachedReport?> FindAsync(string side, string code, CancellationToken cancellationToken)
    {
        var raw = await cache.GetOrCreateAsync(KeyOf(side, code), ct => LoadAsync(side, code, ct), CacheEntryOptions.Expires(CacheTimeToLive), cancellationToken).ConfigureAwait(false);
        return raw.Length == 0 ? null : JsonSerializer.Deserialize(raw, ReportingJsonContext.Default.CachedReport);
    }

    /// <summary>
    /// 读库取可查看的报表，写成缓存值
    /// </summary>
    /// <remarks>
    /// 只认启用且发布过的报表，定义取它最新发布的那一版
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="code">报表编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>报表的 JSON；没有为空串</returns>
    private async ValueTask<string> LoadAsync(string side, string code, CancellationToken cancellationToken)
    {
        var rows = await reports.ListAsync(
            EntityQuery.All<SysReport>().Where(new Specification<SysReport>(r => r.OwnerTenantId == side && r.ReportCode == code && r.Status == ReportStatus.Active && r.PublishedVersion > 0)).Page(0, 1),
            cancellationToken).ConfigureAwait(false);
        // 没有也交回空串让它进缓存，下次不再读库
        if (rows.Count == 0)
        {
            return string.Empty;
        }

        var report = rows[0];
        var published = report.PublishedVersion;
        var reportId = report.Id;
        // 报表行上的版本号必然对得上一行版本（发布时两行一起写），对不上是数据坏了，直接抛出
        var snapshot = await versions.ListAsync(
            EntityQuery.All<SysReportVersion>().Where(new Specification<SysReportVersion>(v => v.ReportId == reportId && v.Version == published)).Page(0, 1),
            cancellationToken).ConfigureAwait(false);
        return snapshot.Count == 0
            ? throw new InvalidOperationException($"Report '{report.ReportCode}' points to version {published}, which does not exist.")
            : JsonSerializer.Serialize(CachedReport.From(report, snapshot[0]), ReportingJsonContext.Default.CachedReport);
    }
}

/// <summary>
/// 缓存里的一张可查看报表
/// </summary>
/// <param name="Id">报表 ID</param>
/// <param name="ReportCode">报表编码</param>
/// <param name="ReportName">报表名称</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="BodyType">主体种类</param>
/// <param name="RefreshSeconds">大屏刷新间隔（秒）</param>
/// <param name="AllowTenantUse">全局报表是否向租户开放</param>
/// <param name="Version">发布的版本号</param>
/// <param name="ReportJson">发布的报表定义 JSON</param>
/// <param name="DatasetCodes">用到的数据集编码（逗号分隔）</param>
/// <param name="PublishedAt">发布时间（UTC）</param>
public sealed record CachedReport(
    Guid Id,
    string ReportCode,
    string ReportName,
    string? CategoryCode,
    ReportBodyType BodyType,
    int? RefreshSeconds,
    bool AllowTenantUse,
    int Version,
    string ReportJson,
    string? DatasetCodes,
    DateTimeOffset PublishedAt)
{
    /// <summary>
    /// 从报表与它的版本投影
    /// </summary>
    /// <param name="report">报表</param>
    /// <param name="version">最新发布的版本</param>
    public static CachedReport From(SysReport report, SysReportVersion version)
    {
        ArgumentNullException.ThrowIfNull(report);
        ArgumentNullException.ThrowIfNull(version);
        return new(report.Id, report.ReportCode, report.ReportName, report.CategoryCode, report.PublishedBodyType ?? report.BodyType, report.RefreshSeconds, report.AllowTenantUse, version.Version, version.ReportJson, report.PublishedDatasetCodes, version.CreatedAt);
    }
}
