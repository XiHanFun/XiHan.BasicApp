// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Auditing.Domain.Entities;

/// <summary>
/// 出站调用日志：本系统调第三方 HTTP 接口的记录
/// </summary>
/// <remarks>
/// 具名 <c>HttpClient</c> 挂上 Runtime 的出站调用日志处理器即记（第三方登录换令牌、AI 模型调用等），对接排障时看发出去的地址、状态码、耗时与正文摘要
/// 写入方经 Contracts 的 <c>IOutboundCallLog</c> 登记：调用里发起的归到这次调用的一侧、用户与 trace-id，链路时间线里与入站的日志排在一起；后台发起的落平台一侧
/// 地址的查询串与正文里的敏感字段在写入前已打码，正文只存截断后的摘要；分表、异步批量写入与只追加同其他分表日志（见 <see cref="AuditLogRecord"/>），另按目标主机与业务键建索引
/// </remarks>
[SugarTable(TableName = "sys_outbound_call_log_{year}{month}{day}", TableDescription = "出站调用日志：本系统调第三方 HTTP 接口的记录")]
[SplitTable(SplitType.Month)]
[SugarIndex("ix_{split_table}_tenant_id_occurred_at", nameof(TenantId), OrderByType.Asc, nameof(OccurredAt), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_trace_id", nameof(TraceId), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_user_id_occurred_at", nameof(UserId), OrderByType.Asc, nameof(OccurredAt), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_host", nameof(Host), OrderByType.Asc)]
[SugarIndex("ix_{split_table}_business_key", nameof(BusinessKey), OrderByType.Asc)]
public sealed class SysOutboundCallLog : AuditLogRecord
{
    /// <summary>
    /// 发起调用的具名 HttpClient
    /// </summary>
    [SugarColumn(ColumnName = "client", Length = 128, IsNullable = false, ColumnDescription = "发起调用的具名 HttpClient")]
    public string Client { get; set; } = string.Empty;

    /// <summary>
    /// 请求方法
    /// </summary>
    [SugarColumn(ColumnName = "method", Length = 16, IsNullable = false, ColumnDescription = "请求方法")]
    public string Method { get; set; } = string.Empty;

    /// <summary>
    /// 目标主机
    /// </summary>
    [SugarColumn(ColumnName = "host", Length = 256, IsNullable = false, ColumnDescription = "目标主机")]
    public string Host { get; set; } = string.Empty;

    /// <summary>
    /// 请求地址（查询串已打码）
    /// </summary>
    [SugarColumn(ColumnName = "url", Length = 2000, IsNullable = false, ColumnDescription = "请求地址（查询串已打码）")]
    public string Url { get; set; } = string.Empty;

    /// <summary>
    /// 响应状态码
    /// </summary>
    /// <remarks>
    /// 没拿到响应为空
    /// </remarks>
    [SugarColumn(ColumnName = "status_code", IsNullable = true, ColumnDescription = "响应状态码")]
    public int? StatusCode { get; set; }

    /// <summary>
    /// 是否成功
    /// </summary>
    /// <remarks>
    /// 拿到了 2xx 的响应
    /// </remarks>
    [SugarColumn(ColumnName = "succeeded", IsNullable = false, ColumnDescription = "是否成功")]
    public bool Succeeded { get; set; }

    /// <summary>
    /// 耗时（毫秒）
    /// </summary>
    [SugarColumn(ColumnName = "duration_ms", IsNullable = false, ColumnDescription = "耗时（毫秒）")]
    public long DurationMs { get; set; }

    /// <summary>
    /// 没拿到响应时的异常
    /// </summary>
    [SugarColumn(ColumnName = "error", Length = 1024, IsNullable = true, ColumnDescription = "没拿到响应时的异常")]
    public string? Error { get; set; }

    /// <summary>
    /// 业务键
    /// </summary>
    [SugarColumn(ColumnName = "business_key", Length = 128, IsNullable = true, ColumnDescription = "业务键")]
    public string? BusinessKey { get; set; }

    /// <summary>
    /// 请求正文摘要（打码、截断）
    /// </summary>
    [SugarColumn(ColumnName = "request_body", IsNullable = true, ColumnDescription = "请求正文摘要（打码、截断）")]
    [LongText]
    public string? RequestBody { get; set; }

    /// <summary>
    /// 响应正文摘要（打码、截断）
    /// </summary>
    [SugarColumn(ColumnName = "response_body", IsNullable = true, ColumnDescription = "响应正文摘要（打码、截断）")]
    [LongText]
    public string? ResponseBody { get; set; }
}
