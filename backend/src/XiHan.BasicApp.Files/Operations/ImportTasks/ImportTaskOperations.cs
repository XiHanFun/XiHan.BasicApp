// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Files.Operations.ImportTasks;

/// <summary>
/// 提交导入
/// </summary>
/// <remarks>
/// <c>POST /api/import-tasks:submit</c>。只要求登录；批量导入操作在执行时按发起人的身份照常判定权限、数据范围与字段安全
/// </remarks>
/// <param name="service">导入任务服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class SubmitImportTask(ImportTaskService service) : IOperation<SubmitImportTaskRequest, ImportTaskResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "import-tasks.submit";

    /// <inheritdoc />
    public async ValueTask<Result<ImportTaskResponse>> HandleAsync(SubmitImportTaskRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只写一条排队中的任务并入队就返回，真正的导入在后台执行，进度靠推送告诉发起人
        var submitted = await service.SubmitAsync(context, request.ToSubmission()).ConfigureAwait(false);
        if (!submitted.TryGetValue(out var task))
        {
            return submitted.Error!;
        }

        return ImportTaskResponse.From(task);
    }
}

/// <summary>
/// 取自己的一个导入任务：<c>GET /api/import-tasks/{id}</c>
/// </summary>
/// <param name="service">导入任务服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class GetImportTask(ImportTaskService service) : IOperation<ImportTaskIdRequest, ImportTaskResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "import-tasks.get";

    /// <inheritdoc />
    public async ValueTask<Result<ImportTaskResponse>> HandleAsync(ImportTaskIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只找得到本人的任务，别人的也答「不存在」
        var found = await service.FindAsync(context, request.Id).ConfigureAwait(false);
        if (!found.TryGetValue(out var task))
        {
            return found.Error!;
        }

        return ImportTaskResponse.From(task);
    }
}
