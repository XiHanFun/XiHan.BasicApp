// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Operations.MyWorkflowOpinions;

/// <summary>
/// 列出本人的常用意见
/// </summary>
/// <remarks>
/// <c>GET /api/my-workflow-opinions</c>。只要登录，主体锁定为调用方；排序值升序、再按创建时间
/// </remarks>
/// <param name="opinions">常用意见</param>
[Operation(Id, ReadOnly = true, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ListMyWorkflowOpinions(WorkflowOpinions opinions) : IOperation<MyWorkflowOpinionsRequest, MyWorkflowOpinionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-opinions.list";

    /// <inheritdoc />
    public async ValueTask<Result<MyWorkflowOpinionsResponse>> HandleAsync(MyWorkflowOpinionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 不是本系统的用户没有常用意见，给空列表
        if (caller.UserId is not { } me)
        {
            return new MyWorkflowOpinionsResponse([]);
        }

        var rows = await opinions.ListAsync(caller.Side, me, context.CancellationToken).ConfigureAwait(false);
        return new MyWorkflowOpinionsResponse([.. rows.Select(MyWorkflowOpinionResponse.From)]);
    }
}

/// <summary>
/// 新建常用意见
/// </summary>
/// <remarks>
/// <c>POST /api/my-workflow-opinions</c>。只要登录，归调用方；已有 50 条 <c>WORKFLOW_CONFLICT_133</c>，与本人已有的内容相同 <c>WORKFLOW_CONFLICT_134</c>，调用方不是用户 <c>WORKFLOW_DENIED_132</c>
/// </remarks>
/// <param name="opinions">常用意见</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class CreateMyWorkflowOpinion(WorkflowOpinions opinions) : IOperation<CreateMyWorkflowOpinionRequest, MyWorkflowOpinionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-opinions.create";

    /// <inheritdoc />
    public async ValueTask<Result<MyWorkflowOpinionResponse>> HandleAsync(CreateMyWorkflowOpinionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 常用意见要归在一个本系统的用户名下
        if (caller.UserId is not { } me)
        {
            return Error.Denied(WorkflowErrors.OpinionNoUser, WorkflowMessages.OpinionNoUser);
        }

        var created = await opinions.CreateAsync(caller.Side, me, request.Content, request.Sort, context.CancellationToken).ConfigureAwait(false);
        return created.TryGetValue(out var opinion) ? MyWorkflowOpinionResponse.From(opinion) : created.Error!;
    }
}

/// <summary>
/// 修改常用意见
/// </summary>
/// <remarks>
/// <c>PUT /api/my-workflow-opinions/{id}</c>。只要登录，只能改本人的（别人的 <c>WORKFLOW_NOTFOUND_131</c>）；内容与本人别的常用意见相同 <c>WORKFLOW_CONFLICT_134</c>
/// </remarks>
/// <param name="opinions">常用意见</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class UpdateMyWorkflowOpinion(WorkflowOpinions opinions) : IOperation<UpdateMyWorkflowOpinionRequest, MyWorkflowOpinionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-opinions.update";

    /// <inheritdoc />
    public async ValueTask<Result<MyWorkflowOpinionResponse>> HandleAsync(UpdateMyWorkflowOpinionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 不是本系统的用户，名下没有意见可改
        if (caller.UserId is not { } me)
        {
            return Error.Denied(WorkflowErrors.OpinionNoUser, WorkflowMessages.OpinionNoUser);
        }

        // 只在本人名下找，别人的当不存在
        var found = await opinions.FindOwnedAsync(caller.Side, me, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var opinion))
        {
            return found.Error!;
        }

        var updated = await opinions.UpdateAsync(opinion, request.Content, request.Sort, context.CancellationToken).ConfigureAwait(false);
        return updated.IsSuccess ? MyWorkflowOpinionResponse.From(opinion) : updated.Error!;
    }
}

/// <summary>
/// 删除常用意见
/// </summary>
/// <remarks>
/// <c>DELETE /api/my-workflow-opinions?ids=</c>。只要登录，只能删本人的，逐项成败（别人的或不存在的 <c>WORKFLOW_NOTFOUND_131</c>）
/// </remarks>
/// <param name="opinions">常用意见</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class DeleteMyWorkflowOpinions(WorkflowOpinions opinions) : IOperation<MyWorkflowOpinionIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-opinions.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(MyWorkflowOpinionIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 不是本系统的用户，名下没有意见可删
        if (caller.UserId is not { } me)
        {
            return Error.Denied(WorkflowErrors.OpinionNoUser, WorkflowMessages.OpinionNoUser);
        }

        return await opinions.DeleteAsync(caller.Side, me, request.Ids, context.CancellationToken).ConfigureAwait(false);
    }
}
