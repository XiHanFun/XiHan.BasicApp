// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.AI.Domain.Entities;

namespace XiHan.BasicApp.AI.Operations.McpTools;

/// <summary>
/// 外部工具
/// </summary>
/// <remarks>
/// 说明与参数格式就是模型会看到的那一份
/// </remarks>
/// <param name="Id">主键</param>
/// <param name="ServerId">所属服务的主键</param>
/// <param name="Name">给模型用的工具名</param>
/// <param name="RemoteName">对方的工具名</param>
/// <param name="Description">说明，对方的原文</param>
/// <param name="InputSchema">参数格式（JSON Schema 文本）</param>
/// <param name="IsReadOnly">对方是否声明只读；没声明的可能会改数据</param>
/// <param name="IsApproved">是否放行</param>
/// <param name="ConcurrencyStamp">并发戳：放行时原样交回</param>
public sealed record McpToolResponse(
    Guid Id,
    Guid ServerId,
    string Name,
    string RemoteName,
    string? Description,
    string InputSchema,
    bool IsReadOnly,
    bool IsApproved,
    string ConcurrencyStamp)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="tool">外部工具</param>
    /// <returns>响应</returns>
    public static McpToolResponse From(SysAiMcpTool tool)
    {
        ArgumentNullException.ThrowIfNull(tool);
        return new McpToolResponse(tool.Id, tool.ServerId, tool.Name, tool.RemoteName, tool.Description, tool.InputSchema, tool.IsReadOnly, tool.IsApproved, tool.ConcurrencyStamp);
    }
}

/// <summary>
/// 要放行或收回的一个工具
/// </summary>
/// <param name="Id">工具 ID</param>
/// <param name="ConcurrencyStamp">读到的并发戳</param>
public sealed record McpToolApprovalItem(Guid Id, [Required, StringLength(64, MinimumLength = 1)] string ConcurrencyStamp);

/// <summary>
/// <c>mcp-tools.set-approval</c> 的请求：集合入参
/// </summary>
/// <param name="Items">工具，1 到 100 个</param>
/// <param name="Approved">放行为真，收回为假</param>
public sealed record SetMcpToolApprovalRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<McpToolApprovalItem> Items, bool Approved);
