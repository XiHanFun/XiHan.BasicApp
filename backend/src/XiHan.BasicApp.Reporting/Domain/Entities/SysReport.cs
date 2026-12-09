// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Reporting.Domain.Entities;

/// <summary>
/// 报表（平台库实体，不实现 <c>IMultiTenant</c>）
/// </summary>
/// <remarks>
/// 全局报表与租户私有报表放在同一张平台库表里、按 <see cref="OwnerTenantId"/> 分侧（<c>platform</c> 即全局），独立库的租户也读写平台库里的这张表；按编码解析时租户先找自己的、没有再退到开放的全局报表
/// 编码在所属一侧唯一、创建后不可改，部分唯一索引让删掉后同编码可以重建；全局报表要显式向租户开放（<see cref="AllowTenantUse"/>）才对租户可见，租户私有报表这一项恒为否
/// 设计器保存的是草稿（<see cref="DraftJson"/>），发布把草稿冻成新的 <see cref="SysReportVersion"/>，查看只用最新发布的版本；<see cref="PublishedBodyType"/> 与 <see cref="PublishedDatasetCodes"/> 描述那个版本，目录按后者筛掉调用方取不了数的报表
/// 只有停用的报表能删（软删除），版本留着但不再能读到；并发戳参与修改、发布与启停的乐观并发
/// </remarks>
[SugarTable(TableName = "sys_report", TableDescription = "报表（平台库实体，不实现 IMultiTenant）")]
[EntityIndex(nameof(OwnerTenantId), nameof(ReportCode), IsUnique = true, Name = "ux_sys_report_owner_tenant_id_report_code")]
public sealed class SysReport : AppAuditedEntity, IOwnedByTenant
{
    /// <inheritdoc />
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 报表编码
    /// </summary>
    /// <remarks>
    /// 不含空白、不超过 100 个字符，所属一侧内唯一，创建后不可改
    /// </remarks>
    [SugarColumn(ColumnName = "report_code", Length = 512, IsNullable = false, ColumnDescription = "报表编码")]
    public string ReportCode { get; set; } = string.Empty;

    /// <summary>
    /// 报表名称
    /// </summary>
    [SugarColumn(ColumnName = "report_name", Length = 512, IsNullable = false, ColumnDescription = "报表名称")]
    public string ReportName { get; set; } = string.Empty;

    /// <summary>
    /// 分类编码
    /// </summary>
    /// <remarks>
    /// 内建平台字典 <c>reporting.report-categories</c> 的项编码，为空即未分类；写入时须是启用的项
    /// </remarks>
    [SugarColumn(ColumnName = "category_code", Length = 512, IsNullable = true, ColumnDescription = "分类编码")]
    public string? CategoryCode { get; set; }

    /// <summary>
    /// 主体种类
    /// </summary>
    /// <remarks>
    /// 保存草稿时从报表定义的 <c>body.type</c> 取，列表与数据大屏按它筛
    /// </remarks>
    [SugarColumn(ColumnName = "body_type", IsNullable = false, ColumnDescription = "主体种类")]
    public ReportBodyType BodyType { get; set; }

    /// <summary>
    /// 草稿报表定义 JSON
    /// </summary>
    /// <remarks>
    /// 大文本；保存时核对结构与数据集，其余设计内容原样保存
    /// </remarks>
    [SugarColumn(ColumnName = "draft_json", IsNullable = false, ColumnDescription = "草稿报表定义 JSON")]
    [LongText]
    public string DraftJson { get; set; } = string.Empty;

    /// <summary>
    /// 草稿比最新版本有改动
    /// </summary>
    /// <remarks>
    /// 保存草稿时与最新版本比较置位，发布与恢复版本后重算
    /// </remarks>
    [SugarColumn(ColumnName = "draft_dirty", IsNullable = false, ColumnDescription = "草稿比最新版本有改动")]
    public bool DraftDirty { get; set; } = true;

    /// <summary>
    /// 最新发布的版本号
    /// </summary>
    /// <remarks>
    /// 0 是没发布过；查看与解析只认它指向的版本
    /// </remarks>
    [SugarColumn(ColumnName = "published_version", IsNullable = false, ColumnDescription = "最新发布的版本号")]
    public int PublishedVersion { get; set; }

    /// <summary>
    /// 最新版本的主体种类
    /// </summary>
    /// <remarks>
    /// 没发布过为空；草稿改了主体种类不影响它，数据大屏按它挑看板报表
    /// </remarks>
    [SugarColumn(ColumnName = "published_body_type", IsNullable = true, ColumnDescription = "最新版本的主体种类")]
    public ReportBodyType? PublishedBodyType { get; set; }

    /// <summary>
    /// 最新版本用到的数据集编码
    /// </summary>
    /// <remarks>
    /// 逗号分隔、按编码排序；没发布过为空。报表中心与数据大屏的目录据此只列调用方能取全部数据集的报表
    /// </remarks>
    [SugarColumn(ColumnName = "published_dataset_codes", IsNullable = true, ColumnDescription = "最新版本用到的数据集编码")]
    [LongText]
    public string? PublishedDatasetCodes { get; set; }

    /// <summary>
    /// 数据大屏的刷新间隔（秒）
    /// </summary>
    /// <remarks>
    /// 10 到 3600，为空即不自动刷新；只对看板报表有意义
    /// </remarks>
    [SugarColumn(ColumnName = "refresh_seconds", IsNullable = true, ColumnDescription = "数据大屏的刷新间隔（秒）")]
    public int? RefreshSeconds { get; set; }

    /// <summary>
    /// 全局报表是否向租户开放
    /// </summary>
    /// <remarks>
    /// 租户私有报表恒为 <c>false</c>；开放时只能用两侧都有或租户一侧的数据集
    /// </remarks>
    [SugarColumn(ColumnName = "allow_tenant_use", IsNullable = false, ColumnDescription = "全局报表是否向租户开放")]
    public bool AllowTenantUse { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public ReportStatus Status { get; set; } = ReportStatus.Active;

    /// <summary>
    /// 排序号
    /// </summary>
    [SugarColumn(ColumnName = "order", IsNullable = false, ColumnDescription = "排序号")]
    public int Order { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}

/// <summary>
/// 报表主体的种类
/// </summary>
/// <remarks>
/// 与报表定义里 <c>body.type</c> 的四种取值对应；看板报表能上数据大屏
/// </remarks>
public enum ReportBodyType
{
    /// <summary>
    /// 明细表
    /// </summary>
    Table = 0,

    /// <summary>
    /// 分组报表
    /// </summary>
    Group = 1,

    /// <summary>
    /// 交叉表
    /// </summary>
    Crosstab = 2,

    /// <summary>
    /// 看板
    /// </summary>
    Dashboard = 3,
}

/// <summary>
/// 报表的启停状态
/// </summary>
/// <remarks>
/// 停用的报表解析不到、不进目录，只有停用的报表能删除
/// </remarks>
public enum ReportStatus
{
    /// <summary>
    /// 启用
    /// </summary>
    Active = 0,

    /// <summary>
    /// 停用
    /// </summary>
    Disabled = 1,
}
