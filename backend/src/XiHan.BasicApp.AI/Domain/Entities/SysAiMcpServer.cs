// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.AI.Domain.Entities;

/// <summary>
/// 外部 MCP 服务
/// </summary>
/// <remarks>
/// 别的系统提供的 MCP 服务，助手经它调用外部工具；只在平台一侧配置、落平台库
/// 只支持网址加固定密钥：不在服务器上启动本地程序，那等于让后台配置能在服务器上执行命令
/// 对方只认这把密钥，不知道是谁在问，每个人看到的都是同一份数据：<see cref="AllowTenants"/> 缺省关，另有权限码管哪些人能用
/// <see cref="Code"/> 是工具名的前缀，助手按工具名引用，所以建后不可改；被助手勾选着的服务不能删
/// 密钥经 <c>ISecretProtector</c> 加密存储、响应里不回显；改了地址要重新填，工具也退回未放行
/// </remarks>
[SugarTable(TableName = "sys_ai_mcp_server", TableDescription = "外部 MCP 服务")]
[EntityIndex(nameof(Code), IsUnique = true, Name = "ux_sys_ai_mcp_server_code")]
public sealed class SysAiMcpServer : AppAuditedEntity
{
    /// <summary>
    /// 编码
    /// </summary>
    /// <remarks>
    /// 小写字母或数字开头，只有小写字母、数字与 <c>-</c>；没有下划线，与工具名之间的两个下划线才分得清
    /// </remarks>
    [SugarColumn(ColumnName = "code", Length = 32, IsNullable = false, ColumnDescription = "编码")]
    public string Code { get; set; } = string.Empty;

    /// <summary>
    /// 名称
    /// </summary>
    [SugarColumn(ColumnName = "name", Length = 200, IsNullable = false, ColumnDescription = "名称")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 地址
    /// </summary>
    /// <remarks>
    /// 绝对的 http 或 https 地址
    /// </remarks>
    [SugarColumn(ColumnName = "endpoint", Length = 500, IsNullable = false, ColumnDescription = "地址")]
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>
    /// 密钥放在哪
    /// </summary>
    [SugarColumn(ColumnName = "authentication", IsNullable = false, ColumnDescription = "密钥放在哪")]
    public McpAuthentication Authentication { get; set; }

    /// <summary>
    /// 请求头或地址参数的名字
    /// </summary>
    /// <remarks>
    /// 只有放在自定义请求头或地址参数里时才有
    /// </remarks>
    [SugarColumn(ColumnName = "parameter_name", Length = 100, IsNullable = true, ColumnDescription = "请求头或地址参数的名字")]
    public string? ParameterName { get; set; }

    /// <summary>
    /// 密钥（密文）
    /// </summary>
    [SugarColumn(ColumnName = "secret", Length = 2000, IsNullable = true, ColumnDescription = "密钥（密文）")]
    public string? Secret { get; set; }

    /// <summary>
    /// 单次调用超时（秒）
    /// </summary>
    [SugarColumn(ColumnName = "timeout_seconds", IsNullable = false, ColumnDescription = "单次调用超时（秒）")]
    public int TimeoutSeconds { get; set; } = 30;

    /// <summary>
    /// 是否开放给租户
    /// </summary>
    [SugarColumn(ColumnName = "allow_tenants", IsNullable = false, ColumnDescription = "是否开放给租户")]
    public bool AllowTenants { get; set; }

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public AiStatus Status { get; set; } = AiStatus.Active;

    /// <summary>
    /// 上次拉取工具的时间
    /// </summary>
    /// <remarks>
    /// 只记成功的；为空即还没拉取过
    /// </remarks>
    [SugarColumn(ColumnName = "synced_at", IsNullable = true, ColumnDescription = "上次拉取工具的时间")]
    public DateTimeOffset? SyncedAt { get; set; }

    /// <summary>
    /// 排序号
    /// </summary>
    [SugarColumn(ColumnName = "order", IsNullable = false, ColumnDescription = "排序号")]
    public int Order { get; set; }

    /// <summary>
    /// 备注
    /// </summary>
    [SugarColumn(ColumnName = "remark", Length = 500, IsNullable = true, ColumnDescription = "备注")]
    public string? Remark { get; set; }
}

/// <summary>
/// 外部 MCP 服务的密钥放在哪
/// </summary>
public enum McpAuthentication
{
    /// <summary>
    /// 不需要密钥
    /// </summary>
    None = 0,

    /// <summary>
    /// <c>Authorization: Bearer</c> 请求头
    /// </summary>
    Bearer = 1,

    /// <summary>
    /// 自定义请求头
    /// </summary>
    Header = 2,

    /// <summary>
    /// 地址参数
    /// </summary>
    Query = 3,
}
