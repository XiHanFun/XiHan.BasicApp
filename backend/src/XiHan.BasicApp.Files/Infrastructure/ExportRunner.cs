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
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Authentication;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 一个待执行的导出：任务、所在的侧、发起人与这次调用的凭据
/// </summary>
/// <remarks>
/// 只在内存里，不落库
/// </remarks>
/// <param name="TaskId">任务 ID</param>
/// <param name="Side">任务所在的侧</param>
/// <param name="TaskName">任务名称（进度文案用，失败时任务可能还没读出来）</param>
/// <param name="RequesterId">发起人（进度推给他）</param>
/// <param name="Locale">发起人提交时的区域；调用没带即为空</param>
/// <param name="Credential">发起人的凭据</param>
public sealed record ExportJob(Guid TaskId, string Side, string TaskName, Guid RequesterId, string? Locale, AuthenticationCredential Credential);

/// <summary>
/// 导出队列（进程内）：提交时入队，后台循环取出执行
/// </summary>
/// <remarks>
/// 进程重启时队列里的作业随之丢失，对应任务在启动时记为中断
/// </remarks>
public sealed class ExportJobs
{
    private readonly Channel<ExportJob> _channel = Channel.CreateUnbounded<ExportJob>(new UnboundedChannelOptions { SingleReader = false, SingleWriter = false });

    /// <summary>
    /// 入队
    /// </summary>
    /// <param name="job">作业</param>
    /// <returns>入队成功为 <see langword="true"/>（队列已关闭为 <see langword="false"/>）</returns>
    public bool Enqueue(ExportJob job) => _channel.Writer.TryWrite(job);

    /// <summary>
    /// 依次取出作业，直到取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>作业</returns>
    public IAsyncEnumerable<ExportJob> ReadAllAsync(CancellationToken cancellationToken) => _channel.Reader.ReadAllAsync(cancellationToken);
}

/// <summary>
/// 导出执行：以发起人的身份在后台逐页调列表操作并写出结果文件
/// </summary>
/// <remarks>
/// 至多并发 2。以发起人的凭据新开调用、经全管道逐页调列表操作（授权、租户、数据范围与字段安全都与发起人自己查询一致），
/// 行随到随写进临时文件，写完经 <see cref="FileService"/> 存成临时文件（7 天到期，访问级别「已登录」），任务记下结果文件
/// 凭据过期或会话吊销即失败；失败与中断经独立的短事务记到任务上（那时发起人的凭据可能已经用不了）
/// 进度经 <see cref="RealtimeMethods.TaskProgress"/> 推给发起人（每一千行或到 99% 推一次）：随写任务表的那次调用提交后发出，文案与错误按发起人提交时的区域翻译。没装 Realtime 即不推，任务表照常记
/// </remarks>
/// <param name="queue">导出队列</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="app">应用（执行管道）</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed partial class ExportRunner(ExportJobs queue, IServiceScopeFactory scopes, App app, TimeProvider clock, ILogger<ExportRunner> logger)
{
    /// <summary>
    /// 一次取多少行（列表操作的页大小上限）
    /// </summary>
    public const int PageSize = 500;

    /// <summary>
    /// 一次导出至多多少行
    /// </summary>
    public const long MaxRows = 1_000_000;

    /// <summary>
    /// 结果文件保留多久
    /// </summary>
    public static readonly TimeSpan ResultLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// 每写多少行推一次进度
    /// </summary>
    private const long ProgressStep = 1000;

    /// <summary>
    /// 后台循环：并发执行队列里的作业，直到取消
    /// </summary>
    /// <param name="cancellationToken">取消令牌（应用停止）</param>
    /// <returns>循环结束</returns>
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
                    LogExportCrashed(logger, exception, job.TaskId);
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
    /// 启动时把上次没执行完的任务记为中断
    /// </summary>
    /// <remarks>
    /// 没执行完即排队中、执行中：它们的凭据只在上个进程的内存里
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<Result> InterruptLeftoversAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        return StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            await unitOfWork.ConnectionFor(typeof(SysExportTask)).Updateable<SysExportTask>()
                .SetColumns(t => new SysExportTask { Status = ExportTaskStatus.Failed, ErrorMessage = "interrupted", FinishedAt = now })
                .Where(t => !t.IsDeleted && (t.Status == ExportTaskStatus.Pending || t.Status == ExportTaskStatus.Processing))
                .ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken);
    }

    /// <summary>
    /// 执行一个导出：领取、写临时文件、存成结果文件
    /// </summary>
    /// <remarks>
    /// 任一步失败都把任务记为失败并告诉发起人，临时文件不论成败都删
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task ExecuteAsync(ExportJob job, CancellationToken cancellationToken)
    {
        var claimed = await ClaimAsync(job, cancellationToken).ConfigureAwait(false);
        // 没领到：任务已取消、已删除或一直没提交，失败的情况里面已经记过
        if (claimed is null)
        {
            return;
        }

        var (task, columns) = claimed.Value;
        // 先把全部行写进本机临时文件，写完整了再存进文件库，中途失败不会留下半份结果
        var temp = Path.Combine(Path.GetTempPath(), "xihan-export-" + Guid.NewGuid().ToString("N"));
        try
        {
            var written = await WriteAsync(job, task, columns, temp, cancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                await FailAsync(job, written.Error!.Message, cancellationToken).ConfigureAwait(false);
                return;
            }

            var saved = await SaveAsync(job, task, temp, cancellationToken).ConfigureAwait(false);
            if (saved.IsFailure)
            {
                await FailAsync(job, saved.Error!.Message, cancellationToken).ConfigureAwait(false);
            }
        }
        finally
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>
    /// 领取一个排队中的任务
    /// </summary>
    /// <remarks>
    /// 任务可能还没随提交调用一起提交，读不到时稍等再读；只领排队中的（取消的不再执行）
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>领到的任务与解析好的列；不用执行时为空</returns>
    private async Task<(SysExportTask Task, IReadOnlyList<ExportColumn> Columns)?> ClaimAsync(ExportJob job, CancellationToken cancellationToken)
    {
        // 最多等 10 秒（40 次、每次隔 250 毫秒），等提交调用的事务落库
        for (var attempt = 0; attempt < 40; attempt++)
        {
            SysExportTask? found = null;
            var outcome = await InCallAsync(job, async context =>
            {
                var rows = context.Services.GetRequiredService<SideRows>();
                // 还读不到：这次按成功收尾，由外面稍等再读
                if (!(await rows.FindAsync<SysExportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var task))
                {
                    return Result.Success();
                }

                // 排队中 → 执行中，并推第一条进度；别的状态（已取消）不动，外面据此放弃
                if (task.Status == ExportTaskStatus.Pending)
                {
                    task.Status = ExportTaskStatus.Processing;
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
                return found.Status == ExportTaskStatus.Processing && found.StartedAt is not null ? (found, ExportColumn.Parse(found.FieldsSnapshot)) : null;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250), cancellationToken).ConfigureAwait(false);
        }

        // 等完仍没有：提交调用回滚了，或排队时就被删了，丢弃这个作业
        LogTaskNotFound(logger, job.TaskId);
        return null;
    }

    /// <summary>
    /// 逐页调列表操作，把行写进临时文件
    /// </summary>
    /// <remarks>
    /// 每写完一页就更新任务上的行数与进度，满一千行或到 99% 再推给发起人
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="task">导出任务</param>
    /// <param name="columns">要导出的列</param>
    /// <param name="temp">临时文件路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一页取不到或进度写不进就返回那个失败</returns>
    private async Task<Result> WriteAsync(ExportJob job, SysExportTask task, IReadOnlyList<ExportColumn> columns, string temp, CancellationToken cancellationToken)
    {
        // 以提交时的查询快照为底；范围是全部时去掉筛选与关键字，只留排序
        var query = (string.IsNullOrWhiteSpace(task.QuerySnapshot) ? null : JsonNode.Parse(task.QuerySnapshot) as JsonObject) ?? [];
        if (task.Scope == ExportScope.All)
        {
            query["filters"] = new JsonArray();
            query["keyword"] = null;
        }

        // 只导当前页：照快照里的页码与页大小取一页；其余从第一页起、按最大页一直取到底
        var single = task.Scope == ExportScope.CurrentPage;
        var startIndex = single && query["page"]?["index"]?.GetValue<int>() is { } index and > 0 ? index : 1;
        var size = single && query["page"]?["size"]?.GetValue<int>() is { } given and > 0 ? Math.Min(given, PageSize) : PageSize;
        var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous);
        await using (output.ConfigureAwait(false))
        {
            var sink = ExportSinks.Create(task.Format, output);
            await using (sink.ConfigureAwait(false))
            {
                // 表头先写，再一页一页写数据行
                await sink.WriteRowAsync([.. columns.Select(static c => c.Title)], cancellationToken).ConfigureAwait(false);
                long processed = 0;
                long total = 0;
                long notified = 0;
                for (var page = startIndex; ; page++)
                {
                    query["page"] = new JsonObject { ["index"] = page, ["size"] = size };
                    var fetched = await PageAsync(job, task.BusinessType, query, cancellationToken).ConfigureAwait(false);
                    if (!fetched.TryGetValue(out var result))
                    {
                        return fetched.Error!;
                    }

                    // 总行数封顶在一次导出的上限，多出来的行不写
                    total = single ? result.Items.Count : Math.Min(result.Total, MaxRows);
                    foreach (var item in result.Items)
                    {
                        if (processed >= MaxRows)
                        {
                            break;
                        }

                        await sink.WriteRowAsync([.. columns.Select(c => c.TextOf(item))], cancellationToken).ConfigureAwait(false);
                        processed++;
                    }

                    // 进度写到 99 为止，100 留给结果文件存好之后
                    var progress = total == 0 ? 100 : (int)Math.Min(99, processed * 100 / total);
                    var notify = processed - notified >= ProgressStep || progress >= 99;
                    // 每页都更新任务表，推送按步长来，免得行数多时刷屏；任务行不在了就只是不更新
                    var reported = await InCallAsync(job, async context =>
                    {
                        var rows = context.Services.GetRequiredService<SideRows>();
                        if ((await rows.FindAsync<SysExportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var current))
                        {
                            current.TotalCount = total;
                            current.ProcessedCount = processed;
                            current.Progress = progress;
                            await rows.UpdateAsync(current, context.CancellationToken).ConfigureAwait(false);
                            if (notify)
                            {
                                var detail = context.Localize(FilesMessages.ExportProgressRows, MessageArguments.Of(("processed", processed), ("total", total)));
                                await PushAsync(context.Services, job, TaskProgressPayload.Running(TaskIdOf(job), RunningLabel(context, job), detail, progress)).ConfigureAwait(false);
                            }
                        }

                        return Result.Success();
                    }, cancellationToken).ConfigureAwait(false);
                    if (reported.IsFailure)
                    {
                        return reported;
                    }

                    if (notify)
                    {
                        notified = processed;
                    }

                    // 取完的三种情况：只要一页、这一页没装满、写够总行数
                    if (single || result.Items.Count < size || processed >= total)
                    {
                        break;
                    }
                }

                // 收尾补齐文件结构，没有这一步 XLSX 打不开
                await sink.CompleteAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 把临时文件存成结果文件，任务记为成功
    /// </summary>
    /// <remarks>
    /// 存文件与改任务在同一次调用里，一起提交或一起回滚
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="task">导出任务</param>
    /// <param name="temp">写好的临时文件路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文件存不进就返回那个失败</returns>
    private async Task<Result> SaveAsync(ExportJob job, SysExportTask task, string temp, CancellationToken cancellationToken)
    {
        var extension = ExportSinks.ExtensionOf(task.Format);
        // 用任务名起文件名：去掉不能做文件名的字符，去完为空就叫 export，太长截到 200 个字符
        var name = string.Concat(task.TaskName.Split(Path.GetInvalidFileNameChars())).Trim();
        var fileName = (name.Length == 0 ? "export" : name[..Math.Min(name.Length, 200)]) + extension;
        return await InCallAsync(job, async context =>
        {
            var files = context.Services.GetRequiredService<FileService>();
            var rows = context.Services.GetRequiredService<SideRows>();
            var source = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (source.ConfigureAwait(false))
            {
                // 结果文件是临时文件，到期由清理作业删；同一侧已登录即可换取下载地址
                var details = new FileDetails(FileAccessLevel.Authenticated, IsTemporary: true, clock.GetUtcNow().Add(ResultLifetime), "export", context.Localize(FilesMessages.ExportResultRemark, new Dictionary<string, object?> { ["name"] = task.TaskName }));
                var uploaded = await files.UploadAsync(context, source, fileName, ExportSinks.ContentTypeOf(task.Format), details, FileTypeRule.Trusted).ConfigureAwait(false);
                if (!uploaded.TryGetValue(out var file))
                {
                    return uploaded.Error!;
                }

                // 任务行已经不在：没有可改的，文件到期由清理作业删
                if (!(await rows.FindAsync<SysExportTask>(job.Side, job.TaskId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var current))
                {
                    return Result.Success();
                }

                // 执行中 → 成功，记下结果文件，再推完成；点开落到导出中心
                current.Status = ExportTaskStatus.Success;
                current.Progress = 100;
                current.FileId = file.Id;
                current.FileName = file.OriginalName;
                current.FileSize = file.Size;
                current.FinishedAt = clock.GetUtcNow();
                await rows.UpdateAsync(current, context.CancellationToken).ConfigureAwait(false);
                var label = context.Localize(FilesMessages.ExportProgressSucceeded, MessageArguments.Of(("name", job.TaskName)));
                var detail = context.Localize(FilesMessages.ExportProgressSucceededDetail, MessageArguments.Of(("count", current.ProcessedCount)));
                await PushAsync(context.Services, job, TaskProgressPayload.Succeeded(TaskIdOf(job), label, detail, FilesPages.ExportCenter.Route)).ConfigureAwait(false);
                return Result.Success();
            }
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 以发起人的身份调一页列表操作（全管道），取出 <c>items</c> 与 <c>total</c>
    /// </summary>
    /// <remarks>
    /// 一次返回整份的列表没有 <c>total</c>，按取到的行数算；树形列表（项带 <c>children</c> 数组）按先序展开成行
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="operationId">要调的列表操作 ID</param>
    /// <param name="query">分页请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这一页的行与总行数；操作被拒（没有权限、凭据过期）时返回翻译好的失败</returns>
    private async Task<Result<(IReadOnlyList<JsonElement> Items, long Total)>> PageAsync(ExportJob job, string operationId, JsonObject query, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var context = ContextOf(scope.ServiceProvider, job, cancellationToken);
        // 带上发起人的凭据，权限与数据范围由列表操作自己判定
        context.SetCredential(job.Credential);
        var invoker = scope.ServiceProvider.GetRequiredService<IOperationInvoker>();
        var response = await invoker.InvokeAsync(context, new OperationRequest(operationId, Encoding.UTF8.GetBytes(query.ToJsonString()))).ConfigureAwait(false);
        if (!response.IsSuccess)
        {
            return response.Outcome.Error!.WithText(context.Localize(response.Outcome.Error!));
        }

        using var document = JsonDocument.Parse(response.Payload);
        var root = document.RootElement;
        var items = new List<JsonElement>();
        if (root.TryGetProperty("items", out var array) && array.ValueKind == JsonValueKind.Array)
        {
            Flatten(array, items);
        }

        // 没有 total 的是一次给全的列表，取到多少就是多少
        var total = root.TryGetProperty("total", out var count) && count.TryGetInt64(out var value) ? value : items.Count;
        return (items, total);
    }

    /// <summary>
    /// 把树形的行按先序展开成平的行
    /// </summary>
    /// <param name="nodes">同一层的行</param>
    /// <param name="rows">展开的结果，往里追加</param>
    private static void Flatten(JsonElement nodes, List<JsonElement> rows)
    {
        foreach (var node in nodes.EnumerateArray())
        {
            // 复制一份：外面的 JSON 文档用完就释放，原节点随之失效。上级在前，下级紧跟其后
            rows.Add(node.Clone());
            if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty("children", out var children) && children.ValueKind == JsonValueKind.Array)
            {
                Flatten(children, rows);
            }
        }
    }

    /// <summary>
    /// 以发起人的身份开一次调用执行 <paramref name="action"/>
    /// </summary>
    /// <remarks>
    /// 全管道、自带工作单元；失败时错误信息按发起人提交时的区域翻译
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="action">在调用里执行的动作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用的结果；失败时错误信息已翻译</returns>
    private async Task<Result> InCallAsync(ExportJob job, Func<InvocationContext, Task<Result>> action, CancellationToken cancellationToken)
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
    /// 记失败并告诉发起人
    /// </summary>
    /// <remarks>
    /// 独立的短事务，按 ID 改，不依赖发起人的凭据。任务已经成功或已删除时没有改到行，不再推失败；记不下来也照推，灵动岛那一条要收尾
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="message">失败原因，超过 1000 个字符截断</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task FailAsync(ExportJob job, string message, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var reason = Texts.Clip(message, 1000);
        var taskId = job.TaskId;
        var updated = 0;
        var written = await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            // 已成功的不改回失败：结果文件已经可用；删掉的也不再动
            updated = await unitOfWork.ConnectionFor(typeof(SysExportTask)).Updateable<SysExportTask>()
                .SetColumns(t => new SysExportTask { Status = ExportTaskStatus.Failed, ErrorMessage = reason, FinishedAt = now })
                .Where(t => t.Id == taskId && !t.IsDeleted && t.Status != ExportTaskStatus.Success)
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
        await PushAsync(scope.ServiceProvider, job, TaskProgressPayload.Failed(TaskIdOf(job), context.Localize(FilesMessages.ExportProgressFailed, MessageArguments.Of(("name", job.TaskName))), reason)).ConfigureAwait(false);
    }

    /// <summary>
    /// 进度推送用的任务标识
    /// </summary>
    /// <remarks>
    /// 带 <c>export:</c> 前缀，与导入的任务区分开；同一标识的进度在前端收成一条
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <returns>任务标识</returns>
    private static string TaskIdOf(ExportJob job) => $"export:{job.TaskId}";

    /// <summary>
    /// 「正在导出」的进度标题，按发起人的区域
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="job">导出作业</param>
    /// <returns>标题</returns>
    private static string RunningLabel(InvocationContext context, ExportJob job)
        => context.Localize(FilesMessages.ExportProgressRunning, MessageArguments.Of(("name", job.TaskName)));

    /// <summary>
    /// 开一个带发起人区域的调用上下文
    /// </summary>
    /// <param name="services">这次调用的服务作用域</param>
    /// <param name="job">导出作业，取它的区域</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>调用上下文；还没带凭据</returns>
    private static InvocationContext ContextOf(IServiceProvider services, ExportJob job, CancellationToken cancellationToken)
        => App.CreateContext(services, new InvocationContextOptions { Baggage = job.Locale is null ? null : new Dictionary<string, string>(StringComparer.Ordinal) { [BaggageKeys.Locale] = job.Locale } }, cancellationToken);

    /// <summary>
    /// 把进度推给发起人在这一侧的连接
    /// </summary>
    /// <remarks>
    /// 调用管道里随提交发出，管道外立即发出；推送只改善观感，取消令牌不传进去
    /// </remarks>
    /// <param name="services">服务作用域</param>
    /// <param name="job">导出作业，取所在的侧与发起人</param>
    /// <param name="payload">进度内容</param>
    private static async Task PushAsync(IServiceProvider services, ExportJob job, TaskProgressPayload payload)
    {
        foreach (var push in services.GetServices<IRealtimePush>())
        {
            await push.SendAsync(RealtimeHubs.Notification, RealtimeAudience.UsersIn(job.Side, [job.RequesterId]), RealtimeMethods.TaskProgress, payload, FilesJsonContext.Default.TaskProgressPayload, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 记一条错误：导出任务抛了异常
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="taskId">任务 ID</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Error, Message = "Export task {TaskId} crashed.")]
    private static partial void LogExportCrashed(ILogger logger, Exception exception, Guid taskId);

    /// <summary>
    /// 记一条警告：一直等不到任务，作业丢弃
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="taskId">任务 ID</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Export task {TaskId} was never committed by its submitting call; the job is dropped.")]
    private static partial void LogTaskNotFound(ILogger logger, Guid taskId);

    /// <summary>
    /// 记一条警告：失败没能记到任务上
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="taskId">任务 ID</param>
    /// <param name="code">没记进去的错误码</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The failure of export task {TaskId} was not recorded ({Code}).")]
    private static partial void LogFailNotRecorded(ILogger logger, Guid taskId, string code);
}
