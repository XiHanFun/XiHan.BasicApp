// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;

namespace XiHan.BasicApp.Access.Domain.Entities;

/// <summary>
/// 角色或用户在一个业务维度上允许的一个键
/// </summary>
/// <remarks>
/// 平台库实体，随角色或用户覆盖分侧；某个主体在某个维度上没有行即这个维度不受它限制。随角色与用户覆盖整体替换
/// </remarks>
[SugarTable(TableName = "sys_data_scope_dimension_value", TableDescription = "角色或用户在一个数据范围维度上允许的一个键（平台库实体，随角色或用户覆盖分侧）")]
[SugarIndex("ux_sys_data_scope_dimension_value_owner_subject_dimension_key", nameof(OwnerTenantId), OrderByType.Asc, nameof(SubjectKind), OrderByType.Asc, nameof(SubjectId), OrderByType.Asc, nameof(Dimension), OrderByType.Asc, nameof(ValueKey), OrderByType.Asc, true)]
public sealed class SysDataScopeDimensionValue : AppRecord, IOwnedByTenant
{
    /// <inheritdoc />
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 主体的种类
    /// </summary>
    [SugarColumn(ColumnName = "subject_kind", IsNullable = false, ColumnDescription = "主体的种类：1 角色、2 用户")]
    public DataScopeSubjectKind SubjectKind { get; set; }

    /// <summary>
    /// 主体（角色或用户主键）
    /// </summary>
    [SugarColumn(ColumnName = "subject_id", IsNullable = false, ColumnDescription = "主体（角色或用户主键）")]
    public Guid SubjectId { get; set; }

    /// <summary>
    /// 维度编码
    /// </summary>
    [SugarColumn(ColumnName = "dimension", Length = 64, IsNullable = false, ColumnDescription = "维度编码")]
    public string Dimension { get; set; } = string.Empty;

    /// <summary>
    /// 允许的键
    /// </summary>
    [SugarColumn(ColumnName = "value_key", Length = 128, IsNullable = false, ColumnDescription = "允许的键")]
    public string ValueKey { get; set; } = string.Empty;
}

/// <summary>
/// 数据范围维度取值的主体种类
/// </summary>
public enum DataScopeSubjectKind
{
    /// <summary>
    /// 角色
    /// </summary>
    Role = 1,

    /// <summary>
    /// 用户（用户级数据范围覆盖）
    /// </summary>
    User = 2,
}
