// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 一条二次验证规则的定义（新建与修改共用）
/// </summary>
/// <param name="OperationId">操作 ID</param>
/// <param name="MaxAge">有效期（秒）</param>
/// <param name="Remark">备注</param>
public sealed record StepUpRuleDefinition(string OperationId, int MaxAge, string? Remark);

/// <summary>
/// 二次验证规则的维护
/// </summary>
/// <remarks>
/// 操作须在登记表里、要求登录（声明了权限码或策略），且不是 <c>auth</c> 资源的操作：登录、续签与二次验证本身加了二次验证，用户连验证框都打不开
/// 代码声明了有效期的，规则只能更短（只能加严）；同一个操作只有一条。写入后在工作单元结束时失效规则缓存
/// </remarks>
/// <param name="rules">规则仓储</param>
/// <param name="operations">操作登记表</param>
/// <param name="cache">规则缓存</param>
/// <param name="ids">标识生成器</param>
public sealed class StepUpRuleService(IRepository<SysStepUpRule, Guid> rules, OperationRegistry operations, StepUpRules cache, IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 会话自身流程的资源：不能配置二次验证
    /// </summary>
    public const string SessionResource = "auth";

    /// <summary>
    /// 这个操作能不能配置二次验证
    /// </summary>
    /// <param name="contract">操作契约</param>
    /// <returns>要求登录、且不是 <see cref="SessionResource"/> 资源的为真</returns>
    public static bool IsEligible(OperationContract contract)
    {
        ArgumentNullException.ThrowIfNull(contract);
        return (contract.Permission is not null || contract.Policy is not null) && !string.Equals(contract.Resource, SessionResource, StringComparison.Ordinal);
    }

    /// <summary>
    /// 操作的本地化标题
    /// </summary>
    /// <remarks>
    /// 键为操作 ID（<c>-</c> 换成 <c>_</c>）加 <c>.title</c>，按调用方的区域取，回退链用尽仍没有即为空
    /// </remarks>
    /// <param name="operationId">操作 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>标题；没有对应的文案为空</returns>
    public static string? TitleOf(string operationId, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var localizer = context.Services.GetService<IMessageLocalizer>();
        var locale = localizer?.Options.Resolve(context);
        return localizer is not null && locale is not null && localizer.Resolve(operationId.Replace('-', '_') + ".title", locale, null).TryGetValue(out var text) ? text.Text : null;
    }

    /// <summary>
    /// 操作在代码里声明的有效期（秒）
    /// </summary>
    /// <param name="operationId">操作 ID</param>
    /// <returns>操作不在登记表里或没有声明为 <see langword="null"/></returns>
    public int? DeclaredOf(string operationId)
        => operations.Find(operationId).TryGetValue(out var operation) ? operation.Contract.StepUpMaxAge : null;

    /// <summary>
    /// 能配置二次验证的操作（按 ID 排序）
    /// </summary>
    /// <returns>操作契约</returns>
    public IReadOnlyList<OperationContract> EligibleOperations()
        => operations.All().Select(static d => d.Contract).Where(IsEligible).ToList();

    /// <summary>
    /// 按 ID 取规则
    /// </summary>
    /// <param name="id">规则 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>规则；不存在为空</returns>
    public async Task<Maybe<SysStepUpRule>> FindAsync(Guid id, CancellationToken cancellationToken)
        => await rules.FindAsync(id, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 新建一条规则
    /// </summary>
    /// <param name="definition">规则内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新建的规则；校验不过或写入失败即失败</returns>
    public async Task<Result<SysStepUpRule>> CreateAsync(StepUpRuleDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var checkedDefinition = await CheckAsync(definition, null, cancellationToken).ConfigureAwait(false);
        if (checkedDefinition.IsFailure)
        {
            return checkedDefinition.Error!;
        }

        var rule = new SysStepUpRule { Id = ids.NewId(), OperationId = definition.OperationId, MaxAge = definition.MaxAge, Remark = definition.Remark };
        var added = await rules.AddAsync(rule, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 失效规则缓存，新规则立即起作用
        await cache.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        return rule;
    }

    /// <summary>
    /// 修改一条规则的有效期与备注（操作不能换，要换就删掉重建）
    /// </summary>
    /// <param name="rule">要修改的规则，校验通过后新内容写到它上面</param>
    /// <param name="maxAge">有效期（秒）</param>
    /// <param name="remark">备注</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>修改后的规则；校验不过或写入失败即失败</returns>
    public async Task<Result<SysStepUpRule>> UpdateAsync(SysStepUpRule rule, int maxAge, string? remark, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        // 操作没换也整套重新核对：操作可能已经不在登记表里，代码声明的有效期也可能变了
        var checkedDefinition = await CheckAsync(new StepUpRuleDefinition(rule.OperationId, maxAge, remark), rule.Id, cancellationToken).ConfigureAwait(false);
        if (checkedDefinition.IsFailure)
        {
            return checkedDefinition.Error!;
        }

        rule.MaxAge = maxAge;
        rule.Remark = remark;
        var updated = await rules.UpdateAsync(rule, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        await cache.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        return rule;
    }

    /// <summary>
    /// 删除一条规则
    /// </summary>
    /// <param name="rule">要删除的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入失败即失败</returns>
    public async Task<Result> DeleteAsync(SysStepUpRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        var removed = await rules.RemoveAsync(rule, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return removed;
        }

        await cache.InvalidateAsync(cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 核对规则能不能成立
    /// </summary>
    /// <param name="definition">规则内容</param>
    /// <param name="self">查重时略过的规则（修改时是它自己）；新建为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>有一项不过即失败</returns>
    private async Task<Result> CheckAsync(StepUpRuleDefinition definition, Guid? self, CancellationToken cancellationToken)
    {
        var operationId = definition.OperationId;
        // 操作要在登记表里，且要求登录、不是会话自身流程的
        if (!operations.Find(operationId).TryGetValue(out var operation))
        {
            return Error.Validation(AccessErrors.StepUpOperationUnknown, AccessMessages.StepUpOperationUnknown, MessageArguments.Of(("operationId", operationId)));
        }

        if (!IsEligible(operation.Contract))
        {
            return Error.Validation(AccessErrors.StepUpOperationIneligible, AccessMessages.StepUpOperationIneligible, MessageArguments.Of(("operationId", operationId)));
        }

        // 代码里声明了有效期的，规则只能更短：只许加严，不许放宽
        if (operation.Contract.StepUpMaxAge is { } declared && definition.MaxAge >= declared)
        {
            return Error.Validation(AccessErrors.StepUpRuleNotStricter, AccessMessages.StepUpRuleNotStricter, MessageArguments.Of(("operationId", operationId), ("declared", declared)));
        }

        // 同一个操作只能有一条规则
        var taken = await rules.ListAsync(EntityQuery.All<SysStepUpRule>().Where(new Specification<SysStepUpRule>(r => r.OperationId == operationId)).Page(0, 2), cancellationToken).ConfigureAwait(false);
        return taken.Any(r => r.Id != self)
            ? Error.Conflict(AccessErrors.StepUpRuleTaken, AccessMessages.StepUpRuleTaken, MessageArguments.Of(("operationId", operationId)))
            : Result.Success();
    }
}
