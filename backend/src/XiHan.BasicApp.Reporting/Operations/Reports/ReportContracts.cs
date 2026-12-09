// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Reporting.Domain.Entities;
using XiHan.BasicApp.Reporting.Domain.Services;

namespace XiHan.BasicApp.Reporting.Operations.Reports;

/// <summary>
/// 报表的列表项
/// </summary>
/// <remarks>
/// 不带草稿 JSON（列表只要元数据）
/// </remarks>
/// <param name="Id">主键</param>
/// <param name="IsGlobal">是否为平台全局报表</param>
/// <param name="ReportCode">报表编码</param>
/// <param name="ReportName">报表名称</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="BodyType">草稿的主体种类</param>
/// <param name="DraftDirty">草稿比最新版本有改动</param>
/// <param name="PublishedVersion">最新发布的版本号，0 是没发布过</param>
/// <param name="RefreshSeconds">数据大屏的刷新间隔（秒）</param>
/// <param name="AllowTenantUse">全局报表是否向租户开放</param>
/// <param name="Status">状态</param>
/// <param name="Order">排序号</param>
/// <param name="Remark">备注</param>
/// <param name="ConcurrencyStamp">并发戳：修改、发布、恢复与启停时原样交回</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
/// <param name="ModifiedAt">修改时间（UTC）</param>
public sealed record ReportResponse(
    Guid Id,
    bool IsGlobal,
    string ReportCode,
    string ReportName,
    string? CategoryCode,
    ReportBodyType BodyType,
    bool DraftDirty,
    int PublishedVersion,
    int? RefreshSeconds,
    bool AllowTenantUse,
    ReportStatus Status,
    int Order,
    string? Remark,
    string ConcurrencyStamp,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="report">报表</param>
    public static ReportResponse From(SysReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new ReportResponse(
            report.Id,
            ReportService.IsPlatform(report.OwnerTenantId),
            report.ReportCode,
            report.ReportName,
            report.CategoryCode,
            report.BodyType,
            report.DraftDirty,
            report.PublishedVersion,
            report.RefreshSeconds,
            report.AllowTenantUse,
            report.Status,
            report.Order,
            report.Remark,
            report.ConcurrencyStamp,
            report.CreatedAt,
            report.ModifiedAt);
    }
}

/// <summary>
/// 报表的详情
/// </summary>
/// <param name="Id">主键</param>
/// <param name="IsGlobal">是否为平台全局报表</param>
/// <param name="ReportCode">报表编码</param>
/// <param name="ReportName">报表名称</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="BodyType">草稿的主体种类</param>
/// <param name="DraftJson">草稿报表定义 JSON</param>
/// <param name="DraftDirty">草稿比最新版本有改动</param>
/// <param name="PublishedVersion">最新发布的版本号，0 是没发布过</param>
/// <param name="RefreshSeconds">数据大屏的刷新间隔（秒）</param>
/// <param name="AllowTenantUse">全局报表是否向租户开放</param>
/// <param name="Status">状态</param>
/// <param name="Order">排序号</param>
/// <param name="Remark">备注</param>
/// <param name="ConcurrencyStamp">并发戳：修改、发布、恢复与启停时原样交回</param>
/// <param name="CreatedAt">创建时间（UTC）</param>
/// <param name="ModifiedAt">修改时间（UTC）</param>
public sealed record ReportDetailResponse(
    Guid Id,
    bool IsGlobal,
    string ReportCode,
    string ReportName,
    string? CategoryCode,
    ReportBodyType BodyType,
    string DraftJson,
    bool DraftDirty,
    int PublishedVersion,
    int? RefreshSeconds,
    bool AllowTenantUse,
    ReportStatus Status,
    int Order,
    string? Remark,
    string ConcurrencyStamp,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="report">报表</param>
    public static ReportDetailResponse From(SysReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return new ReportDetailResponse(
            report.Id,
            ReportService.IsPlatform(report.OwnerTenantId),
            report.ReportCode,
            report.ReportName,
            report.CategoryCode,
            report.BodyType,
            report.DraftJson,
            report.DraftDirty,
            report.PublishedVersion,
            report.RefreshSeconds,
            report.AllowTenantUse,
            report.Status,
            report.Order,
            report.Remark,
            report.ConcurrencyStamp,
            report.CreatedAt,
            report.ModifiedAt);
    }
}

/// <summary>
/// 报表的一个发布版本
/// </summary>
/// <remarks>
/// 不带定义 JSON；恢复时按版本号取
/// </remarks>
/// <param name="Id">版本 ID</param>
/// <param name="Version">版本号</param>
/// <param name="Note">发布说明</param>
/// <param name="IsCurrent">是否为最新发布的版本</param>
/// <param name="CreatedAt">发布时间（UTC）</param>
/// <param name="CreatedBy">发布人（主体 ID）</param>
public sealed record ReportVersionResponse(Guid Id, int Version, string? Note, bool IsCurrent, DateTimeOffset CreatedAt, string? CreatedBy);

/// <summary>
/// 报表的版本列表
/// </summary>
/// <param name="Items">版本，新的在前</param>
public sealed record ReportVersionsResponse(IReadOnlyList<ReportVersionResponse> Items);

/// <summary>
/// 报表目录里的一张报表
/// </summary>
/// <param name="Id">报表 ID</param>
/// <param name="ReportCode">报表编码</param>
/// <param name="ReportName">报表名称</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="BodyType">最新版本的主体种类</param>
/// <param name="RefreshSeconds">数据大屏的刷新间隔（秒）</param>
/// <param name="IsGlobal">是否为平台全局报表</param>
/// <param name="Version">最新发布的版本号</param>
/// <param name="Order">排序号</param>
public sealed record ReportCatalogItemResponse(Guid Id, string ReportCode, string ReportName, string? CategoryCode, ReportBodyType BodyType, int? RefreshSeconds, bool IsGlobal, int Version, int Order);

/// <summary>
/// 报表目录
/// </summary>
/// <param name="Items">报表，按排序号再按名称</param>
public sealed record ReportCatalogResponse(IReadOnlyList<ReportCatalogItemResponse> Items);

/// <summary>
/// 按编码解析出的报表
/// </summary>
/// <param name="Id">报表 ID</param>
/// <param name="ReportCode">报表编码</param>
/// <param name="ReportName">报表名称</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="BodyType">主体种类</param>
/// <param name="RefreshSeconds">数据大屏的刷新间隔（秒）</param>
/// <param name="Version">发布的版本号</param>
/// <param name="ReportJson">发布的报表定义 JSON</param>
/// <param name="RequestedScope">请求的作用域</param>
/// <param name="ResolvedScope">实际命中的作用域：<c>Tenant</c> 或 <c>Global</c></param>
/// <param name="PublishedAt">发布时间（UTC）</param>
public sealed record ResolvedReportResponse(
    Guid Id,
    string ReportCode,
    string ReportName,
    string? CategoryCode,
    ReportBodyType BodyType,
    int? RefreshSeconds,
    int Version,
    string ReportJson,
    ReportScope RequestedScope,
    ReportScope ResolvedScope,
    DateTimeOffset PublishedAt);

/// <summary>
/// 报表编码的文法
/// </summary>
/// <remarks>
/// 不含空白，不超过 100 个字符
/// </remarks>
public static class ReportCodes
{
    /// <summary>
    /// 编码的正则
    /// </summary>
    public const string Pattern = "^\\S+$";
}

/// <summary>
/// <c>reports.get</c> 与 <c>reports.list-versions</c> 的请求
/// </summary>
/// <param name="Id">报表 ID</param>
public sealed record ReportIdRequest(Guid Id);

/// <summary>
/// <c>reports.create</c> 的请求
/// </summary>
/// <remarks>
/// 写在调用方这一侧（平台即全局报表），不传作用域；新建的是草稿，发布后才能查看
/// </remarks>
/// <param name="ReportCode">报表编码（本侧唯一、创建后不可改）</param>
/// <param name="ReportName">报表名称</param>
/// <param name="DraftJson">草稿报表定义 JSON</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="RefreshSeconds">数据大屏的刷新间隔（秒），为空即不自动刷新</param>
/// <param name="AllowTenantUse">全局报表是否向租户开放（租户报表忽略）</param>
/// <param name="Status">初始状态</param>
/// <param name="Order">排序号</param>
/// <param name="Remark">备注</param>
public sealed record CreateReportRequest(
    [Required, StringLength(100, MinimumLength = 1), RegularExpression(ReportCodes.Pattern)] string ReportCode,
    [Required, StringLength(100, MinimumLength = 1)] string ReportName,
    [Required] string DraftJson,
    [StringLength(100)] string? CategoryCode = null,
    [Range(10, 3600)] int? RefreshSeconds = null,
    bool AllowTenantUse = false,
    ReportStatus Status = ReportStatus.Active,
    [Range(0, int.MaxValue)] int Order = 0,
    [StringLength(500)] string? Remark = null);

/// <summary>
/// <c>reports.update</c> 的请求
/// </summary>
/// <remarks>
/// 编码不可改；保存的是草稿，已发布的版本不变。并发戳与当前的不同即冲突（框架仓储判定）
/// </remarks>
/// <param name="Id">报表 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="ReportName">报表名称</param>
/// <param name="DraftJson">草稿报表定义 JSON</param>
/// <param name="CategoryCode">分类编码</param>
/// <param name="RefreshSeconds">数据大屏的刷新间隔（秒），为空即不自动刷新</param>
/// <param name="AllowTenantUse">全局报表是否向租户开放（租户报表忽略）</param>
/// <param name="Order">排序号</param>
/// <param name="Remark">备注</param>
public sealed record UpdateReportRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp,
    [Required, StringLength(100, MinimumLength = 1)] string ReportName,
    [Required] string DraftJson,
    [StringLength(100)] string? CategoryCode = null,
    [Range(10, 3600)] int? RefreshSeconds = null,
    bool AllowTenantUse = false,
    [Range(0, int.MaxValue)] int Order = 0,
    [StringLength(500)] string? Remark = null);

/// <summary>
/// <c>reports.publish</c> 的请求
/// </summary>
/// <param name="Id">报表 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="Note">发布说明</param>
public sealed record PublishReportRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp,
    [StringLength(500)] string? Note = null);

/// <summary>
/// <c>reports.restore-version</c> 的请求
/// </summary>
/// <param name="Id">报表 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="Version">要抄回草稿的版本号</param>
public sealed record RestoreReportVersionRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp,
    [Range(1, int.MaxValue)] int Version);

/// <summary>
/// <c>reports.set-status</c> 的请求
/// </summary>
/// <param name="Id">报表 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
/// <param name="Status">目标状态</param>
/// <param name="Remark">操作备注：给了即替换备注，不给保留原备注</param>
public sealed record SetReportStatusRequest(
    Guid Id,
    [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp,
    ReportStatus Status,
    [StringLength(500)] string? Remark = null);

/// <summary>
/// <c>reports.delete</c> 的请求：集合入参
/// </summary>
/// <param name="Ids">报表 ID，1 到 100 个</param>
public sealed record ReportIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);

/// <summary>
/// <c>reports.browse</c> 的请求
/// </summary>
/// <param name="CategoryCode">只列这个分类的</param>
/// <param name="BodyType">只列这种主体的（数据大屏传 <c>Dashboard</c>）</param>
public sealed record BrowseReportsRequest([StringLength(100)] string? CategoryCode = null, ReportBodyType? BodyType = null);

/// <summary>
/// <c>reports.resolve</c> 的请求
/// </summary>
/// <param name="ReportCode">报表编码</param>
/// <param name="Scope">作用域，缺省自动</param>
public sealed record ResolveReportRequest(
    [Required, StringLength(100, MinimumLength = 1), RegularExpression(ReportCodes.Pattern)] string ReportCode,
    ReportScope Scope = ReportScope.Auto);
