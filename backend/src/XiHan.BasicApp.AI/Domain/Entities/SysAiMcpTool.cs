// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.AI.Domain.Entities;

/// <summary>
/// 外部 MCP 服务的工具
/// </summary>
/// <remarks>
/// 从外部服务拉取的工具存一份在这里：助手页面与回复都不必先连对方，对方掉线也能照常编辑
/// 逐个放行，拉下来缺省不放行；给模型看的是放行时的这一份说明与参数，再次拉取时变了就退回未放行，免得放行之后被悄悄换掉
/// 对方不再提供的工具拉取时直接删掉，所以不软删除；助手里勾着它的名字，回复时跳过
/// 只读是对方自己声明的，只用来提醒，不当作保证
/// </remarks>
[SugarTable(TableName = "sys_ai_mcp_tool", TableDescription = "外部 MCP 服务的工具")]
[SugarIndex("ux_sys_ai_mcp_tool_name", nameof(Name), OrderByType.Asc, true)]
[SugarIndex("ix_sys_ai_mcp_tool_server_id", nameof(ServerId), OrderByType.Asc)]
public sealed class SysAiMcpTool : AppEntity
{
    /// <summary>
    /// 说明的字符上限
    /// </summary>
    /// <remarks>
    /// 有的模型接口只收这么长，超过即整个请求失败；存的就是截过的，放行的人看到的与模型看到的一样
    /// </remarks>
    public const int MaxDescriptionLength = 1024;

    /// <summary>
    /// 对方工具名的字符上限
    /// </summary>
    public const int MaxRemoteNameLength = 200;

    /// <summary>
    /// 所属服务的主键
    /// </summary>
    [SugarColumn(ColumnName = "server_id", IsNullable = false, ColumnDescription = "所属服务的主键")]
    public Guid ServerId { get; set; }

    /// <summary>
    /// 给模型用的工具名
    /// </summary>
    /// <remarks>
    /// <c>服务编码__工具名</c>，至多 64 个字符，只有字母、数字、<c>_</c> 与 <c>-</c>
    /// </remarks>
    [SugarColumn(ColumnName = "name", Length = 64, IsNullable = false, ColumnDescription = "给模型用的工具名")]
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// 对方的工具名
    /// </summary>
    [SugarColumn(ColumnName = "remote_name", Length = MaxRemoteNameLength, IsNullable = false, ColumnDescription = "对方的工具名")]
    public string RemoteName { get; set; } = string.Empty;

    /// <summary>
    /// 说明
    /// </summary>
    [SugarColumn(ColumnName = "description", Length = MaxDescriptionLength, IsNullable = true, ColumnDescription = "说明")]
    public string? Description { get; set; }

    /// <summary>
    /// 参数格式（JSON Schema）
    /// </summary>
    [SugarColumn(ColumnName = "input_schema", IsNullable = false, ColumnDescription = "参数格式（JSON Schema）")]
    [LongText]
    public string InputSchema { get; set; } = "{}";

    /// <summary>
    /// 对方是否声明只读
    /// </summary>
    [SugarColumn(ColumnName = "is_read_only", IsNullable = false, ColumnDescription = "对方是否声明只读")]
    public bool IsReadOnly { get; set; }

    /// <summary>
    /// 是否放行
    /// </summary>
    [SugarColumn(ColumnName = "is_approved", IsNullable = false, ColumnDescription = "是否放行")]
    public bool IsApproved { get; set; }
}
