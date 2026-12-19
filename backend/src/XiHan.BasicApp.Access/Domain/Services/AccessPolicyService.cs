// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 访问策略的一条条件（写入用）
/// </summary>
/// <param name="GroupNo">组号（同组取且、组间取或）</param>
/// <param name="AttributeName">属性名</param>
/// <param name="Operator">运算符</param>
/// <param name="IsNegated">是否取反</param>
/// <param name="Value">条件值（判空类运算符不填）</param>
/// <param name="Description">说明</param>
public sealed record PolicyConditionDefinition(int GroupNo, string AttributeName, ConditionOperator Operator, bool IsNegated, string? Value, string? Description);

/// <summary>
/// 访问策略的内容
/// </summary>
/// <remarks>
/// 新建与修改共用；动作与状态另有操作
/// </remarks>
/// <param name="Code">编码</param>
/// <param name="Name">名称</param>
/// <param name="Description">说明</param>
/// <param name="Priority">优先级（越小越先求值）</param>
/// <param name="EffectiveAt">生效时间</param>
/// <param name="ExpiresAt">失效时间</param>
/// <param name="TemplateCode">来自哪个模板</param>
/// <param name="Remark">备注</param>
/// <param name="Conditions">条件（整组替换）</param>
public sealed record AccessPolicyDefinition(string Code, string Name, string? Description, int Priority, DateTimeOffset? EffectiveAt, DateTimeOffset? ExpiresAt, string? TemplateCode, string? Remark, IReadOnlyList<PolicyConditionDefinition> Conditions);

/// <summary>
/// 访问策略的写入规则
/// </summary>
/// <remarks>
/// 见方案 5.9
/// 编码同一侧唯一、不含空白；至少 1 条、最多 100 条条件与 20 个组，整组按条件引擎编译；
/// 新建一律只记录、启用，动作与状态只经 <see cref="SetActionAsync"/> 与 <see cref="SetStatusAsync"/> 修改；改动之后仍是启用中、此刻有效的拒绝策略时，
/// 按发起这次修改的请求求值，命中即拒绝保存（防自锁）。写入后这一侧的策略缓存失效
/// </remarks>
/// <param name="policies">策略仓储</param>
/// <param name="conditions">策略条件仓储</param>
/// <param name="cache">策略缓存</param>
/// <param name="evaluator">策略求值</param>
/// <param name="ids">标识生成器</param>
/// <param name="services">服务提供器（属性来源查库）</param>
/// <param name="options">授权包配置</param>
/// <param name="clock">时间源</param>
public sealed class AccessPolicyService(
    IRepository<SysAccessPolicy, Guid> policies,
    IRepository<SysAccessPolicyCondition, Guid> conditions,
    AccessPolicies cache,
    AccessPolicyEvaluator evaluator,
    IIdGenerator<Guid> ids,
    IServiceProvider services,
    AccessOptions options,
    TimeProvider clock)
{
    /// <summary>
    /// 按 ID 取这一侧的策略
    /// </summary>
    /// <param name="id">策略 ID</param>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>策略；不存在或属于别的一侧为空</returns>
    public async Task<Maybe<SysAccessPolicy>> FindAsync(Guid id, string owner, CancellationToken cancellationToken)
    {
        var found = await policies.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var policy) && string.Equals(policy.OwnerTenantId, owner, StringComparison.Ordinal) ? Maybe.Some(policy) : Maybe.None<SysAccessPolicy>();
    }

    /// <summary>
    /// 按编码取这一侧的策略
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="code">编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>策略；这一侧没有这个编码为空</returns>
    public async Task<Maybe<SysAccessPolicy>> FindByCodeAsync(string owner, string code, CancellationToken cancellationToken)
    {
        var rows = await policies.ListAsync(EntityQuery.All<SysAccessPolicy>().Where(new Specification<SysAccessPolicy>(p => p.OwnerTenantId == owner && p.Code == code)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count > 0 ? Maybe.Some(rows[0]) : Maybe.None<SysAccessPolicy>();
    }

    /// <summary>
    /// 一批策略的条件，按写入顺序
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="policyIds">策略 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>策略 ID 到它的条件；没有条件的策略取出来是空的</returns>
    public async Task<ILookup<Guid, SysAccessPolicyCondition>> ConditionsOfAsync(string owner, IReadOnlyCollection<Guid> policyIds, CancellationToken cancellationToken)
    {
        if (policyIds.Count == 0)
        {
            return Array.Empty<SysAccessPolicyCondition>().ToLookup(static c => c.PolicyId);
        }

        var ids = policyIds.ToList();
        var rows = await conditions.ListAsync(EntityQuery.All<SysAccessPolicyCondition>().Where(new Specification<SysAccessPolicyCondition>(c => c.OwnerTenantId == owner && ids.Contains(c.PolicyId))), cancellationToken).ConfigureAwait(false);
        return rows.OrderBy(static c => c.Ordinal).ToLookup(static c => c.PolicyId);
    }

    /// <summary>
    /// 新建（一律只记录、启用）
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="definition">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>建好的策略；内容校验不过即失败，什么都不写</returns>
    public async Task<Result<SysAccessPolicy>> CreateAsync(string owner, AccessPolicyDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        // 新策略先只记录：看过命中再另外改成拒绝，免得一建好就把人拦在外面
        var policy = new SysAccessPolicy { Id = ids.NewId(), OwnerTenantId = owner, Action = AccessPolicyAction.LogOnly, Status = AccessPolicyStatus.Active };
        var applied = await ApplyAsync(policy, definition, cancellationToken).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            return applied.Error!;
        }

        // 内容校验通过才写库：先写策略，再写它的条件
        var added = await policies.AddAsync(policy, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        var written = await ReplaceConditionsAsync(policy, definition.Conditions, cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written.Error!;
        }

        await cache.InvalidateAsync(owner, cancellationToken).ConfigureAwait(false);
        return policy;
    }

    /// <summary>
    /// 按模板写入一条预置策略（种子用：带模板的动作与状态）
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="template">模板</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内容校验不过或写库失败即返回那个失败</returns>
    public async Task<Result> SeedAsync(string owner, AccessPolicyTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);
        var created = await CreateAsync(owner, new AccessPolicyDefinition(template.Code, template.Name, template.Description, template.Priority, null, null, template.Code, null, template.Conditions), cancellationToken).ConfigureAwait(false);
        if (!created.TryGetValue(out var policy))
        {
            return created.Error!;
        }

        // 新建出来的一律只记录、启用，再改成模板写的动作与状态；种子没有发起人的请求可试算，不做防自锁
        policy.Action = template.Action;
        policy.Status = template.Status;
        var updated = await policies.UpdateAsync(policy, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        await cache.InvalidateAsync(owner, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 整体修改内容（动作与状态不变）
    /// </summary>
    /// <param name="policy">策略</param>
    /// <param name="definition">新内容</param>
    /// <param name="current">发起这次修改的请求（防自锁）</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task<Result> UpdateAsync(SysAccessPolicy policy, AccessPolicyDefinition definition, ConditionRequest current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(definition);
        // 先把新内容填到策略上，再按改完的样子试算会不会拦下自己，都过了才写库
        var applied = await ApplyAsync(policy, definition, cancellationToken).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            return applied;
        }

        var guarded = await GuardAsync(policy, definition.Conditions, current, cancellationToken).ConfigureAwait(false);
        if (guarded.IsFailure)
        {
            return guarded;
        }

        var updated = await policies.UpdateAsync(policy, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        // 条件整组替换，写完让这一侧的策略缓存失效，下次判定就用新内容
        var written = await ReplaceConditionsAsync(policy, definition.Conditions, cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written;
        }

        await cache.InvalidateAsync(policy.OwnerTenantId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 改动作（只记录、拒绝、放行、限流）
    /// </summary>
    /// <param name="policy">策略</param>
    /// <param name="action">新动作</param>
    /// <param name="rateLimit">限流的额度，别的动作不用给</param>
    /// <param name="current">发起这次修改的请求（防自锁）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>改完会拦下自己，或写库失败，即返回那个失败</returns>
    public Task<Result> SetActionAsync(SysAccessPolicy policy, AccessPolicyAction action, AccessPolicyRateLimit? rateLimit, ConditionRequest current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        policy.SetAction(action, rateLimit);
        return SaveStateAsync(policy, current, cancellationToken);
    }

    /// <summary>
    /// 启用或停用
    /// </summary>
    /// <param name="policy">策略</param>
    /// <param name="status">新状态</param>
    /// <param name="current">发起这次修改的请求（防自锁）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>改完会拦下自己，或写库失败，即返回那个失败</returns>
    public Task<Result> SetStatusAsync(SysAccessPolicy policy, AccessPolicyStatus status, ConditionRequest current, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        policy.Status = status;
        return SaveStateAsync(policy, current, cancellationToken);
    }

    /// <summary>
    /// 删除（连同条件）
    /// </summary>
    /// <param name="policy">策略</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写库失败即返回那个失败</returns>
    public async Task<Result> DeleteAsync(SysAccessPolicy policy, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(policy);
        // 换成一组空条件就是清掉条件，再删策略本身
        var cleared = await ReplaceConditionsAsync(policy, [], cancellationToken).ConfigureAwait(false);
        if (cleared.IsFailure)
        {
            return cleared;
        }

        var removed = await policies.RemoveAsync(policy, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return removed;
        }

        await cache.InvalidateAsync(policy.OwnerTenantId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 校验一组条件并编译
    /// </summary>
    /// <remarks>
    /// 试运行与写入共用；至少 1 条、最多 100 条与 20 个组
    /// </remarks>
    /// <param name="definitions">条件</param>
    /// <returns>编译结果，编译不过返回引擎的错误</returns>
    public Result<CompiledConditionSet> Compile(IReadOnlyList<PolicyConditionDefinition> definitions)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        if (definitions.Count == 0)
        {
            return Error.Validation(AccessErrors.PolicyConditionsRequired, AccessMessages.PolicyConditionsRequired);
        }

        if (definitions.Count > SysAccessPolicy.MaxConditions || definitions.Select(static c => c.GroupNo).Distinct().Count() > SysAccessPolicy.MaxGroups)
        {
            return Error.Validation(AccessErrors.PolicyConditionsExceeded, AccessMessages.PolicyConditionsExceeded, MessageArguments.Of(("maxGroups", SysAccessPolicy.MaxGroups), ("maxConditions", SysAccessPolicy.MaxConditions)));
        }

        // 编译只看条件，视图里别的字段填空值占位；错误可能有多条，只报第一条
        var compiled = evaluator.Compile(ViewOf(Guid.Empty, string.Empty, string.Empty, AccessPolicyAction.LogOnly, 0, null, null, definitions));
        if (compiled.Errors.Count > 0)
        {
            return compiled.Errors[0].Error;
        }

        return compiled;
    }

    /// <summary>
    /// 判定用的视图
    /// </summary>
    /// <param name="id">策略 ID，草稿没有就给空 ID</param>
    /// <param name="code">编码</param>
    /// <param name="name">名称</param>
    /// <param name="action">动作</param>
    /// <param name="priority">优先级</param>
    /// <param name="effectiveAt">生效时间，为空即不限</param>
    /// <param name="expiresAt">失效时间，为空即不限</param>
    /// <param name="definitions">条件</param>
    /// <returns>视图，条件的属性名与值已去掉首尾空白</returns>
    public static AccessPolicyView ViewOf(Guid id, string code, string name, AccessPolicyAction action, int priority, DateTimeOffset? effectiveAt, DateTimeOffset? expiresAt, IEnumerable<PolicyConditionDefinition> definitions)
        => new(id, code, name, action, priority, effectiveAt, expiresAt, [.. definitions.Select(static c => new PolicyClauseView(c.GroupNo, c.AttributeName.Trim(), c.Operator, c.IsNegated, ValueOf(c)))]);

    /// <summary>
    /// 保存动作或状态的改动
    /// </summary>
    /// <param name="policy">策略，动作或状态已经改好</param>
    /// <param name="current">发起这次修改的请求（防自锁）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>改完会拦下自己，或写库失败，即返回那个失败</returns>
    private async Task<Result> SaveStateAsync(SysAccessPolicy policy, ConditionRequest current, CancellationToken cancellationToken)
    {
        // 条件没有改，读出现有的来试算会不会拦下自己
        var existing = (await ConditionsOfAsync(policy.OwnerTenantId, [policy.Id], cancellationToken).ConfigureAwait(false))[policy.Id]
            .Select(static c => new PolicyConditionDefinition(c.GroupNo, c.AttributeName, c.Operator, c.IsNegated, c.Value, c.Description))
            .ToList();
        var guarded = await GuardAsync(policy, existing, current, cancellationToken).ConfigureAwait(false);
        if (guarded.IsFailure)
        {
            return guarded;
        }

        var updated = await policies.UpdateAsync(policy, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        await cache.InvalidateAsync(policy.OwnerTenantId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 防自锁：会拦下发起人自己的改动不让保存
    /// </summary>
    /// <remarks>
    /// 改动之后仍是启用中、此刻有效的拒绝策略：按发起修改的请求求值，命中即拒绝保存
    /// </remarks>
    /// <param name="policy">策略，已经是改完的样子</param>
    /// <param name="definitions">改完之后的条件</param>
    /// <param name="current">发起这次修改的请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>会拦下自己即失败，否则成功</returns>
    private async Task<Result> GuardAsync(SysAccessPolicy policy, IReadOnlyList<PolicyConditionDefinition> definitions, ConditionRequest current, CancellationToken cancellationToken)
    {
        // 不是拒绝、没启用或不在有效期内，拦不住任何人，不用试算
        if (policy.Action != AccessPolicyAction.Deny || policy.Status != AccessPolicyStatus.Active || !policy.IsEffectiveAt(clock.GetUtcNow()))
        {
            return Result.Success();
        }

        var view = ViewOf(policy.Id, policy.Code, policy.Name, policy.Action, policy.Priority, null, null, definitions);
        // 只拿这一条求值，不看同层有没有放行策略能把它压过去
        var layer = await evaluator.EvaluateAsync([view], ConditionAttributeSource.Create(current, services, options), current.Time, string.Equals(policy.OwnerTenantId, TenantIds.Platform, StringComparison.Ordinal), cancellationToken).ConfigureAwait(false);
        return layer.BlockedBy is null
            ? Result.Success()
            : Error.Validation(AccessErrors.PolicySelfLockout, AccessMessages.PolicySelfLockout, MessageArguments.Of(("code", policy.Code)));
    }

    /// <summary>
    /// 校验新内容并填到策略上
    /// </summary>
    /// <remarks>
    /// 只改内存里的对象，写库由调用方做
    /// </remarks>
    /// <param name="policy">策略，全部校验通过才会改它</param>
    /// <param name="definition">新内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一项不合规就返回那一项的失败</returns>
    private async Task<Result> ApplyAsync(SysAccessPolicy policy, AccessPolicyDefinition definition, CancellationToken cancellationToken)
    {
        var code = definition.Code.Trim();
        // 编码不能为空，也不能含空白
        if (code.Length == 0 || code.Any(char.IsWhiteSpace))
        {
            return Error.Validation(AccessErrors.PolicyCodeInvalid, AccessMessages.PolicyCodeInvalid, MessageArguments.Of(("code", definition.Code)));
        }

        // 两头都给了时，失效必须晚于生效
        if (definition.EffectiveAt is { } from && definition.ExpiresAt is { } to && to <= from)
        {
            return Error.Validation(AccessErrors.PolicyWindowInvalid, AccessMessages.PolicyWindowInvalid);
        }

        // 写了来源模板就得是代码里有的
        var template = string.IsNullOrWhiteSpace(definition.TemplateCode) ? null : definition.TemplateCode.Trim();
        if (template is not null && AccessPolicyTemplates.Find(template) is null)
        {
            return Error.Validation(AccessErrors.PolicyTemplateUnknown, AccessMessages.PolicyTemplateUnknown, MessageArguments.Of(("code", template)));
        }

        var compiled = Compile(definition.Conditions);
        if (compiled.IsFailure)
        {
            return compiled.Error!;
        }

        // 编码同一侧唯一，查到的是自己不算占用
        if ((await FindByCodeAsync(policy.OwnerTenantId, code, cancellationToken).ConfigureAwait(false)).TryGetValue(out var taken) && taken.Id != policy.Id)
        {
            return Error.Conflict(AccessErrors.PolicyCodeTaken, AccessMessages.PolicyCodeTaken, MessageArguments.Of(("code", code)));
        }

        policy.Code = code;
        policy.Name = definition.Name.Trim();
        policy.Description = Trimmed(definition.Description);
        policy.Priority = definition.Priority;
        policy.EffectiveAt = definition.EffectiveAt;
        policy.ExpiresAt = definition.ExpiresAt;
        policy.TemplateCode = template;
        policy.Remark = Trimmed(definition.Remark);
        return Result.Success();
    }

    /// <summary>
    /// 整组替换一条策略的条件
    /// </summary>
    /// <param name="policy">策略</param>
    /// <param name="definitions">新的条件，空的就是全部清掉</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写库失败即返回那个失败</returns>
    private async Task<Result> ReplaceConditionsAsync(SysAccessPolicy policy, IReadOnlyList<PolicyConditionDefinition> definitions, CancellationToken cancellationToken)
    {
        // 先删掉现有的全部条件
        var existing = (await ConditionsOfAsync(policy.OwnerTenantId, [policy.Id], cancellationToken).ConfigureAwait(false))[policy.Id].ToList();
        if (existing.Count > 0)
        {
            foreach (var outcome in await conditions.RemoveRangeAsync(existing, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }
        }

        // 再按给的顺序写入，序号记下顺序，读回时照它排
        var rows = definitions.Select((c, index) => new SysAccessPolicyCondition
        {
            Id = ids.NewId(),
            OwnerTenantId = policy.OwnerTenantId,
            PolicyId = policy.Id,
            Ordinal = index,
            GroupNo = c.GroupNo,
            AttributeName = c.AttributeName.Trim(),
            Operator = c.Operator,
            IsNegated = c.IsNegated,
            Value = ValueOf(c),
            Description = Trimmed(c.Description),
        }).ToList();
        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await conditions.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 条件要存的值
    /// </summary>
    /// <param name="condition">条件</param>
    /// <returns>去掉首尾空白的值；判空类运算符用不到值，一律为 <see langword="null"/></returns>
    private static string? ValueOf(PolicyConditionDefinition condition)
        => condition.Operator is ConditionOperator.IsNull or ConditionOperator.IsNotNull ? null : Trimmed(condition.Value);

    /// <summary>
    /// 去掉首尾空白，空白即 <see langword="null"/>
    /// </summary>
    /// <param name="value">原值</param>
    /// <returns>整理后的值</returns>
    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
