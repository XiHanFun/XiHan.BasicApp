// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Files.Infrastructure;

namespace XiHan.BasicApp.Files.Operations.ImportTasks;

/// <summary>
/// 导入列的一个选项（请求）
/// </summary>
/// <param name="Label">显示文字</param>
/// <param name="Value">值</param>
public sealed record ImportOptionRequest(
    [Required, StringLength(256, MinimumLength = 1)] string Label,
    [Required, StringLength(256)] string Value);

/// <summary>
/// 导入的一列（请求）
/// </summary>
/// <param name="Key">批量导入操作一行里的字段名</param>
/// <param name="Title">表头：文件按表头或字段名认列</param>
/// <param name="Type">取值形状</param>
/// <param name="Required">必填</param>
/// <param name="Options">选项：单元格按显示文字或值反查</param>
public sealed record ImportColumnRequest(
    [Required, StringLength(128, MinimumLength = 1)] string Key,
    [Required, StringLength(256, MinimumLength = 1)] string Title,
    ImportValueType Type = ImportValueType.Text,
    bool Required = false,
    [MaxLength(500)] IReadOnlyList<ImportOptionRequest>? Options = null);

/// <summary>
/// <c>import-tasks.submit</c> 的请求
/// </summary>
/// <param name="BusinessType">批量导入操作 ID（如 <c>users.import</c>）</param>
/// <param name="PageCode">发起导入的页面码（记进导入历史）</param>
/// <param name="FileId">经 <c>POST /api/import-tasks/upload</c> 上传的源文件 ID</param>
/// <param name="Columns">导入的列</param>
/// <param name="TimeZone">导入时区（IANA 名，如 <c>Asia/Shanghai</c>）：没写时差的日期与时间按它换算</param>
/// <param name="Parameters">与行一起交给批量导入操作的其余字段（JSON 对象，如初始密码）：只在作业里，不落库</param>
/// <param name="TaskName">任务名称；不填按「源文件名」起名</param>
public sealed record SubmitImportTaskRequest(
    [Required, StringLength(128, MinimumLength = 1)] string BusinessType,
    [Required, StringLength(100, MinimumLength = 1)] string PageCode,
    [Required] Guid FileId,
    [Required, MinLength(1), MaxLength(200)] IReadOnlyList<ImportColumnRequest> Columns,
    [Required, StringLength(64, MinimumLength = 1)] string TimeZone,
    JsonElement? Parameters = null,
    [StringLength(256)] string? TaskName = null)
{
    /// <summary>
    /// 转成提交内容
    /// </summary>
    /// <returns>提交内容</returns>
    public ImportSubmission ToSubmission()
    {
        var columns = Columns.Select(static c => new ImportColumn(c.Key.Trim(), c.Title.Trim(), c.Type, c.Required, c.Options?.Select(static o => new ImportOption(o.Label, o.Value)).ToList())).ToList();
        return new ImportSubmission(BusinessType, PageCode, FileId, columns, TimeZone, Parameters, TaskName);
    }
}

/// <summary>
/// 一条行错误
/// </summary>
/// <param name="Row">数据行号（从 1 起，不含表头与说明行）</param>
/// <param name="Field">出错列的表头；整行的错误为空</param>
/// <param name="Message">原因</param>
public sealed record ImportRowError(int Row, string? Field, string Message);

/// <summary>
/// 一个导入任务
/// </summary>
/// <param name="Id">任务 ID</param>
/// <param name="BusinessType">批量导入操作 ID</param>
/// <param name="PageCode">页面码</param>
/// <param name="TaskName">任务名称</param>
/// <param name="Status">状态</param>
/// <param name="Progress">进度（0–100）</param>
/// <param name="TotalCount">数据行总数</param>
/// <param name="ProcessedCount">已处理的行数</param>
/// <param name="SuccessCount">成功行数</param>
/// <param name="FailCount">失败行数</param>
/// <param name="SourceFileName">源文件名</param>
/// <param name="ResultFileId">结果文件 ID（失败行与原因；下载经 <c>files.presign</c>）</param>
/// <param name="ResultFileName">结果文件名</param>
/// <param name="RowErrors">前若干条行错误（全部在结果文件里）</param>
/// <param name="ErrorMessage">整个任务的失败原因</param>
/// <param name="StartedAt">开始时间</param>
/// <param name="FinishedAt">结束时间</param>
/// <param name="CreatedAt">提交时间</param>
public sealed record ImportTaskResponse(
    Guid Id,
    string BusinessType,
    string PageCode,
    string TaskName,
    ImportTaskStatus Status,
    int Progress,
    int TotalCount,
    int ProcessedCount,
    int SuccessCount,
    int FailCount,
    string SourceFileName,
    Guid? ResultFileId,
    string? ResultFileName,
    IReadOnlyList<ImportRowError> RowErrors,
    string? ErrorMessage,
    DateTimeOffset? StartedAt,
    DateTimeOffset? FinishedAt,
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 由任务投影
    /// </summary>
    /// <param name="task">任务</param>
    /// <returns>响应</returns>
    public static ImportTaskResponse From(SysImportTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        // 行错误在任务里存成 JSON 文本，没有失败行时给空列表
        var errors = string.IsNullOrEmpty(task.RowErrors) ? [] : JsonSerializer.Deserialize(task.RowErrors, FilesJsonContext.Default.ListImportRowError) ?? [];
        return new(task.Id, task.BusinessType, task.PageCode, task.TaskName, task.Status, task.Progress, task.TotalCount, task.ProcessedCount, task.SuccessCount, task.FailCount, task.SourceFileName, task.ResultFileId, task.ResultFileName, errors, task.ErrorMessage, task.StartedAt, task.FinishedAt, task.CreatedAt);
    }
}

/// <summary>
/// <c>import-tasks.get</c> 的请求
/// </summary>
/// <param name="Id">任务 ID</param>
public sealed record ImportTaskIdRequest([Required] Guid Id);
