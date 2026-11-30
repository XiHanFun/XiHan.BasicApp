// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Access.Domain.Entities;

/// <summary>
/// 二次验证规则（平台库目录实体）
/// </summary>
/// <remarks>
/// 运营给某个操作额外要求二次验证、或把代码声明的有效期缩短：代码里 <c>[Operation(StepUpMaxAge = …)]</c> 是下限，这张表只能加严，生效的有效期取两者较小的，比代码长的规则保存时即拒绝
/// 平台库、不分侧：只在平台侧管理，作用于所有租户与平台的调用——敏感操作要不要再验证一次是平台的安全基线，租户不能自己放松也不必各配一份
/// 按操作 ID 引用、不指向权限码：同一个权限码可以挂在读和写两个操作上，二次验证只该拦写的那个
/// 同一个操作只有一条，是部分唯一索引，软删除后可以重建
/// 每个调用都要查，所以全部规则（条数很少）放共享缓存 60 秒，写入后在工作单元结束时失效
/// </remarks>
[SugarTable(TableName = "sys_step_up_rule", TableDescription = "二次验证规则（平台库目录实体）")]
[EntityIndex(nameof(OperationId), IsUnique = true, Name = "ux_sys_step_up_rule_operation_id")]
public sealed class SysStepUpRule : AppAuditedEntity
{
    /// <summary>
    /// 有效期的下限（秒）
    /// </summary>
    /// <remarks>
    /// 再短的话，验证完重放原调用之前就可能过期
    /// </remarks>
    public const int MinMaxAge = 30;

    /// <summary>
    /// 有效期的上限（秒）
    /// </summary>
    public const int MaxMaxAge = 86_400;

    /// <summary>
    /// 操作 ID（如 <c>users.delete</c>）
    /// </summary>
    [SugarColumn(ColumnName = "operation_id", Length = 128, IsNullable = false, ColumnDescription = "操作 ID（如 users.delete）")]
    public string OperationId { get; set; } = string.Empty;

    /// <summary>
    /// 有效期（秒）：最近一次认证距今超过它即要求再验证
    /// </summary>
    [SugarColumn(ColumnName = "max_age", IsNullable = false, ColumnDescription = "有效期（秒）：最近一次认证距今超过它即要求再验证")]
    public int MaxAge { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 512, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}
