// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Identity.Domain.Entities;

/// <summary>
/// 外部主体
/// </summary>
/// <remarks>
/// 一个外部组织（客户、合作方、供应商等，类别取自平台字典「外部主体类别」、按项编码引用），按侧分属平台或租户（平台库实体）
/// 账号经 <see cref="SysUser.ExternalPartyId"/> 挂进来，其中一个是主账号，其余是子账号：子账号的权限以主账号此刻持有的为上限；
/// 主体停用时它的账号一律不能登录与续期，主账号停用时子账号同样失效
/// </remarks>
[SugarTable(TableName = "sys_external_party", TableDescription = "外部主体（平台库实体，按侧分属）")]
[EntityIndex(nameof(OwnerTenantId), nameof(Code), IsUnique = true, Name = "ux_sys_external_party_owner_tenant_id_code")]
public sealed class SysExternalParty : AppAuditedEntity, IOwnedByTenant
{
    /// <inheritdoc />
    [SugarColumn(ColumnName = "owner_tenant_id", Length = 64, IsNullable = false, ColumnDescription = "属主租户 ID")]
    public string OwnerTenantId { get; set; } = string.Empty;

    /// <summary>
    /// 编码（本侧唯一）
    /// </summary>
    [SugarColumn(ColumnName = "code", Length = 64, IsNullable = false, ColumnDescription = "编码（本侧唯一）")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 128, IsNullable = false, ColumnDescription = "名称")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 类别（外部主体类别字典的项编码）
    /// </summary>
    [SugarColumn(ColumnName = "category", Length = 64, IsNullable = false, ColumnDescription = "类别（外部主体类别字典的项编码）")]
    public string Category { get; set; } = string.Empty;

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态：1 启用、2 停用")]
    public ExternalPartyStatus Status { get; set; } = ExternalPartyStatus.Active;

    /// <summary>
    /// 主账号
    /// </summary>
    [SugarColumn(ColumnName = "master_user_id", IsNullable = true, ColumnDescription = "主账号")]
    public Guid? MasterUserId { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}

/// <summary>
/// 外部主体的状态
/// </summary>
public enum ExternalPartyStatus
{
    /// <summary>
    /// 启用
    /// </summary>
    Active = 1,

    /// <summary>
    /// 停用
    /// </summary>
    Disabled = 2,
}
