// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Entities;
using XiHan.Framework.Persistence.Abstractions;

namespace XiHan.BasicApp.Files.Domain.Entities;

/// <summary>
/// 导入任务
/// </summary>
/// <remarks>
/// 把上传的 CSV 或 XLSX 逐行转换后，按批交给页面声明的批量导入操作；失败行连同原因写成结果文件（与源文件同格式，保留 7 天）
/// 交给批量导入操作的其余参数（如初始密码）只在作业里、不落库，进程不在了，它没执行完的任务记为中断，靠 <see cref="HeartbeatAt"/> 认出来
/// </remarks>
[SugarTable(TableName = "sys_import_task", TableDescription = "导入任务：把上传的文件按批交给批量导入操作")]
[SugarIndex("ix_sys_import_task_tenant_id_requester_id_created_at", nameof(TenantId), OrderByType.Asc, nameof(RequesterId), OrderByType.Asc, nameof(CreatedAt), OrderByType.Asc)]
[SugarIndex("ix_sys_import_task_status", nameof(Status), OrderByType.Asc)]
public sealed class SysImportTask : TenantScopedAuditedEntity
{
    /// <summary>
    /// 批量导入操作 ID
    /// </summary>
    [SugarColumn(ColumnName = "business_type", Length = 128, IsNullable = false, ColumnDescription = "批量导入操作 ID（如 users.import）")]
    public string BusinessType { get; set; } = string.Empty;

    /// <summary>
    /// 页面码
    /// </summary>
    [SugarColumn(ColumnName = "page_code", Length = 100, IsNullable = false, ColumnDescription = "发起导入的页面码")]
    public string PageCode { get; set; } = string.Empty;

    /// <summary>
    /// 任务名称
    /// </summary>
    [SugarColumn(ColumnName = "task_name", Length = 256, IsNullable = false, ColumnDescription = "任务名称")]
    public string TaskName { get; set; } = string.Empty;

    /// <summary>
    /// 状态
    /// </summary>
    [SugarColumn(ColumnName = "status", IsNullable = false, ColumnDescription = "状态")]
    public ImportTaskStatus Status { get; set; }

    /// <summary>
    /// 进度（0–100）
    /// </summary>
    [SugarColumn(ColumnName = "progress", IsNullable = false, ColumnDescription = "进度（0–100）")]
    public int Progress { get; set; }

    /// <summary>
    /// 数据行总数
    /// </summary>
    [SugarColumn(ColumnName = "total_count", IsNullable = false, ColumnDescription = "数据行总数（读完文件才知道）")]
    public int TotalCount { get; set; }

    /// <summary>
    /// 已处理的行数
    /// </summary>
    [SugarColumn(ColumnName = "processed_count", IsNullable = false, ColumnDescription = "已处理的行数")]
    public int ProcessedCount { get; set; }

    /// <summary>
    /// 成功行数
    /// </summary>
    [SugarColumn(ColumnName = "success_count", IsNullable = false, ColumnDescription = "成功行数")]
    public int SuccessCount { get; set; }

    /// <summary>
    /// 失败行数
    /// </summary>
    [SugarColumn(ColumnName = "fail_count", IsNullable = false, ColumnDescription = "失败行数（转换失败与导入操作拒收）")]
    public int FailCount { get; set; }

    /// <summary>
    /// 源文件 ID
    /// </summary>
    [SugarColumn(ColumnName = "source_file_id", IsNullable = false, ColumnDescription = "上传的源文件 ID（临时文件，执行完即删）")]
    public Guid SourceFileId { get; set; }

    /// <summary>
    /// 源文件名
    /// </summary>
    [SugarColumn(ColumnName = "source_file_name", Length = 256, IsNullable = false, ColumnDescription = "源文件名")]
    public string SourceFileName { get; set; } = string.Empty;

    /// <summary>
    /// 结果文件 ID
    /// </summary>
    [SugarColumn(ColumnName = "result_file_id", IsNullable = true, ColumnDescription = "结果文件 ID（失败行与原因，没有失败行时为空）")]
    public Guid? ResultFileId { get; set; }

    /// <summary>
    /// 结果文件名
    /// </summary>
    [SugarColumn(ColumnName = "result_file_name", Length = 256, IsNullable = true, ColumnDescription = "结果文件名")]
    public string? ResultFileName { get; set; }

    /// <summary>
    /// 行错误摘要
    /// </summary>
    [SugarColumn(ColumnName = "row_errors", IsNullable = true, ColumnDescription = "前若干条行错误（JSON：[{ row, field, message }]）")]
    [LongText]
    public string? RowErrors { get; set; }

    /// <summary>
    /// 失败原因
    /// </summary>
    [SugarColumn(ColumnName = "error_message", Length = 1000, IsNullable = true, ColumnDescription = "整个任务的失败原因（文件读不了、缺列、中断与执行错误）")]
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 开始执行时间
    /// </summary>
    [SugarColumn(ColumnName = "started_at", IsNullable = true, ColumnDescription = "开始执行时间")]
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>
    /// 执行它的进程最近一次报活的时间
    /// </summary>
    /// <remarks>
    /// 提交时写上，排队与执行期间由持有作业的进程定时更新；没执行完又太久没更新的即那个进程已经不在，记为中断
    /// </remarks>
    [SugarColumn(ColumnName = "heartbeat_at", IsNullable = true, ColumnDescription = "执行它的进程最近一次报活的时间")]
    public DateTimeOffset? HeartbeatAt { get; set; }

    /// <summary>
    /// 结束时间
    /// </summary>
    [SugarColumn(ColumnName = "finished_at", IsNullable = true, ColumnDescription = "结束时间（成功或失败）")]
    public DateTimeOffset? FinishedAt { get; set; }

    /// <summary>
    /// 发起人
    /// </summary>
    [SugarColumn(ColumnName = "requester_id", IsNullable = false, ColumnDescription = "发起人（用户 ID）")]
    public Guid RequesterId { get; set; }
}

/// <summary>
/// 导入任务的状态
/// </summary>
public enum ImportTaskStatus
{
    /// <summary>
    /// 排队中
    /// </summary>
    Pending = 0,

    /// <summary>
    /// 执行中
    /// </summary>
    Processing = 1,

    /// <summary>
    /// 已完成（可能有失败行）
    /// </summary>
    Success = 2,

    /// <summary>
    /// 整个任务失败
    /// </summary>
    Failed = 3,
}
