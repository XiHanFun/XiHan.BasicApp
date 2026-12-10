// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Files.Operations.ImportTasks;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Authentication;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 排队中的一个导入作业
/// </summary>
/// <remarks>
/// 列、时区与其余字段只在作业里（其余字段可能有初始密码一类的值，不落库）；进程重启后作业随之丢失，任务记为中断
/// </remarks>
/// <param name="TaskId">任务 ID</param>
/// <param name="Side">所在一侧</param>
/// <param name="TaskName">任务名称</param>
/// <param name="RequesterId">发起人</param>
/// <param name="Locale">发起时的区域（进度与原因按它本地化）</param>
/// <param name="Credential">发起人这次调用的凭据</param>
/// <param name="Columns">导入的列</param>
/// <param name="Zone">导入时区</param>
/// <param name="Parameters">交给批量导入操作的其余字段（JSON 对象）</param>
public sealed record ImportJob(Guid TaskId, string Side, string TaskName, Guid RequesterId, string? Locale, AuthenticationCredential Credential, IReadOnlyList<ImportColumn> Columns, TimeZoneInfo Zone, string? Parameters);

/// <summary>
/// 导入作业队列
/// </summary>
public sealed class ImportJobs
{
    private readonly Channel<ImportJob> _channel = Channel.CreateUnbounded<ImportJob>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

    /// <summary>
    /// 入队
    /// </summary>
    /// <param name="job">作业</param>
    /// <returns>入队成功为真</returns>
    public bool Enqueue(ImportJob job) => _channel.Writer.TryWrite(job);

    /// <summary>
    /// 逐个读出作业
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业序列</returns>
    public IAsyncEnumerable<ImportJob> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>
/// 导入的后台执行
/// </summary>
/// <remarks>
/// 读源文件、按表头或字段名认列、逐格换算，校验通过的行按批（<see cref="BatchSize"/>）以发起人的身份交给批量导入操作，一批接一批（后一批看得到前一批写入的结果）；
/// 整批被拒（缺权限、其余字段不合规则）时这一批每行都记上原因。失败行连同原因写成结果文件（与源文件同格式，保留 <see cref="ResultLifetime"/>），记进导入历史；
/// 源文件执行完即删。进度经通知中心推给发起人
/// </remarks>
/// <param name="queue">导入队列</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="app">应用（每步各走一次管道）</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed partial class ImportRunner(ImportJobs queue, IServiceScopeFactory scopes, App app, TimeProvider clock, ILogger<ImportRunner> logger)
{
    /// <summary>
    /// 每批交给批量导入操作的行数
    /// </summary>
    public const int BatchSize = 100;

    /// <summary>
    /// 一个文件的数据行上限
    /// </summary>
    public const int MaxRows = 50_000;

    /// <summary>
    /// 任务里留几条行错误（全部在结果文件里）
    /// </summary>
    public const int RowErrorsKept = 200;

    /// <summary>
    /// 导入历史里的错误摘要留几条
    /// </summary>
    public const int HistoryErrorsKept = 50;

    /// <summary>
    /// 结果文件保留多久
    /// </summary>
    public static readonly TimeSpan ResultLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// 消费队列直到停止
    /// </summary>
    /// <param name="cancellationToken">停止令牌</param>
    /// <returns>表示消费循环的任务</returns>
    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await Parallel.ForEachAsync(queue.ReadAllAsync(cancellationToken), new ParallelOptions { MaxDegreeOfParallelism = 2, CancellationToken = cancellationToken }, async (job, token) =>
            {
                try
                {
                    await ExecuteAsync(job, token).ConfigureAwait(false);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    LogImportCrashed(logger, exception, job.TaskId);
                    await FailAsync(job, exception.GetType().FullName ?? exception.GetType().Name, CancellationToken.None).ConfigureAwait(false);
                }
            }).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // 应用停止：未完成的任务下次启动时记为中断
        }
    }

    /// <summary>
    /// 把上个进程没执行完的任务记为中断
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<Result> InterruptLeftoversAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            await unitOfWork.ConnectionFor(typeof(SysImportTask)).Updateable<SysImportTask>()
                .SetColumns(t => new SysImportTask { Status = ImportTaskStatus.Failed, ErrorMessage = "interrupted", FinishedAt = now })
                .Where(t => !t.IsDeleted && (t.Status == ImportTaskStatus.Pending || t.Status == ImportTaskStatus.Processing))
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken);
    }

    private async Task ExecuteAsync(ImportJob job, CancellationToken cancellationToken)
    {
        var task = await ClaimAsync(job, cancellationToken).ConfigureAwait(false);
        if (task is null)
        {
            return;
        }

        var temp = Path.Combine(Path.GetTempPath(), "xihan-import-" + Guid.NewGuid().ToString("N"));
        try
        {
            var outcome = await ImportAsync(job, task, temp, cancellationToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                await FailAsync(job, outcome.Error!.Message, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }

            await InCallAsync(job, async context =>
            {
                await context.Services.GetRequiredService<FileService>().DeleteAsync(job.Side, [task.SourceFileId], context.CancellationToken).ConfigureAwait(false);
                return Result.Success();
            }, CancellationToken.None).ConfigureAwait(false);
        }
    }

    private async Task<SysImportTask?> ClaimAsync(ImportJob job, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 40; attempt++)
        {
            SysImportTask? found = null;
            var outcome = await InCallAsync(job, async context =>
            {
                var rows = context.Services.GetRequiredService<SideRows>();
                if (!(await rows.FindAsync<SysImportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var task))
                {
                    return Result.Success();
                }

                if (task.Status == ImportTaskStatus.Pending)
                {
                    task.Status = ImportTaskStatus.Processing;
                    task.StartedAt = clock.GetUtcNow();
                    await rows.UpdateAsync(task, context.CancellationToken).ConfigureAwait(false);
                    await PushAsync(context.Services, job, TaskProgressPayload.Running(TaskIdOf(job), RunningLabel(context, job), context.Localize(FilesMessages.ExportProgressPreparing), 0)).ConfigureAwait(false);
                }

                found = task;
                return Result.Success();
            }, cancellationToken).ConfigureAwait(false);
            if (outcome.IsFailure)
            {
                await FailAsync(job, outcome.Error!.Message, cancellationToken).ConfigureAwait(false);
                return null;
            }

            if (found is not null)
            {
                return found.Status == ImportTaskStatus.Processing && found.StartedAt is not null ? found : null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }

        LogTaskNotFound(logger, job.TaskId);
        return null;
    }

    private async Task<Result> ImportAsync(ImportJob job, SysImportTask task, string temp, CancellationToken cancellationToken)
    {
        var copied = await CopySourceAsync(job, task, temp, cancellationToken).ConfigureAwait(false);
        if (copied.IsFailure)
        {
            return copied;
        }

        await using var scope = scopes.CreateAsyncScope();
        var local = ContextOf(scope.ServiceProvider, job, cancellationToken);
        ImportTable table;
        var source = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
        await using (source.ConfigureAwait(false))
        {
            var read = ImportTables.Read(source, task.SourceFileName, MaxRows);
            if (!read.TryGetValue(out var parsed))
            {
                return read.Error!.WithText(local.Localize(read.Error!));
            }

            table = parsed;
        }

        // 表头认列：先按表头、再按字段名，同一字段只认第一列
        var mapped = new List<(int Index, ImportColumn Column)>();
        for (var index = 0; index < table.Header.Count; index++)
        {
            var name = table.Header[index];
            var column = job.Columns.FirstOrDefault(c => c.Title == name) ?? job.Columns.FirstOrDefault(c => c.Key == name);
            if (column is not null && mapped.All(m => m.Column.Key != column.Key))
            {
                mapped.Add((index, column));
            }
        }

        if (mapped.Count == 0)
        {
            var none = Error.Validation(FilesErrors.ImportNoColumns, FilesMessages.ImportNoColumns);
            return none.WithText(local.Localize(none));
        }

        var missing = job.Columns.Where(c => c.Required && mapped.All(m => m.Column.Key != c.Key)).Select(static c => c.Title).ToList();
        if (missing.Count > 0)
        {
            var lacking = Error.Validation(FilesErrors.ImportColumnsMissing, FilesMessages.ImportColumnsMissing, MessageArguments.Of(("columns", string.Join(local.Localize(FilesMessages.ImportColumnJoin), missing))));
            return lacking.WithText(local.Localize(lacking));
        }

        // 逐格换算：出错的行不交给批量导入操作
        var titles = job.Columns.ToDictionary(static c => c.Key, static c => c.Title, StringComparer.Ordinal);
        var lines = new List<ImportLine>(table.Rows.Count);
        for (var index = 0; index < table.Rows.Count; index++)
        {
            var cells = table.Rows[index];
            var line = new ImportLine(index + 1, mapped.ToDictionary(static m => m.Column.Key, m => cells[m.Index], StringComparer.Ordinal));
            var record = new JsonObject();
            foreach (var (column, text) in mapped.Select(m => (m.Column, cells[m.Index])))
            {
                var problem = ImportCells.TryConvert(column, text, job.Zone, out var value);
                if (problem is not null)
                {
                    var message = problem.Arguments is null ? local.Localize(problem.MessageKey) : local.Localize(problem.MessageKey, problem.Arguments);
                    line.Errors.Add(new ImportRowError(line.Row, titles.GetValueOrDefault(column.Key, column.Key), message));
                }
                else if (value is not null)
                {
                    record[column.Key] = value;
                }
            }

            line.Record = line.Errors.Count == 0 ? record : null;
            lines.Add(line);
        }

        var total = lines.Count;
        var valid = lines.Where(static l => l.Record is not null).ToList();
        var processed = total - valid.Count;
        var reported = await ReportAsync(job, total, processed, cancellationToken).ConfigureAwait(false);
        if (reported.IsFailure)
        {
            return reported;
        }

        foreach (var batch in valid.Chunk(BatchSize))
        {
            await InvokeBatchAsync(job, task.BusinessType, batch, titles, cancellationToken).ConfigureAwait(false);
            processed += batch.Length;
            reported = await ReportAsync(job, total, processed, cancellationToken).ConfigureAwait(false);
            if (reported.IsFailure)
            {
                return reported;
            }
        }

        return await FinishAsync(job, task, mapped.Select(static m => m.Column).ToList(), lines, temp, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result> CopySourceAsync(ImportJob job, SysImportTask task, string temp, CancellationToken cancellationToken)
        => await InCallAsync(job, async context =>
        {
            var files = context.Services.GetRequiredService<FileService>();
            var found = await files.FindAsync(job.Side, task.SourceFileId, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var file))
            {
                return found.Error!;
            }

            var opened = await files.OpenAsync(file, range: null, context.CancellationToken).ConfigureAwait(false);
            if (!opened.TryGetValue(out var blob))
            {
                return opened.Error!;
            }

            await using (blob.ConfigureAwait(false))
            {
                var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
                await using (target.ConfigureAwait(false))
                {
                    await blob.Content.CopyToAsync(target, context.CancellationToken).ConfigureAwait(false);
                }
            }

            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 一批交给批量导入操作：响应里列出的行记上原因，整批被拒时每行记上这次的错误
    /// </summary>
    private async Task InvokeBatchAsync(ImportJob job, string operationId, ImportLine[] batch, Dictionary<string, string> titles, CancellationToken cancellationToken)
    {
        var request = string.IsNullOrEmpty(job.Parameters) ? new JsonObject() : JsonNode.Parse(job.Parameters)!.AsObject();
        request["rows"] = new JsonArray([.. batch.Select(static l => (JsonNode)l.Record!.DeepClone())]);
        await using var scope = scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, cancellationToken);
        context.SetCredential(job.Credential);
        var invoker = scope.ServiceProvider.GetRequiredService<IOperationInvoker>();
        var response = await invoker.InvokeAsync(context, new OperationRequest(operationId, Encoding.UTF8.GetBytes(request.ToJsonString()))).ConfigureAwait(false);
        if (!response.IsSuccess)
        {
            var message = context.Localize(response.Outcome.Error!);
            foreach (var line in batch)
            {
                line.Errors.Add(new ImportRowError(line.Row, null, message));
            }

            return;
        }

        using var document = JsonDocument.Parse(response.Payload);
        if (!document.RootElement.TryGetProperty("failed", out var failed) || failed.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var failure in failed.EnumerateArray())
        {
            if (!failure.TryGetProperty("index", out var at) || !at.TryGetInt32(out var index) || index < 0 || index >= batch.Length)
            {
                continue;
            }

            var field = failure.TryGetProperty("field", out var key) && key.ValueKind == JsonValueKind.String ? key.GetString() : null;
            var message = failure.TryGetProperty("message", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() ?? string.Empty : string.Empty;
            batch[index].Errors.Add(new ImportRowError(batch[index].Row, field is null ? null : titles.GetValueOrDefault(field, field), message));
        }
    }

    private async Task<Result> ReportAsync(ImportJob job, int total, int processed, CancellationToken cancellationToken)
        => await InCallAsync(job, async context =>
        {
            var rows = context.Services.GetRequiredService<SideRows>();
            if ((await rows.FindAsync<SysImportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var current))
            {
                var progress = total == 0 ? 99 : (int)Math.Min(99, (long)processed * 100 / total);
                current.TotalCount = total;
                current.ProcessedCount = processed;
                current.Progress = progress;
                await rows.UpdateAsync(current, context.CancellationToken).ConfigureAwait(false);
                var detail = context.Localize(FilesMessages.ExportProgressRows, MessageArguments.Of(("processed", processed), ("total", total)));
                await PushAsync(context.Services, job, TaskProgressPayload.Running(TaskIdOf(job), RunningLabel(context, job), detail, progress)).ConfigureAwait(false);
            }

            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 写结果文件（只有失败行）、导入历史与任务的最终状态
    /// </summary>
    private async Task<Result> FinishAsync(ImportJob job, SysImportTask task, IReadOnlyList<ImportColumn> columns, List<ImportLine> lines, string temp, CancellationToken cancellationToken)
    {
        var failed = lines.Where(static l => l.Errors.Count > 0).ToList();
        var errors = failed.SelectMany(static l => l.Errors).ToList();
        var format = Path.GetExtension(task.SourceFileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase) ? ExportFormat.Xlsx : ExportFormat.Csv;
        var resultPath = temp + ExportSinks.ExtensionOf(format);
        try
        {
            return await InCallAsync(job, async context =>
            {
                SysFile? result = null;
                if (failed.Count > 0)
                {
                    var written = await WriteResultAsync(context, task, format, columns, failed, resultPath).ConfigureAwait(false);
                    if (!written.TryGetValue(out var saved))
                    {
                        return written.Error!;
                    }

                    result = saved;
                }

                var rows = context.Services.GetRequiredService<SideRows>();
                await rows.AppendAsync(new SysImportHistory
                {
                    Id = context.Services.GetRequiredService<IIdGenerator<Guid>>().NewId(),
                    TenantId = job.Side,
                    UserId = job.RequesterId,
                    PageCode = task.PageCode,
                    ResourceCode = task.BusinessType[..task.BusinessType.LastIndexOf('.')],
                    FileName = task.SourceFileName,
                    TotalCount = lines.Count,
                    SuccessCount = lines.Count - failed.Count,
                    FailCount = failed.Count,
                    ErrorSummary = errors.Count == 0 ? null : JsonSerializer.Serialize(errors.Take(HistoryErrorsKept).ToList(), FilesJsonContext.Default.ListImportRowError),
                }, context.CancellationToken).ConfigureAwait(false);
                if (!(await rows.FindAsync<SysImportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var current))
                {
                    return Result.Success();
                }

                current.Status = ImportTaskStatus.Success;
                current.Progress = 100;
                current.TotalCount = lines.Count;
                current.ProcessedCount = lines.Count;
                current.SuccessCount = lines.Count - failed.Count;
                current.FailCount = failed.Count;
                current.ResultFileId = result?.Id;
                current.ResultFileName = result?.OriginalName;
                current.RowErrors = errors.Count == 0 ? null : JsonSerializer.Serialize(errors.Take(RowErrorsKept).ToList(), FilesJsonContext.Default.ListImportRowError);
                current.FinishedAt = clock.GetUtcNow();
                await rows.UpdateAsync(current, context.CancellationToken).ConfigureAwait(false);
                var label = context.Localize(FilesMessages.ImportProgressSucceeded, MessageArguments.Of(("name", job.TaskName)));
                var detail = context.Localize(FilesMessages.ImportProgressSucceededDetail, MessageArguments.Of(("success", current.SuccessCount), ("failed", current.FailCount)));
                await PushAsync(context.Services, job, TaskProgressPayload.Succeeded(TaskIdOf(job), label, detail, null)).ConfigureAwait(false);
                return Result.Success();
            }, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            if (File.Exists(resultPath))
            {
                File.Delete(resultPath);
            }
        }
    }

    private async Task<Result<SysFile>> WriteResultAsync(InvocationContext context, SysImportTask task, ExportFormat format, IReadOnlyList<ImportColumn> columns, List<ImportLine> failed, string path)
    {
        var join = context.Localize(FilesMessages.ImportReasonJoin);
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
        await using (output.ConfigureAwait(false))
        {
            var sink = ExportSinks.Create(format, output);
            await using (sink.ConfigureAwait(false))
            {
                await sink.WriteRowAsync([.. columns.Select(static c => c.Title), context.Localize(FilesMessages.ImportReasonColumn)], context.CancellationToken).ConfigureAwait(false);
                foreach (var line in failed)
                {
                    var reason = string.Join(join, line.Errors.Select(e => e.Field is null ? e.Message : context.Localize(FilesMessages.ImportReasonItem, MessageArguments.Of(("field", e.Field), ("message", e.Message)))));
                    await sink.WriteRowAsync([.. columns.Select(c => line.Raw.GetValueOrDefault(c.Key, string.Empty)), reason], context.CancellationToken).ConfigureAwait(false);
                }

                await sink.CompleteAsync(context.CancellationToken).ConfigureAwait(false);
            }
        }

        var files = context.Services.GetRequiredService<FileService>();
        var content = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (content.ConfigureAwait(false))
        {
            var stem = Path.GetFileNameWithoutExtension(task.SourceFileName);
            var name = string.Concat(context.Localize(FilesMessages.ImportResultFileName, MessageArguments.Of(("name", stem))).Split(Path.GetInvalidFileNameChars())).Trim();
            var fileName = (name.Length == 0 ? "import" : name[..Math.Min(name.Length, 200)]) + ExportSinks.ExtensionOf(format);
            var remark = context.Localize(FilesMessages.ImportResultRemark, MessageArguments.Of(("name", task.TaskName)));
            var details = new FileDetails(FileAccessLevel.Authenticated, IsTemporary: true, clock.GetUtcNow().Add(ResultLifetime), ImportTaskService.SourceTag, remark);
            return await files.UploadAsync(context, content, fileName, ExportSinks.ContentTypeOf(format), details, FileTypeRule.Trusted, source: ImportTaskService.ResultTag).ConfigureAwait(false);
        }
    }

    private async Task<Result> InCallAsync(ImportJob job, Func<InvocationContext, Task<Result>> action, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, cancellationToken);
        context.SetCredential(job.Credential);
        var outcome = await app.InvokeAsync(context, async inner => inner.SetOutcome(await action(inner).ConfigureAwait(false))).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error!.WithText(context.Localize(outcome.Error!));
        }

        return outcome;
    }

    private async Task FailAsync(ImportJob job, string message, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var reason = message.Length <= 1000 ? message : message[..1000];
        var taskId = job.TaskId;
        var updated = 0;
        var written = await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            updated = await unitOfWork.ConnectionFor(typeof(SysImportTask)).Updateable<SysImportTask>()
                .SetColumns(t => new SysImportTask { Status = ImportTaskStatus.Failed, ErrorMessage = reason, FinishedAt = now })
                .Where(t => t.Id == taskId && t.Status != ImportTaskStatus.Success)
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            LogFailNotRecorded(logger, taskId, written.Error!.Code);
        }
        else if (updated == 0)
        {
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, CancellationToken.None);
        await PushAsync(scope.ServiceProvider, job, TaskProgressPayload.Failed(TaskIdOf(job), context.Localize(FilesMessages.ImportProgressFailed, MessageArguments.Of(("name", job.TaskName))), reason)).ConfigureAwait(false);
    }

    private static string TaskIdOf(ImportJob job) => $"import:{job.TaskId}";

    private static string RunningLabel(InvocationContext context, ImportJob job)
        => context.Localize(FilesMessages.ImportProgressRunning, MessageArguments.Of(("name", job.TaskName)));

    private static InvocationContext ContextOf(IServiceProvider services, ImportJob job, CancellationToken cancellationToken)
        => App.CreateContext(services, new InvocationContextOptions { Baggage = job.Locale is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { [BaggageKeys.Locale] = job.Locale } }, cancellationToken);

    private static async Task PushAsync(IServiceProvider services, ImportJob job, TaskProgressPayload payload)
    {
        foreach (var push in services.GetServices<IRealtimePush>())
        {
            await push.SendAsync(RealtimeHubs.Notification, RealtimeAudience.UsersIn(job.Side, [job.RequesterId]), RealtimeMethods.TaskProgress, payload, FilesJsonContext.Default.TaskProgressPayload, CancellationToken.None).ConfigureAwait(false);
        }
    }

    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Import task {TaskId} crashed.")]
    private static partial void LogImportCrashed(ILogger logger, Exception exception, Guid taskId);

    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Import task {TaskId} was never committed by its submitting call; the job is dropped.")]
    private static partial void LogTaskNotFound(ILogger logger, Guid taskId);

    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The failure of import task {TaskId} was not recorded ({Code}).")]
    private static partial void LogFailNotRecorded(ILogger logger, Guid taskId, string code);

    /// <summary>
    /// 文件里的一行
    /// </summary>
    /// <param name="row">数据行号（从 1 起）</param>
    /// <param name="raw">认出的列的原文（字段名 → 原文）</param>
    private sealed class ImportLine(int row, Dictionary<string, string> raw)
    {
        /// <summary>
        /// 数据行号
        /// </summary>
        public int Row { get; } = row;

        /// <summary>
        /// 认出的列的原文
        /// </summary>
        public Dictionary<string, string> Raw { get; } = raw;

        /// <summary>
        /// 换算好的一行
        /// </summary>
        /// <remarks>
        /// 有错误时为空
        /// </remarks>
        public JsonObject? Record { get; set; }

        /// <summary>
        /// 行错误
        /// </summary>
        public List<ImportRowError> Errors { get; } = [];
    }
}
