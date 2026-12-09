// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Reporting.Domain.Entities;

/// <summary>
/// 报表的发布版本（平台库实体，不实现 <c>IMultiTenant</c>）
/// </summary>
/// <remarks>
/// 发布时把草稿冻成一行，之后不再改；版本号按报表从 1 递增。属主与报表相同，按 <see cref="OwnerTenantId"/> 分侧
/// 恢复版本是把它的 JSON 抄回草稿，不改这一行；报表删除后版本留着，但报表读不到了，版本也读不到
/// </remarks>
[SugarTable(TableName = "sys_report_version", TableDescription = "报表的发布版本（平台库实体，不实现 IMultiTenant）")]
[SugarIndex("ux_sys_report_version_report_id_version", nameof(ReportId), OrderByType.Asc, nameof(Version), OrderByType.Asc, true)]
public sealed class SysReportVersion : AppRecord, IOwnedByTenant
{
    /// <summary>
    /// 报表 ID
    /// </summary>
    [SugarColumn(ColumnName = "report_id", IsNullable = false, ColumnDescription = "报表 ID")]
    public Guid ReportId { get; set; }

    /// <inheritdoc />
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 版本号
    /// </summary>
    /// <remarks>
    /// 从 1 递增，报表内唯一
    /// </remarks>
    [SugarColumn(ColumnName = "version", IsNullable = false, ColumnDescription = "版本号")]
    public int Version { get; set; }

    /// <summary>
    /// 发布时的报表定义 JSON
    /// </summary>
    [SugarColumn(ColumnName = "report_json", IsNullable = false, ColumnDescription = "发布时的报表定义 JSON")]
    [LongText]
    public string ReportJson { get; set; } = string.Empty;

    /// <summary>
    /// 发布说明
    /// </summary>
    [SugarColumn(ColumnName = "note", Length = 512, IsNullable = true, ColumnDescription = "发布说明")]
    public string? Note { get; set; }
}
