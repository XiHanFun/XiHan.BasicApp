// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Queries;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.ConstraintRules;

/// <summary>
/// 分页列出当前一侧的约束规则
/// </summary>
/// <remarks>
/// <c>POST /api/constraint-rules:list</c>。缺省按求值顺序（优先级从大到小、再按编码）
/// </remarks>
/// <param name="queries">规则查询</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.ConstraintRulesRead)]
public sealed class ListConstraintRules(ConstraintRuleQueries queries) : IOperation<PageRequest, PageResult<ConstraintRuleResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "constraint-rules.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<ConstraintRuleResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 按 ID 取当前一侧的约束规则
/// </summary>
/// <remarks>
/// <c>GET /api/constraint-rules/{id}</c>
/// </remarks>
/// <param name="service">规则服务</param>
/// <param name="projection">规则投影</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.ConstraintRulesRead)]
public sealed class GetConstraintRule(ConstraintRuleService service, ConstraintRuleProjection projection) : IOperation<GetConstraintRuleRequest, ConstraintRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "constraint-rules.get";

    /// <inheritdoc />
    public async ValueTask<Result<ConstraintRuleResponse>> HandleAsync(GetConstraintRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只在当前一侧里找：别的侧的规则等同不存在
        if (!(await service.FindAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var rule))
        {
            return Error.NotFound(AccessErrors.ConstraintRuleNotFound, AccessMessages.ConstraintRuleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 补上规则项目标的显示名与此刻是否生效再返回
        return await projection.ToAsync(rule, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 在当前一侧新建约束规则
/// </summary>
/// <remarks>
/// <c>POST /api/constraint-rules</c>。之后的指派、授予、继承、委托与会话激活按它判定（已有的不回头检查）
/// </remarks>
/// <param name="service">规则服务</param>
/// <param name="projection">规则投影</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.ConstraintRulesCreate)]
public sealed class CreateConstraintRule(ConstraintRuleService service, ConstraintRuleProjection projection) : IOperation<CreateConstraintRuleRequest, ConstraintRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "constraint-rules.create";

    /// <inheritdoc />
    public async ValueTask<Result<ConstraintRuleResponse>> HandleAsync(CreateConstraintRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 编码、规则项与条件的校验都在规则服务里，写入后这一侧的规则缓存随之失效
        var created = await service.CreateAsync(SideRows.SideOf(context), request.ToDefinition(), context.CancellationToken).ConfigureAwait(false);
        if (!created.TryGetValue(out var rule))
        {
            return created.Error!;
        }

        // 按刚写入的规则项投影，响应与详情同一形态
        return await projection.ToAsync(rule, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 整体修改当前一侧的约束规则（含启停与规则项）
/// </summary>
/// <remarks>
/// <c>PUT /api/constraint-rules/{id}</c>
/// </remarks>
/// <param name="service">规则服务</param>
/// <param name="projection">规则投影</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.ConstraintRulesUpdate)]
public sealed class UpdateConstraintRule(ConstraintRuleService service, ConstraintRuleProjection projection) : IOperation<UpdateConstraintRuleRequest, ConstraintRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "constraint-rules.update";

    /// <inheritdoc />
    public async ValueTask<Result<ConstraintRuleResponse>> HandleAsync(UpdateConstraintRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先在当前一侧找到要改的规则，别的侧的等同不存在
        if (!(await service.FindAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var rule))
        {
            return Error.NotFound(AccessErrors.ConstraintRuleNotFound, AccessMessages.ConstraintRuleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 整体修改：规则项整组替换，启停也以请求里的为准
        var updated = await service.UpdateAsync(rule, request.ToDefinition(), context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        return await projection.ToAsync(rule, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 启用或停用约束规则
/// </summary>
/// <remarks>
/// <c>POST /api/constraint-rules/{id}:set-status</c>。启用时重新校验规则项
/// </remarks>
/// <param name="service">规则服务</param>
/// <param name="projection">规则投影</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.ConstraintRulesUpdate)]
public sealed class SetConstraintRuleStatus(ConstraintRuleService service, ConstraintRuleProjection projection) : IOperation<SetConstraintRuleStatusRequest, ConstraintRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "constraint-rules.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<ConstraintRuleResponse>> HandleAsync(SetConstraintRuleStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先在当前一侧找到要启停的规则，别的侧的等同不存在
        if (!(await service.FindAsync(request.Id, SideRows.SideOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var rule))
        {
            return Error.NotFound(AccessErrors.ConstraintRuleNotFound, AccessMessages.ConstraintRuleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 启用时会重新校验规则项：停用期间目标可能已被停用或删除，这时启用失败
        var updated = await service.SetStatusAsync(rule, request.Status, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        return await projection.ToAsync(rule, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 批量删除当前一侧的约束规则
/// </summary>
/// <remarks>
/// <c>DELETE /api/constraint-rules?ids=...</c>，逐项结果
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.ConstraintRulesDelete)]
public sealed class DeleteConstraintRules(ConstraintRuleService service) : IOperation<ConstraintRuleIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "constraint-rules.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ConstraintRuleIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐条删除：找不到的只记这一条失败，其余照常
        foreach (var id in request.Ids.Distinct())
        {
            if (!(await service.FindAsync(id, owner, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var rule))
            {
                failed.Add(new BatchFailure(id, AccessErrors.ConstraintRuleNotFound, AccessMessages.ConstraintRuleNotFound.L(("id", id))));
                continue;
            }

            // 连同规则项一起删。写库失败不归到单条：整次调用失败，前面删掉的随事务回滚
            var removed = await service.DeleteAsync(rule, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                return removed.Error!;
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}
