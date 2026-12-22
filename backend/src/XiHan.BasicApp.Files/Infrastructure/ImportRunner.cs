// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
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
            // 一个作业抛异常只把它自己的任务记为失败，循环接着取后面的作业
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

    /// <summary>
    /// 执行一个导入：领取、读文件、分批导入、收尾
    /// </summary>
    /// <remarks>
    /// 失败即把任务记为失败并告诉发起人；本机临时文件与上传的源文件不论成败都删
    /// </remarks>
    /// <param name="job">导入作业</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ExecuteAsync(ImportJob job, CancellationToken cancellationToken)
    {
        var task = await ClaimAsync(job, cancellationToken).ConfigureAwait(false);
        // 没领到：任务已不在排队中，或提交一直没落库；源文件不在这里删，到期由清理作业收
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

            // 源文件用完即删，不等它一天的到期时间；应用停止时也要删完，所以不跟着取消
            await InCallAsync(job, async context =>
            {
                await context.Services.GetRequiredService<FileService>().DeleteAsync(job.Side, [task.SourceFileId], context.CancellationToken).ConfigureAwait(false);
                return Result.Success();
            }, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 领取一个排队中的任务，转成执行中
    /// </summary>
    /// <remarks>
    /// 任务可能还没随提交调用一起落库，读不到时稍等再读；只领排队中的
    /// </remarks>
    /// <param name="job">导入作业</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>领到的任务；不用执行时为空</returns>
    private async Task<SysImportTask?> ClaimAsync(ImportJob job, CancellationToken cancellationToken)
    {
        // 最多等 10 秒（40 次、每次隔 250 毫秒），等提交调用的事务落库
        for (var attempt = 0; attempt < 40; attempt++)
        {
            SysImportTask? found = null;
            var outcome = await InCallAsync(job, async context =>
            {
                var rows = context.Services.GetRequiredService<SideRows>();
                // 还读不到：这次按成功收尾，由外面稍等再读
                if (!(await rows.FindAsync<SysImportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var task))
                {
                    return Result.Success();
                }

                // 排队中 → 执行中，并推第一条进度；别的状态不动，外面据此放弃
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
            // 开不了调用（凭据过期、会话吊销）就不再重试，直接记失败
            if (outcome.IsFailure)
            {
                await FailAsync(job, outcome.Error!.Message, cancellationToken).ConfigureAwait(false);
                return null;
            }

            // 只有刚刚转成执行中的才往下执行
            if (found is not null)
            {
                return found.Status == ImportTaskStatus.Processing && found.StartedAt is not null ? found : null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }

        // 等完仍没有：提交调用回滚了，丢弃这个作业
        LogTaskNotFound(logger, job.TaskId);
        return null;
    }

    /// <summary>
    /// 读表、认列、逐格换算，再分批交给批量导入操作
    /// </summary>
    /// <remarks>
    /// 文件读不了、一列都没认出或缺必填列时整个导入失败；个别行出错不算失败，记在行上、写进结果文件
    /// </remarks>
    /// <param name="job">导入作业</param>
    /// <param name="task">导入任务</param>
    /// <param name="temp">临时文件路径，源文件先拷到这里</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>整个导入做不下去才是失败</returns>
    private async Task<Result> ImportAsync(ImportJob job, SysImportTask task, string temp, CancellationToken cancellationToken)
    {
        var copied = await CopySourceAsync(job, task, temp, cancellationToken).ConfigureAwait(false);
        if (copied.IsFailure)
        {
            return copied;
        }

        // 下面读表、认列与换算不进管道，这个上下文只用来按发起人的区域翻译错误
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

        // 一列都没认出，多半是拿错了文件
        if (mapped.Count == 0)
        {
            var none = Error.Validation(FilesErrors.ImportNoColumns, FilesMessages.ImportNoColumns);
            return none.WithText(local.Localize(none));
        }

        // 缺必填列时每一行都会失败，不逐行报，直接说缺哪几列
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

            // 一行里有一格不对，整行就不导入
            line.Record = line.Errors.Count == 0 ? record : null;
            lines.Add(line);
        }

        // 换算就出错的行已经有结论，先算进已处理
        var total = lines.Count;
        var valid = lines.Where(static l => l.Record is not null).ToList();
        var processed = total - valid.Count;
        var reported = await ReportAsync(job, total, processed, cancellationToken).ConfigureAwait(false);
        if (reported.IsFailure)
        {
            return reported;
        }

        // 其余的行分批导入，一批接一批：后一批要看得到前一批写入的结果。一批被拒不影响后面的批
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

    /// <summary>
    /// 把上传的源文件拷到本机临时文件
    /// </summary>
    /// <remarks>
    /// 读 XLSX（压缩包）要能来回定位，所以先落成本地文件再读
    /// </remarks>
    /// <param name="job">导入作业</param>
    /// <param name="task">导入任务</param>
    /// <param name="temp">临时文件路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>源文件不在或读不出时返回那个失败</returns>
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
    /// <param name="job">导入作业</param>
    /// <param name="operationId">批量导入操作的 ID</param>
    /// <param name="batch">这一批的行，失败原因直接加到行上</param>
    /// <param name="titles">字段名到表头，原因里写表头</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task InvokeBatchAsync(ImportJob job, string operationId, ImportLine[] batch, Dictionary<string, string> titles, CancellationToken cancellationToken)
    {
        // 请求是提交时给的其余字段加上这一批的 rows，以发起人的凭据调用，权限由那个操作自己判定
        var request = string.IsNullOrEmpty(job.Parameters) ? new JsonObject() : JsonNode.Parse(job.Parameters)!.AsObject();
        request["rows"] = new JsonArray([.. batch.Select(static l => (JsonNode)l.Record!.DeepClone())]);
        await using var scope = scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, cancellationToken);
        context.SetCredential(job.Credential);
        var invoker = scope.ServiceProvider.GetRequiredService<IOperationInvoker>();
        var response = await invoker.InvokeAsync(context, new OperationRequest(operationId, Encoding.UTF8.GetBytes(request.ToJsonString()))).ConfigureAwait(false);
        // 整批被拒：没有哪一行写进去，每行记同一个原因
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
        // 响应里没有失败清单就是全部成功
        if (!document.RootElement.TryGetProperty("failed", out var failed) || failed.ValueKind != JsonValueKind.Array)
        {
            return;
        }

        foreach (var failure in failed.EnumerateArray())
        {
            // index 是行在这一批里的位置，对不上行的原因没处记，跳过
            if (!failure.TryGetProperty("index", out var at) || !at.TryGetInt32(out var index) || index < 0 || index >= batch.Length)
            {
                continue;
            }

            // 没有 field 的是整行的错误；字段名换成表头，用户才认得
            var field = failure.TryGetProperty("field", out var key) && key.ValueKind == JsonValueKind.String ? key.GetString() : null;
            var message = failure.TryGetProperty("message", out var text) && text.ValueKind == JsonValueKind.String ? text.GetString() ?? string.Empty : string.Empty;
            batch[index].Errors.Add(new ImportRowError(batch[index].Row, field is null ? null : titles.GetValueOrDefault(field, field), message));
        }
    }

    /// <summary>
    /// 更新任务的进度并推给发起人
    /// </summary>
    /// <param name="job">导入作业</param>
    /// <param name="total">总行数</param>
    /// <param name="processed">已处理的行数，含换算就出错的</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写不进就返回那个失败</returns>
    private async Task<Result> ReportAsync(ImportJob job, int total, int processed, CancellationToken cancellationToken)
        => await InCallAsync(job, async context =>
        {
            var rows = context.Services.GetRequiredService<SideRows>();
            if ((await rows.FindAsync<SysImportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var current))
            {
                // 进度写到 99 为止，100 留给收尾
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
    /// <param name="job">导入作业</param>
    /// <param name="task">导入任务</param>
    /// <param name="columns">认出的列，结果文件照这些列写</param>
    /// <param name="lines">全部数据行，失败原因已经记在行上</param>
    /// <param name="temp">临时文件路径，结果文件的临时路径由它加扩展名得出</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写不进就返回那个失败</returns>
    private async Task<Result> FinishAsync(ImportJob job, SysImportTask task, IReadOnlyList<ImportColumn> columns, List<ImportLine> lines, string temp, CancellationToken cancellationToken)
    {
        var failed = lines.Where(static l => l.Errors.Count > 0).ToList();
        var errors = failed.SelectMany(static l => l.Errors).ToList();
        // 结果文件与源文件同格式，改好后可以直接再导一遍
        var format = Path.GetExtension(task.SourceFileName).Equals(".xlsx", StringComparison.OrdinalIgnoreCase) ? ExportFormat.Xlsx : ExportFormat.Csv;
        var resultPath = temp + ExportSinks.ExtensionOf(format);
        try
        {
            return await InCallAsync(job, async context =>
            {
                SysFile? result = null;
                // 全部成功就没有结果文件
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
                // 留一条导入历史：资源码取操作 ID 去掉动词，错误摘要只留前几条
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
                // 任务行已经不在：导入历史照留，没有任务可改
                if (!(await rows.FindAsync<SysImportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var current))
                {
                    return Result.Success();
                }

                // 执行中 → 成功：有失败的行也算导入完成，成功与失败的行数分开记，行错误只留一部分（全部在结果文件里）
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

    /// <summary>
    /// 把失败的行连同原因写成结果文件，存成临时文件
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="task">导入任务</param>
    /// <param name="format">结果文件的格式</param>
    /// <param name="columns">认出的列</param>
    /// <param name="failed">失败的行</param>
    /// <param name="path">本机临时路径</param>
    /// <returns>存好的结果文件；存不进就返回那个失败</returns>
    private async Task<Result<SysFile>> WriteResultAsync(InvocationContext context, SysImportTask task, ExportFormat format, IReadOnlyList<ImportColumn> columns, List<ImportLine> failed, string path)
    {
        var join = context.Localize(FilesMessages.ImportReasonJoin);
        var output = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
        await using (output.ConfigureAwait(false))
        {
            var sink = ExportSinks.Create(format, output);
            await using (sink.ConfigureAwait(false))
            {
                // 表头是原来的列，末尾加一列失败原因；单元格照抄源文件里的原文
                await sink.WriteRowAsync([.. columns.Select(static c => c.Title), context.Localize(FilesMessages.ImportReasonColumn)], context.CancellationToken).ConfigureAwait(false);
                foreach (var line in failed)
                {
                    // 一行可能有几个原因：字段的错误带上字段名，整行的错误只写原因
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
            // 文件名由源文件名拼出：去掉不能做文件名的字符，去完为空就叫 import，太长截到 200 个字符
            var name = string.Concat(context.Localize(FilesMessages.ImportResultFileName, MessageArguments.Of(("name", stem))).Split(Path.GetInvalidFileNameChars())).Trim();
            var fileName = (name.Length == 0 ? "import" : name[..Math.Min(name.Length, 200)]) + ExportSinks.ExtensionOf(format);
            var remark = context.Localize(FilesMessages.ImportResultRemark, MessageArguments.Of(("name", task.TaskName)));
            var details = new FileDetails(FileAccessLevel.Authenticated, IsTemporary: true, clock.GetUtcNow().Add(ResultLifetime), ImportTaskService.SourceTag, remark);
            return await files.UploadAsync(context, content, fileName, ExportSinks.ContentTypeOf(format), details, FileTypeRule.Trusted, source: ImportTaskService.ResultTag).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 以发起人的身份开一次调用执行 <paramref name="action"/>
    /// </summary>
    /// <remarks>
    /// 全管道、自带工作单元；失败时错误信息按发起人提交时的区域翻译
    /// </remarks>
    /// <param name="job">导入作业</param>
    /// <param name="action">在调用里执行的动作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用的结果；失败时错误信息已翻译</returns>
    private async Task<Result> InCallAsync(ImportJob job, Func<InvocationContext, Task<Result>> action, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, cancellationToken);
        context.SetCredential(job.Credential);
        // 动作的结果交给管道：成功提交，失败回滚
        var outcome = await app.InvokeAsync(context, async inner => inner.SetOutcome(await action(inner).ConfigureAwait(false))).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            return outcome.Error!.WithText(context.Localize(outcome.Error!));
        }

        return outcome;
    }

    /// <summary>
    /// 把任务记为失败并告诉发起人
    /// </summary>
    /// <remarks>
    /// 独立的短事务，按 ID 改，不依赖发起人的凭据（这时可能已经用不了）。任务已经成功或已删除时没有改到行，不再推失败
    /// </remarks>
    /// <param name="job">导入作业</param>
    /// <param name="message">失败原因，超过 1000 个字符截断</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task FailAsync(ImportJob job, string message, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var reason = Texts.Clip(message, 1000);
        var taskId = job.TaskId;
        var updated = 0;
        var written = await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            // 已成功的不改回失败：数据已经导进去了；删掉的也不再动
            updated = await unitOfWork.ConnectionFor(typeof(SysImportTask)).Updateable<SysImportTask>()
                .SetColumns(t => new SysImportTask { Status = ImportTaskStatus.Failed, ErrorMessage = reason, FinishedAt = now })
                .Where(t => t.Id == taskId && !t.IsDeleted && t.Status != ImportTaskStatus.Success)
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        // 记不进只写日志、仍往下推；一行都没改到说明任务已经成功或已删除，不推失败
        if (written.IsFailure)
        {
            LogFailNotRecorded(logger, taskId, written.Error!.Code);
        }
        else if (updated == 0)
        {
            return;
        }

        // 在管道外推送，立即发出；用不取消的令牌，应用停止时也让发起人收到结局
        await using var scope = scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, CancellationToken.None);
        await PushAsync(scope.ServiceProvider, job, TaskProgressPayload.Failed(TaskIdOf(job), context.Localize(FilesMessages.ImportProgressFailed, MessageArguments.Of(("name", job.TaskName))), reason)).ConfigureAwait(false);
    }

    /// <summary>
    /// 进度推送用的任务标识
    /// </summary>
    /// <remarks>
    /// 带 <c>import:</c> 前缀，与导出的任务区分开；同一标识的进度在前端收成一条
    /// </remarks>
    /// <param name="job">导入作业</param>
    /// <returns>任务标识</returns>
    private static string TaskIdOf(ImportJob job) => $"import:{job.TaskId}";

    /// <summary>
    /// 「正在导入」的进度标题，按发起人的区域
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="job">导入作业</param>
    /// <returns>标题</returns>
    private static string RunningLabel(InvocationContext context, ImportJob job)
        => context.Localize(FilesMessages.ImportProgressRunning, MessageArguments.Of(("name", job.TaskName)));

    /// <summary>
    /// 开一个带发起人区域的调用上下文
    /// </summary>
    /// <param name="services">这次调用的服务作用域</param>
    /// <param name="job">导入作业，取它的区域</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用上下文；还没带凭据</returns>
    private static InvocationContext ContextOf(IServiceProvider services, ImportJob job, CancellationToken cancellationToken)
        => App.CreateContext(services, new InvocationContextOptions { Baggage = job.Locale is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { [BaggageKeys.Locale] = job.Locale } }, cancellationToken);

    /// <summary>
    /// 把进度推给发起人在这一侧的连接
    /// </summary>
    /// <remarks>
    /// 调用管道里随提交发出，管道外立即发出；推送只改善观感，取消令牌不传进去。没装 Realtime 即不推
    /// </remarks>
    /// <param name="services">服务作用域</param>
    /// <param name="job">导入作业，取所在的侧与发起人</param>
    /// <param name="payload">进度内容</param>
    private static async Task PushAsync(IServiceProvider services, ImportJob job, TaskProgressPayload payload)
    {
        foreach (var push in services.GetServices<IRealtimePush>())
        {
            await push.SendAsync(RealtimeHubs.Notification, RealtimeAudience.UsersIn(job.Side, [job.RequesterId]), RealtimeMethods.TaskProgress, payload, FilesJsonContext.Default.TaskProgressPayload, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 记一条错误：导入任务抛了异常
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="taskId">任务 ID</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Import task {TaskId} crashed.")]
    private static partial void LogImportCrashed(ILogger logger, Exception exception, Guid taskId);

    /// <summary>
    /// 记一条警告：一直等不到任务，作业丢弃
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="taskId">任务 ID</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Import task {TaskId} was never committed by its submitting call; the job is dropped.")]
    private static partial void LogTaskNotFound(ILogger logger, Guid taskId);

    /// <summary>
    /// 记一条警告：失败没能记到任务上
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="taskId">任务 ID</param>
    /// <param name="code">没记进去的错误码</param>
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
