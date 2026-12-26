// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Files.Domain.Services;

/// <summary>
/// 一次导入提交的内容
/// </summary>
/// <param name="BusinessType">批量导入操作 ID</param>
/// <param name="PageCode">页面码</param>
/// <param name="FileId">源文件 ID</param>
/// <param name="Columns">导入的列</param>
/// <param name="TimeZone">导入时区（IANA 名）</param>
/// <param name="Parameters">交给批量导入操作的其余字段</param>
/// <param name="TaskName">任务名称；为空按源文件名起名</param>
public sealed record ImportSubmission(string BusinessType, string PageCode, Guid FileId, IReadOnlyList<ImportColumn> Columns, string TimeZone, JsonElement? Parameters, string? TaskName);

/// <summary>
/// 导入任务的提交与读取
/// </summary>
/// <remarks>
/// 源文件先经宿主的上传端点存成本人的临时文件（来源 <see cref="SourceTag"/>），提交时核对是本人在这一侧传的、还没到期；
/// 执行由 <see cref="ImportRunner"/> 在后台以发起人的身份完成，批量导入操作（<c>.import</c>，请求 <c>{ rows, …其余字段 }</c>，响应 <c>{ failed: [{ index, field, message }] }</c>）照常判定权限、数据范围与字段安全
/// </remarks>
/// <param name="rows">任务读写</param>
/// <param name="files">文件服务</param>
/// <param name="queue">导入队列</param>
/// <param name="registry">操作登记表</param>
/// <param name="ids">ID 生成器</param>
/// <param name="clock">时钟</param>
public sealed class ImportTaskService(SideRows rows, FileService files, FileTaskJobs<ImportJob> queue, OperationRegistry registry, IIdGenerator<Guid> ids, TimeProvider clock)
{
    /// <summary>
    /// 源文件的来源
    /// </summary>
    public const string SourceTag = "import";

    /// <summary>
    /// 结果文件的来源
    /// </summary>
    public const string ResultTag = "import-result";

    /// <summary>
    /// 源文件保留多久（执行完即删，没提交的到期清掉）
    /// </summary>
    public static readonly TimeSpan SourceLifetime = TimeSpan.FromDays(1);

    /// <summary>
    /// 提交一个导入任务
    /// </summary>
    /// <remarks>
    /// 校验批量导入操作、列、时区、其余字段与源文件，写一条排队中的任务，把发起人这次调用的凭据带进作业入队
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="submission">提交内容</param>
    /// <returns>新任务</returns>
    public async Task<Result<SysImportTask>> SubmitAsync(InvocationContext context, ImportSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(submission);
        var businessType = submission.BusinessType.Trim();
        // 只能用登记过的批量导入操作
        if (!businessType.EndsWith(".import", StringComparison.Ordinal) || !registry.Find(businessType).HasValue)
        {
            return Error.Validation(FilesErrors.ImportTargetInvalid, FilesMessages.ImportTargetInvalid, MessageArguments.Of(("businessType", businessType)));
        }

        // 一个字段只能对应一列，重复了不知道取哪一列的值
        var keys = submission.Columns.Select(static c => c.Key).ToList();
        if (keys.Distinct(StringComparer.Ordinal).Count() != keys.Count)
        {
            return Error.Validation(FilesErrors.ImportColumnsInvalid, FilesMessages.ImportColumnsInvalid);
        }

        // 表格里的时间不带时区，要按发起人给的时区换算
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(submission.TimeZone.Trim(), out var zone))
        {
            return Error.Validation(FilesErrors.ImportTimeZoneInvalid, FilesMessages.ImportTimeZoneInvalid, MessageArguments.Of(("timeZone", submission.TimeZone)));
        }

        // 其余字段可以不给；给了就要是 JSON 对象，原样交给批量导入操作
        string? parameters = null;
        if (submission.Parameters is { ValueKind: not (JsonValueKind.Null or JsonValueKind.Undefined) } given)
        {
            if (given.ValueKind != JsonValueKind.Object)
            {
                return Error.Validation(FilesErrors.ImportParametersInvalid, FilesMessages.ImportParametersInvalid);
            }

            parameters = given.GetRawText();
        }

        // 后台要以发起人的身份调批量导入操作，拿不到他的凭据就执行不了
        if (!context.FindCredential().TryGetValue(out var credential) || ExportTaskService.RequesterOf(context) is not { } requester)
        {
            return Error.Unavailable(FilesErrors.ImportCredentialMissing, FilesMessages.ImportCredentialMissing);
        }

        var side = SideRows.SideOf(context);
        // 源文件要是本人为导入传的、状态正常且没到期；不合的一律回答找不到，不透露是哪一条不符
        var found = await files.FindAsync(side, submission.FileId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var source)
            || source.Source != SourceTag
            || !string.Equals(source.CreatedBy, context.GetSecurity().Principal.Id, StringComparison.OrdinalIgnoreCase)
            || source.Status != FileStatus.Normal
            || source.ExpiresAt is { } expires && expires <= clock.GetUtcNow())
        {
            return Error.NotFound(FilesErrors.FileNotFound, FilesMessages.FileNotFound, MessageArguments.Of(("id", submission.FileId)));
        }

        var name = submission.TaskName?.Trim();
        var task = new SysImportTask
        {
            Id = ids.NewId(),
            TenantId = side,
            BusinessType = businessType,
            PageCode = submission.PageCode.Trim(),
            TaskName = string.IsNullOrEmpty(name) ? source.OriginalName : name,
            Status = ImportTaskStatus.Pending,
            SourceFileId = source.Id,
            SourceFileName = source.OriginalName,
            RequesterId = requester,
            HeartbeatAt = clock.GetUtcNow(),
        };
        await rows.InsertAsync(task, context.CancellationToken).ConfigureAwait(false);
        // 入队早于本次事务提交，后台读不到任务时会稍等再读。凭据与其余字段只放在内存的作业里，不写进任务表
        var locale = context.TryGetBaggage(BaggageKeys.Locale, out var given2) ? given2 : null;
        queue.Enqueue(new ImportJob(task.Id, side, task.TaskName, requester, locale, credential, submission.Columns, zone, parameters));
        return task;
    }

    /// <summary>
    /// 取本人的一个导入任务
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="id">任务 ID</param>
    /// <returns>任务；不存在或不是本人的为 <c>FILES_NOTFOUND</c></returns>
    public async Task<Result<SysImportTask>> FindAsync(InvocationContext context, Guid id)
    {
        ArgumentNullException.ThrowIfNull(context);
        var requester = ExportTaskService.RequesterOf(context);
        if (requester is not null && (await rows.FindAsync<SysImportTask>(SideRows.SideOf(context), id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var task) && task.RequesterId == requester)
        {
            return task;
        }

        return Error.NotFound(FilesErrors.ImportTaskNotFound, FilesMessages.ImportTaskNotFound, MessageArguments.Of(("id", id)));
    }
}
