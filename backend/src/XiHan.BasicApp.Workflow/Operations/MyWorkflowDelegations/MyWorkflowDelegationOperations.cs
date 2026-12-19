// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Operations.MyWorkflowDelegations;

/// <summary>
/// 列出本人的审批代理
/// </summary>
/// <remarks>
/// <c>GET /api/my-workflow-delegations</c>。只要登录，主体锁定为调用方；带每条现在的状态（还没开始、生效中、已结束）
/// </remarks>
/// <param name="delegations">审批代理</param>
/// <param name="users">用户目录</param>
/// <param name="clock">时钟</param>
[Operation(Id, ReadOnly = true, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ListMyWorkflowDelegations(WorkflowDelegations delegations, IUserDirectory users, TimeProvider clock) : IOperation<MyWorkflowDelegationsRequest, MyWorkflowDelegationsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-delegations.list";

    /// <inheritdoc />
    public async ValueTask<Result<MyWorkflowDelegationsResponse>> HandleAsync(MyWorkflowDelegationsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 不是本系统的用户没有代理设置，给空列表
        if (caller.UserId is not { } me)
        {
            return new MyWorkflowDelegationsResponse([]);
        }

        var rows = await delegations.ListAsync(caller.Side, me, context.CancellationToken).ConfigureAwait(false);
        var names = await users.FindInSideAsync(caller.Side, [.. rows.Select(static d => d.DelegateUserId).Distinct()], context.CancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        return new MyWorkflowDelegationsResponse([.. rows.Select(d => MyWorkflowDelegationResponse.From(d, names.GetValueOrDefault(d.DelegateUserId)?.DisplayName, now))]);
    }
}

/// <summary>
/// 新建审批代理
/// </summary>
/// <remarks>
/// <c>POST /api/my-workflow-delegations</c>。只要登录，委托人是调用方：这段时间里新到调用方名下的待办自动转给代理人
/// 结束时间不晚于开始时间 <c>WORKFLOW_VALIDATION_132</c>，结束时间已过 <c>WORKFLOW_VALIDATION_133</c>，代理给自己 <c>WORKFLOW_VALIDATION_134</c>，
/// 代理人不是这一侧的在用账号 <c>WORKFLOW_VALIDATION_106</c>，与本人别的代理时间重叠 <c>WORKFLOW_CONFLICT_132</c>；调用方不是用户 <c>WORKFLOW_DENIED_131</c>
/// </remarks>
/// <param name="delegations">审批代理</param>
/// <param name="users">用户目录</param>
/// <param name="clock">时钟</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class CreateMyWorkflowDelegation(WorkflowDelegations delegations, IUserDirectory users, TimeProvider clock) : IOperation<CreateMyWorkflowDelegationRequest, MyWorkflowDelegationResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-delegations.create";

    /// <inheritdoc />
    public async ValueTask<Result<MyWorkflowDelegationResponse>> HandleAsync(CreateMyWorkflowDelegationRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 代理要归在一个本系统的用户名下
        if (caller.UserId is not { } me)
        {
            return Error.Denied(WorkflowErrors.DelegationNoUser, WorkflowMessages.DelegationNoUser);
        }

        var created = await delegations.CreateAsync(caller.Side, me, request.ToDraft(), context.CancellationToken).ConfigureAwait(false);
        return created.TryGetValue(out var delegation)
            ? await MyWorkflowDelegationRows.ResponseAsync(users, delegation, clock, context).ConfigureAwait(false)
            : created.Error!;
    }
}

/// <summary>
/// 修改审批代理
/// </summary>
/// <remarks>
/// <c>PUT /api/my-workflow-delegations/{id}</c>。只要登录，只能改本人的（别人的 <c>WORKFLOW_NOTFOUND_130</c>）；校验同新建。改了只影响之后新到的待办，已经转出去的不收回
/// </remarks>
/// <param name="delegations">审批代理</param>
/// <param name="users">用户目录</param>
/// <param name="clock">时钟</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class UpdateMyWorkflowDelegation(WorkflowDelegations delegations, IUserDirectory users, TimeProvider clock) : IOperation<UpdateMyWorkflowDelegationRequest, MyWorkflowDelegationResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-delegations.update";

    /// <inheritdoc />
    public async ValueTask<Result<MyWorkflowDelegationResponse>> HandleAsync(UpdateMyWorkflowDelegationRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 不是本系统的用户，名下没有代理可改
        if (caller.UserId is not { } me)
        {
            return Error.Denied(WorkflowErrors.DelegationNoUser, WorkflowMessages.DelegationNoUser);
        }

        // 只在本人名下找，别人的当不存在
        var found = await delegations.FindOwnedAsync(caller.Side, me, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var delegation))
        {
            return found.Error!;
        }

        var updated = await delegations.UpdateAsync(delegation, request.ToDraft(), context.CancellationToken).ConfigureAwait(false);
        return updated.IsSuccess
            ? await MyWorkflowDelegationRows.ResponseAsync(users, delegation, clock, context).ConfigureAwait(false)
            : updated.Error!;
    }
}

/// <summary>
/// 删除审批代理
/// </summary>
/// <remarks>
/// <c>DELETE /api/my-workflow-delegations?ids=</c>。只要登录，只能删本人的，逐项成败（别人的或不存在的 <c>WORKFLOW_NOTFOUND_130</c>）；删了即不再转交，已经转出去的不收回
/// </remarks>
/// <param name="delegations">审批代理</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class DeleteMyWorkflowDelegations(WorkflowDelegations delegations) : IOperation<MyWorkflowDelegationIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-workflow-delegations.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(MyWorkflowDelegationIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var caller = WorkflowCaller.Of(context);
        // 不是本系统的用户，名下没有代理可删
        if (caller.UserId is not { } me)
        {
            return Error.Denied(WorkflowErrors.DelegationNoUser, WorkflowMessages.DelegationNoUser);
        }

        return await delegations.DeleteAsync(caller.Side, me, request.Ids, context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 代理设置的响应拼装
/// </summary>
internal static class MyWorkflowDelegationRows
{
    /// <summary>
    /// 把一条代理设置拼成响应
    /// </summary>
    /// <param name="users">用户目录</param>
    /// <param name="delegation">代理设置</param>
    /// <param name="clock">时钟</param>
    /// <param name="context">调用上下文</param>
    /// <returns>带代理人显示名与现在状态的响应</returns>
    public static async Task<MyWorkflowDelegationResponse> ResponseAsync(IUserDirectory users, SysWorkflowDelegation delegation, TimeProvider clock, InvocationContext context)
    {
        var names = await users.FindInSideAsync(delegation.TenantId, [delegation.DelegateUserId], context.CancellationToken).ConfigureAwait(false);
        return MyWorkflowDelegationResponse.From(delegation, names.GetValueOrDefault(delegation.DelegateUserId)?.DisplayName, clock.GetUtcNow());
    }
}
