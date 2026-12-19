// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Queries;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.StepUpRules;

/// <summary>
/// 列出能配置二次验证的操作
/// </summary>
/// <remarks>
/// <c>GET /api/step-up-rules:operations</c>。要求登录的操作（<c>auth</c> 资源除外），带显示名、权限码与代码声明的有效期，新建规则时从中选
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = AccessPermissions.StepUpRulesRead)]
public sealed class ListStepUpOperations(StepUpRuleService service) : IOperation<StepUpOperationsRequest, StepUpOperationsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "step-up-rules.operations";

    /// <inheritdoc />
    public ValueTask<Result<StepUpOperationsResponse>> HandleAsync(StepUpOperationsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var items = service.EligibleOperations()
            .Select(c => new StepUpOperationResponse(c.Id, StepUpRuleService.TitleOf(c.Id, context), c.Permission, c.StepUpMaxAge))
            .ToList();
        return ValueTask.FromResult<Result<StepUpOperationsResponse>>(new StepUpOperationsResponse(items));
    }
}

/// <summary>
/// 分页列出二次验证规则
/// </summary>
/// <remarks>
/// <c>POST /api/step-up-rules:list</c>
/// </remarks>
/// <param name="queries">规则查询</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.StepUpRulesRead)]
public sealed class ListStepUpRules(StepUpRuleQueries queries) : IOperation<PageRequest, PageResult<StepUpRuleResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "step-up-rules.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<StepUpRuleResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 新建二次验证规则：<c>POST /api/step-up-rules</c>
/// </summary>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.StepUpRulesCreate)]
public sealed class CreateStepUpRule(StepUpRuleService service) : IOperation<CreateStepUpRuleRequest, StepUpRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "step-up-rules.create";

    /// <inheritdoc />
    public async ValueTask<Result<StepUpRuleResponse>> HandleAsync(CreateStepUpRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 规则服务校验：只收要求登录的操作，同一操作只有一条，代码已声明有效期的只能定得更短
        var created = await service.CreateAsync(request.ToDefinition(), context.CancellationToken).ConfigureAwait(false);
        return created.TryGetValue(out var rule) ? StepUpRuleProjection.From(rule, service, context) : created.Error!;
    }
}

/// <summary>
/// 修改二次验证规则的有效期与备注
/// </summary>
/// <remarks>
/// <c>PUT /api/step-up-rules/{id}</c>
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.StepUpRulesUpdate)]
public sealed class UpdateStepUpRule(StepUpRuleService service) : IOperation<UpdateStepUpRuleRequest, StepUpRuleResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "step-up-rules.update";

    /// <inheritdoc />
    public async ValueTask<Result<StepUpRuleResponse>> HandleAsync(UpdateStepUpRuleRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (!(await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var rule))
        {
            return Error.NotFound(AccessErrors.StepUpRuleNotFound, AccessMessages.StepUpRuleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 只改有效期与备注，要换操作就删掉重建
        var updated = await service.UpdateAsync(rule, request.MaxAge, request.Remark, context.CancellationToken).ConfigureAwait(false);
        return updated.TryGetValue(out var saved) ? StepUpRuleProjection.From(saved, service, context) : updated.Error!;
    }
}

/// <summary>
/// 批量删除二次验证规则
/// </summary>
/// <remarks>
/// <c>DELETE /api/step-up-rules?ids=...</c>，逐项结果。删掉之后代码声明的有效期照常生效
/// </remarks>
/// <param name="service">规则服务</param>
[Operation(Id, Expose = Expose.Http, Permission = AccessPermissions.StepUpRulesDelete)]
public sealed class DeleteStepUpRules(StepUpRuleService service) : IOperation<StepUpRuleIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "step-up-rules.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(StepUpRuleIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐条删除：找不到的只记这一条失败，其余照常
        foreach (var id in request.Ids.Distinct())
        {
            if (!(await service.FindAsync(id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var rule))
            {
                failed.Add(new BatchFailure(id, AccessErrors.StepUpRuleNotFound, AccessMessages.StepUpRuleNotFound.L(("id", id))));
                continue;
            }

            // 删掉后只剩代码里的声明，没声明的操作不再要求二次验证。写库失败不归到单条：整次调用失败，前面删掉的随事务回滚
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

/// <summary>
/// 规则的响应投影：补操作的显示名与代码声明的有效期
/// </summary>
internal static class StepUpRuleProjection
{
    /// <summary>
    /// 由实体投影
    /// </summary>
    /// <param name="rule">二次验证规则</param>
    /// <param name="service">规则服务（取操作在代码里声明的有效期）</param>
    /// <param name="context">调用上下文（操作的显示名取调用方的区域）</param>
    /// <returns>规则的响应</returns>
    public static StepUpRuleResponse From(SysStepUpRule rule, StepUpRuleService service, InvocationContext context)
        => new(rule.Id, rule.OperationId, StepUpRuleService.TitleOf(rule.OperationId, context), rule.MaxAge, service.DeclaredOf(rule.OperationId), rule.Remark, rule.CreatedAt);
}
