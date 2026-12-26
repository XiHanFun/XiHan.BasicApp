// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Files.Domain.Services;

/// <summary>
/// 一次导出提交的内容
/// </summary>
/// <param name="BusinessType">要导出的列表操作 ID</param>
/// <param name="TaskName">任务名称；为空按「操作 ID_时间」起名</param>
/// <param name="Scope">范围</param>
/// <param name="Format">格式</param>
/// <param name="QuerySnapshot">查询快照（分页请求 JSON）</param>
/// <param name="FieldsSnapshot">列快照（JSON）</param>
/// <param name="TimeZone">导出时区（IANA 名）；为空时时间列照原文写</param>
public sealed record ExportSubmission(string BusinessType, string? TaskName, ExportScope Scope, ExportFormat Format, string? QuerySnapshot, string FieldsSnapshot, string? TimeZone);

/// <summary>
/// 导出任务的提交、读取、取消与删除
/// </summary>
/// <remarks>
/// 提交写一条排队中的任务并入队，执行由 <see cref="ExportRunner"/> 在后台以发起人的身份完成；每人只看得到自己的任务
/// 要导出的是某个 <c>.list</c> 操作本身（不另写导出提供方），权限、数据范围与字段安全由那个操作照常判定；删除任务连同结果文件
/// </remarks>
/// <param name="rows">任务读写</param>
/// <param name="files">文件服务（删除结果文件）</param>
/// <param name="queue">导出队列</param>
/// <param name="registry">操作登记表</param>
/// <param name="ids">ID 生成器</param>
/// <param name="clock">时钟</param>
public sealed class ExportTaskService(SideRows rows, FileService files, FileTaskJobs<ExportJob> queue, OperationRegistry registry, IIdGenerator<Guid> ids, TimeProvider clock)
{
    /// <summary>
    /// 取调用方的用户 ID
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>用户 ID；没有登录用户为空</returns>
    public static Guid? RequesterOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return Guid.TryParse(context.GetSecurity().Principal.Id, out var userId) ? userId : null;
    }

    /// <summary>
    /// 提交一个导出任务
    /// </summary>
    /// <remarks>
    /// 校验要导出的列表操作、列与时区，写一条排队中的任务，把发起人这次调用的凭据带进作业入队
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="submission">提交内容</param>
    /// <returns>新任务</returns>
    public async Task<Result<SysExportTask>> SubmitAsync(InvocationContext context, ExportSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(submission);
        var businessType = submission.BusinessType.Trim();
        // 只能导出列表操作，而且要是登记过的
        if (!businessType.EndsWith(".list", StringComparison.Ordinal) || !registry.Find(businessType).HasValue)
        {
            return Error.Validation(FilesErrors.ExportTargetInvalid, FilesMessages.ExportTargetInvalid, MessageArguments.Of(("businessType", businessType)));
        }

        // 查询快照可以不带；带了就要是 JSON 对象，后台靠它还原发起人当时的查询
        if (!string.IsNullOrWhiteSpace(submission.QuerySnapshot) && !IsJsonObject(submission.QuerySnapshot))
        {
            return Error.Validation(FilesErrors.ExportQueryInvalid, FilesMessages.ExportQueryInvalid);
        }

        // 一列都没选就没有东西可导
        if (ExportColumn.Parse(submission.FieldsSnapshot).Count == 0)
        {
            return Error.Validation(FilesErrors.ExportColumnsRequired, FilesMessages.ExportColumnsRequired);
        }

        // 时区可以不带，时间列就照原文写；带了就要认得，不拿别的时区顶替
        TimeZoneInfo? zone = null;
        if (!string.IsNullOrWhiteSpace(submission.TimeZone) && !TimeZoneInfo.TryFindSystemTimeZoneById(submission.TimeZone.Trim(), out zone))
        {
            return Error.Validation(FilesErrors.ExportTimeZoneInvalid, FilesMessages.ExportTimeZoneInvalid, MessageArguments.Of(("timeZone", submission.TimeZone)));
        }

        // 后台要以发起人的身份调列表操作，拿不到他的凭据就执行不了
        if (!context.FindCredential().TryGetValue(out var credential) || RequesterOf(context) is not { } requester)
        {
            return Error.Unavailable(FilesErrors.ExportCredentialMissing, FilesMessages.ExportCredentialMissing);
        }

        var side = SideRows.SideOf(context);
        var name = submission.TaskName?.Trim();
        var task = new SysExportTask
        {
            Id = ids.NewId(),
            TenantId = side,
            BusinessType = businessType,
            TaskName = string.IsNullOrEmpty(name) ? $"{businessType}_{clock.GetUtcNow():yyyyMMddHHmmss}" : name,
            Scope = submission.Scope,
            Format = submission.Format,
            Status = ExportTaskStatus.Pending,
            QuerySnapshot = string.IsNullOrWhiteSpace(submission.QuerySnapshot) ? null : submission.QuerySnapshot,
            FieldsSnapshot = submission.FieldsSnapshot,
            RequesterId = requester,
            HeartbeatAt = clock.GetUtcNow(),
        };
        await rows.InsertAsync(task, context.CancellationToken).ConfigureAwait(false);
        // 入队早于本次事务提交，后台读不到任务时会稍等再读。凭据只放在内存的作业里，不写进任务表
        queue.Enqueue(new ExportJob(task.Id, side, task.TaskName, requester, context.TryGetBaggage(BaggageKeys.Locale, out var locale) ? locale : null, credential, zone));
        return task;
    }

    /// <summary>
    /// 调用方自己的一个任务
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="id">任务 ID</param>
    /// <returns>任务；不存在或不是自己的为失败</returns>
    public async Task<Result<SysExportTask>> FindAsync(InvocationContext context, Guid id)
    {
        ArgumentNullException.ThrowIfNull(context);
        var requester = RequesterOf(context);
        if (requester is not null && (await rows.FindAsync<SysExportTask>(SideRows.SideOf(context), id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var task) && task.RequesterId == requester)
        {
            return task;
        }

        return Error.NotFound(FilesErrors.ExportTaskNotFound, FilesMessages.ExportTaskNotFound, MessageArguments.Of(("id", id)));
    }

    /// <summary>
    /// 取消：只在排队中，记为失败并写明已取消
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="task">任务</param>
    /// <returns>结果</returns>
    public async Task<Result> CancelAsync(InvocationContext context, SysExportTask task)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(task);
        // 已经开始执行的停不下来，只有排队中的能取消
        if (task.Status != ExportTaskStatus.Pending)
        {
            return Error.Conflict(FilesErrors.ExportNotPending, FilesMessages.ExportNotPending, MessageArguments.Of(("status", task.Status)));
        }

        // 排队中 → 失败，写明是取消的；后台只领排队中的任务，取到它的作业会直接跳过
        task.Status = ExportTaskStatus.Failed;
        task.ErrorMessage = context.Localize(FilesMessages.ExportCancelled);
        task.FinishedAt = clock.GetUtcNow();
        await rows.UpdateAsync(task, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 删除自己的任务，连同结果文件（执行中的任务等它结束）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="taskIds">任务 ID</param>
    /// <returns>逐项结果</returns>
    public async Task<BatchResult> DeleteAsync(InvocationContext context, IReadOnlyList<Guid> taskIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(taskIds);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项处理：不存在、不是自己的记为失败，不影响其余的
        foreach (var id in taskIds.Distinct())
        {
            var found = await FindAsync(context, id).ConfigureAwait(false);
            if (!found.TryGetValue(out var task))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            // 执行中的还在写结果文件，等它结束再删
            if (task.Status == ExportTaskStatus.Processing)
            {
                failed.Add(new BatchFailure(id, FilesErrors.ExportNotPending, FilesMessages.ExportNotPending.L(("status", task.Status))));
                continue;
            }

            // 有结果文件的连文件一起删
            if (task.FileId is { } fileId)
            {
                await files.DeleteAsync(task.TenantId, [fileId], context.CancellationToken).ConfigureAwait(false);
            }

            await rows.SoftDeleteAsync(task, context.CancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 文本是不是 JSON 对象
    /// </summary>
    /// <param name="json">文本</param>
    /// <returns>是 JSON 对象为 <see langword="true"/>，不是合法的 JSON 也算不是</returns>
    private static bool IsJsonObject(string json)
    {
        try
        {
            return JsonNode.Parse(json) is JsonObject;
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }
    }
}
