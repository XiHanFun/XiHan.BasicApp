// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Linq.Expressions;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Authentication;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 一个待执行的导出
/// </summary>
/// <remarks>
/// 时区只在作业里：没执行完的任务不会由别的进程续跑，不用落库
/// </remarks>
/// <param name="TaskId">任务 ID</param>
/// <param name="Side">任务所在的侧</param>
/// <param name="TaskName">任务名称</param>
/// <param name="RequesterId">发起人</param>
/// <param name="Locale">发起人提交时的区域；调用没带即为空</param>
/// <param name="Credential">发起人的凭据</param>
/// <param name="Zone">导出时区；为空时时间列照原文写</param>
public sealed record ExportJob(Guid TaskId, string Side, string TaskName, Guid RequesterId, string? Locale, AuthenticationCredential Credential, TimeZoneInfo? Zone = null)
    : FileTaskJob(TaskId, Side, TaskName, RequesterId, Locale, Credential);

/// <summary>
/// 导出执行：以发起人的身份在后台逐页调列表操作并写出结果文件
/// </summary>
/// <remarks>
/// 行随到随写进临时文件，写完经 <see cref="FileService"/> 存成临时文件（7 天到期，访问级别「已登录」），任务记下结果文件
/// 进度每一千行或到 99% 推一次，随写任务表的那次调用提交后发出。排队、领取与失败收尾见 <see cref="FileTaskRunner{TJob, TTask}"/>
/// </remarks>
/// <param name="queue">导出队列</param>
/// <param name="scopes">作用域工厂</param>
/// <param name="app">应用（执行管道）</param>
/// <param name="tenantSchemas">租户的独立库</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed class ExportRunner(FileTaskJobs<ExportJob> queue, IServiceScopeFactory scopes, App app, TenantSchemas tenantSchemas, TimeProvider clock, ILogger<ExportRunner> logger)
    : FileTaskRunner<ExportJob, SysExportTask>(queue, scopes, app, tenantSchemas, clock, logger)
{
    /// <summary>
    /// 一次取多少行（列表操作的页大小上限）
    /// </summary>
    public const int PageSize = 500;

    /// <summary>
    /// 一次导出至多多少行
    /// </summary>
    /// <remarks>
    /// 多出来的不写，完成时告诉发起人没有导全
    /// </remarks>
    public long MaxRows { get; init; } = 1_000_000;

    /// <summary>
    /// 结果文件保留多久
    /// </summary>
    public static readonly TimeSpan ResultLifetime = TimeSpan.FromDays(7);

    /// <summary>
    /// 每写多少行推一次进度
    /// </summary>
    private const long ProgressStep = 1000;

    /// <inheritdoc />
    protected override string Kind => "export";

    /// <inheritdoc />
    protected override string RunningMessage => FilesMessages.ExportProgressRunning;

    /// <inheritdoc />
    protected override string FailedMessage => FilesMessages.ExportProgressFailed;

    /// <inheritdoc />
    protected override Expression<Func<SysExportTask, bool>> Unfinished => static t => t.Status == ExportTaskStatus.Pending || t.Status == ExportTaskStatus.Processing;

    /// <inheritdoc />
    protected override Expression<Func<SysExportTask, bool>> NotSucceeded => static t => t.Status != ExportTaskStatus.Success;

    /// <inheritdoc />
    protected override Expression<Func<SysExportTask, bool>> Expired(DateTimeOffset before) => t => !t.HeartbeatAt.HasValue || t.HeartbeatAt < before;

    /// <inheritdoc />
    protected override Expression<Func<SysExportTask, SysExportTask>> Alive(DateTimeOffset now) => t => new SysExportTask { HeartbeatAt = now };

    /// <inheritdoc />
    protected override bool Start(SysExportTask task)
    {
        ArgumentNullException.ThrowIfNull(task);
        if (task.Status != ExportTaskStatus.Pending)
        {
            return false;
        }

        task.Status = ExportTaskStatus.Processing;
        task.StartedAt = Clock.GetUtcNow();
        return true;
    }

    /// <inheritdoc />
    protected override bool IsRunning(SysExportTask task) => task is { Status: ExportTaskStatus.Processing, StartedAt: not null };

    /// <inheritdoc />
    protected override Expression<Func<SysExportTask, SysExportTask>> Failed(string reason, DateTimeOffset now)
        => t => new SysExportTask { Status = ExportTaskStatus.Failed, ErrorMessage = reason, FinishedAt = now };

    /// <summary>
    /// 执行一个导出：领取、写临时文件、存成结果文件
    /// </summary>
    /// <remarks>
    /// 任一步失败都把任务记为失败并告诉发起人，临时文件不论成败都删
    /// </remarks>
    /// <param name="job">导出作业</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>表示执行的任务</returns>
    protected override async Task ExecuteAsync(ExportJob job, CancellationToken cancellationToken)
    {
        var task = await ClaimAsync(job, cancellationToken).ConfigureAwait(false);
        // 没领到：任务已取消、已删除或一直没提交，失败的情况里面已经记过
        if (task is null)
        {
            return;
        }

        var columns = ExportColumn.Parse(task.FieldsSnapshot);
        // 先把全部行写进本机临时文件，写完整了再存进文件库，中途失败不会留下半份结果
        var temp = TempPath();
        try
        {
            var written = await WriteAsync(job, task, columns, temp, cancellationToken).ConfigureAwait(false);
            if (!written.TryGetValue(out var matched))
            {
                await FailAsync(job, written.Error!.Message, cancellationToken).ConfigureAwait(false);
                return;
            }

            var saved = await SaveAsync(job, task, temp, matched, cancellationToken).ConfigureAwait(false);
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
    /// <returns>符合条件的行数，可能超过写进文件的行数；哪一页取不到或进度写不进就返回那个失败</returns>
    private async Task<Result<long>> WriteAsync(ExportJob job, SysExportTask task, IReadOnlyList<ExportColumn> columns, string temp, CancellationToken cancellationToken)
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
        long matched = 0;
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

                    // 总行数封顶在一次导出的上限，多出来的行不写；封顶之前的数留着，完成时说明没有导全
                    matched = single ? result.Items.Count : result.Total;
                    total = Math.Min(matched, MaxRows);
                    foreach (var item in result.Items)
                    {
                        if (processed >= MaxRows)
                        {
                            break;
                        }

                        await sink.WriteRowAsync([.. columns.Select(c => c.TextOf(item, job.Zone))], cancellationToken).ConfigureAwait(false);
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
                        return reported.Error!;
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

        return matched;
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
    /// <param name="matched">符合条件的行数；超过一次导出的上限即没有导全</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文件存不进就返回那个失败</returns>
    private async Task<Result> SaveAsync(ExportJob job, SysExportTask task, string temp, long matched, CancellationToken cancellationToken)
    {
        var extension = ExportSinks.ExtensionOf(task.Format);
        var fileName = FileNameOf(task.TaskName) + extension;
        return await InCallAsync(job, async context =>
        {
            var files = context.Services.GetRequiredService<FileService>();
            var rows = context.Services.GetRequiredService<SideRows>();
            var source = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (source.ConfigureAwait(false))
            {
                // 结果文件是临时文件，到期由清理作业删；同一侧已登录即可换取下载地址
                var details = new FileDetails(FileAccessLevel.Authenticated, IsTemporary: true, Clock.GetUtcNow().Add(ResultLifetime), "export", context.Localize(FilesMessages.ExportResultRemark, new Dictionary<string, object?> { ["name"] = task.TaskName }));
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
                current.FinishedAt = Clock.GetUtcNow();
                var detail = context.Localize(FilesMessages.ExportProgressSucceededDetail, MessageArguments.Of(("count", current.ProcessedCount)));
                // 没有导全的在完成提示与任务上都写明，免得把文件当成全部数据用
                if (matched > MaxRows)
                {
                    detail = context.Localize(FilesMessages.ExportProgressTruncatedDetail, MessageArguments.Of(("count", current.ProcessedCount), ("total", matched)));
                    current.ErrorMessage = detail;
                }

                await rows.UpdateAsync(current, context.CancellationToken).ConfigureAwait(false);
                var label = context.Localize(FilesMessages.ExportProgressSucceeded, MessageArguments.Of(("name", job.TaskName)));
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
        var response = await InvokeOperationAsync(job, operationId, query, cancellationToken).ConfigureAwait(false);
        if (!response.TryGetValue(out var payload))
        {
            return response.Error!;
        }

        using var document = JsonDocument.Parse(payload);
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
}
