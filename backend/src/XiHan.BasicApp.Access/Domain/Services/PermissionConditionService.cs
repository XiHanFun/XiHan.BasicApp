// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 一条条件子句的内容
/// </summary>
/// <remarks>
/// 新建与修改共用；绑定只在新建时给
/// </remarks>
/// <param name="GroupNo">组号</param>
/// <param name="AttributeName">属性名</param>
/// <param name="Operator">运算符</param>
/// <param name="IsNegated">是否取反</param>
/// <param name="Value">条件值</param>
/// <param name="Description">说明</param>
/// <param name="Status">状态</param>
public sealed record ConditionClauseDefinition(int GroupNo, string AttributeName, ConditionOperator Operator, bool IsNegated, string? Value, string? Description, ConditionStatus Status);

/// <summary>
/// 一个授权绑定：主体在一个权限码上的授予或拒绝
/// </summary>
/// <param name="Kind">主体类别</param>
/// <param name="SubjectId">主体 ID</param>
/// <param name="Permission">权限码</param>
/// <param name="Action">授予或拒绝</param>
public sealed record ConditionBinding(GrantSubjectKind Kind, Guid SubjectId, string Permission, PermissionAction Action);

/// <summary>
/// 权限条件的写入规则
/// </summary>
/// <remarks>
/// 见方案 5.9
/// 只挂在这一侧确实存在的授权绑定上（授予看框架授予存储，拒绝看规则行）；
/// 角色须启用且不是内置角色；每个绑定最多 5 组、每组最多 10 条；子句按条件引擎编译，编译不过返回引擎的错误（<c>SECURITY_VALIDATION_002</c>）
/// 停用的子句不校验结构以外的规则，启用时重新校验
/// </remarks>
/// <param name="conditions">条件仓储</param>
/// <param name="users">这一侧的用户（含外部成员）</param>
/// <param name="roles">角色查找</param>
/// <param name="roleGrants">角色授予</param>
/// <param name="userGrants">用户直接授予</param>
/// <param name="rules">授予规则</param>
/// <param name="catalog">权限目录</param>
/// <param name="compiler">条件编译器</param>
/// <param name="cache">条件缓存（写入后失效）</param>
/// <param name="ids">标识生成器</param>
public sealed class PermissionConditionService(
    IRepository<SysPermissionCondition, Guid> conditions,
    SideUsers users,
    RoleService roles,
    RoleGrants roleGrants,
    UserGrants userGrants,
    PermissionRuleWriter rules,
    PermissionCatalog catalog,
    IConditionCompiler compiler,
    PermissionConditions cache,
    IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 按 ID 取这一侧的子句
    /// </summary>
    /// <param name="id">子句 ID</param>
    /// <param name="owner">所属侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>条件子句；不存在或属于别的侧为空</returns>
    public async Task<Maybe<SysPermissionCondition>> FindAsync(Guid id, string owner, CancellationToken cancellationToken)
    {
        var found = await conditions.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var condition) && string.Equals(condition.OwnerTenantId, owner, StringComparison.Ordinal) ? Maybe.Some(condition) : Maybe.None<SysPermissionCondition>();
    }

    /// <summary>
    /// 主体上的全部子句（含停用的）
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>条件子句，授予与拒绝上的都有</returns>
    public ValueTask<IReadOnlyList<SysPermissionCondition>> ListAsync(string owner, GrantSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
        => conditions.ListAsync(EntityQuery.All<SysPermissionCondition>().Where(new Specification<SysPermissionCondition>(c => c.OwnerTenantId == owner && c.SubjectKind == kind && c.SubjectId == subjectId)), cancellationToken);

    /// <summary>
    /// 主体此刻的授权绑定：授予（框架授予存储，含有效期）与拒绝（规则行）
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>绑定，授予在前、拒绝在后；主体不可用即失败</returns>
    public async Task<Result<IReadOnlyList<(string Permission, PermissionAction Action, DateTimeOffset? EffectiveAt, DateTimeOffset? ExpiresAt)>>> BindingsAsync(string owner, GrantSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        var subject = await CheckSubjectAsync(owner, kind, subjectId, cancellationToken).ConfigureAwait(false);
        if (!subject.TryGetValue(out var role))
        {
            return subject.Error!;
        }

        // 授予取自框架授予存储，按主体是角色还是用户分别读
        var listed = role.TryGetValue(out var found)
            ? await roleGrants.ListAsync(found, cancellationToken).ConfigureAwait(false)
            : await userGrants.ListAsync(subjectId, owner, cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var granted))
        {
            return listed.Error!;
        }
        // 授予的有效期记在规则行上，没有规则行就是长期有效；拒绝本身就是规则行
        var ruleRows = await rules.ListAsync(owner, kind, subjectId, cancellationToken).ConfigureAwait(false);
        var grantRules = ruleRows.Where(static r => r.Action == PermissionAction.Grant).ToDictionary(static r => r.Permission, StringComparer.Ordinal);
        IReadOnlyList<(string, PermissionAction, DateTimeOffset?, DateTimeOffset?)> bindings =
        [
            .. granted.Select(p => grantRules.TryGetValue(p, out var rule) ? (p, PermissionAction.Grant, rule.EffectiveAt, rule.ExpiresAt) : (p, PermissionAction.Grant, (DateTimeOffset?)null, (DateTimeOffset?)null)),
            .. ruleRows.Where(static r => r.Action == PermissionAction.Deny).Select(static r => (r.Permission, PermissionAction.Deny, r.EffectiveAt, r.ExpiresAt)),
        ];
        return Result.Success(bindings);
    }

    /// <summary>
    /// 在绑定上新建一条子句
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="binding">要挂条件的授权绑定</param>
    /// <param name="definition">子句的内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新建的子句；绑定不存在、校验不过或写入失败即失败</returns>
    public async Task<Result<SysPermissionCondition>> CreateAsync(string owner, ConditionBinding binding, ConditionClauseDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(definition);
        // 子句只能挂在确实存在的授予或拒绝上
        var bound = await CheckBindingAsync(owner, binding, cancellationToken).ConfigureAwait(false);
        if (bound.IsFailure)
        {
            return bound.Error!;
        }

        var condition = new SysPermissionCondition
        {
            Id = ids.NewId(),
            OwnerTenantId = owner,
            SubjectKind = binding.Kind,
            SubjectId = binding.SubjectId,
            Permission = binding.Permission,
            Action = binding.Action,
        };
        // 绑定先填到实体上：组数与条数按绑定数
        var applied = await ApplyAsync(condition, definition, cancellationToken).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            return applied.Error!;
        }

        var added = await conditions.AddAsync(condition, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        await cache.InvalidateAsync(owner, binding.Kind, binding.SubjectId, cancellationToken).ConfigureAwait(false);
        return condition;
    }

    /// <summary>
    /// 修改一条子句（绑定不变）
    /// </summary>
    /// <remarks>
    /// 启用时重新校验绑定
    /// </remarks>
    /// <param name="condition">要修改的子句，校验通过后新内容写到它上面</param>
    /// <param name="definition">子句的新内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>校验不过或写入失败即失败</returns>
    public async Task<Result> UpdateAsync(SysPermissionCondition condition, ConditionClauseDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(condition);
        ArgumentNullException.ThrowIfNull(definition);
        // 改完要启用的，绑定得还在；改完是停用的不查
        if (definition.Status == ConditionStatus.Active)
        {
            var bound = await CheckBindingAsync(condition.OwnerTenantId, new ConditionBinding(condition.SubjectKind, condition.SubjectId, condition.Permission, condition.Action), cancellationToken).ConfigureAwait(false);
            if (bound.IsFailure)
            {
                return bound;
            }
        }

        var applied = await ApplyAsync(condition, definition, cancellationToken).ConfigureAwait(false);
        if (applied.IsFailure)
        {
            return applied;
        }

        var updated = await conditions.UpdateAsync(condition, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        await cache.InvalidateAsync(condition.OwnerTenantId, condition.SubjectKind, condition.SubjectId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 删除一条子句
    /// </summary>
    /// <param name="condition">要删除的子句</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入失败即失败</returns>
    public async Task<Result> DeleteAsync(SysPermissionCondition condition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(condition);
        var removed = await conditions.RemoveAsync(condition, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return removed;
        }

        await cache.InvalidateAsync(condition.OwnerTenantId, condition.SubjectKind, condition.SubjectId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 绑定没了时连同删除它上面的子句
    /// </summary>
    /// <remarks>
    /// <paramref name="permissions"/> 为空即主体上的全部，<paramref name="action"/> 为空即授予与拒绝两侧
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="permissions">绑定的权限码；为空即全部</param>
    /// <param name="action">授予或拒绝；为空即两侧都删</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行删除失败就返回那个失败</returns>
    public async Task<Result> RemoveBindingsAsync(string owner, GrantSubjectKind kind, Guid subjectId, IReadOnlyCollection<string>? permissions, PermissionAction? action, CancellationToken cancellationToken)
    {
        // 权限码与动作两个条件，没给的就不按它筛
        var rows = (await ListAsync(owner, kind, subjectId, cancellationToken).ConfigureAwait(false))
            .Where(c => (permissions is null || permissions.Contains(c.Permission)) && (action is null || c.Action == action))
            .ToList();
        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await conditions.RemoveRangeAsync(rows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        await cache.InvalidateAsync(owner, kind, subjectId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 校验子句的内容并写到实体上
    /// </summary>
    /// <param name="condition">要写的子句，绑定已经填好</param>
    /// <param name="definition">子句的内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>编译不过，或组数、条数超限即失败</returns>
    private async Task<Result> ApplyAsync(SysPermissionCondition condition, ConditionClauseDefinition definition, CancellationToken cancellationToken)
    {
        var attribute = definition.AttributeName.Trim();
        // 判断有没有值的运算符用不到条件值，填了也不存
        var value = definition.Operator is ConditionOperator.IsNull or ConditionOperator.IsNotNull ? null : definition.Value?.Trim();
        // 拿这一条单独编译一遍：属性、运算符与值对不上就返回引擎的错误
        var compiled = compiler.Compile(new ConditionSet([new ConditionGroup([new ConditionClause(attribute, definition.Operator, value, definition.IsNegated)])]));
        if (compiled.Errors.Count > 0)
        {
            return compiled.Errors[0].Error;
        }

        // 同一绑定的组数与每组条数（不含自己；停用的也占名额）
        var siblings = (await ListAsync(condition.OwnerTenantId, condition.SubjectKind, condition.SubjectId, cancellationToken).ConfigureAwait(false))
            .Where(c => c.Id != condition.Id && c.Action == condition.Action && string.Equals(c.Permission, condition.Permission, StringComparison.Ordinal))
            .ToList();
        if (siblings.Select(static c => c.GroupNo).Append(definition.GroupNo).Distinct().Count() > SysPermissionCondition.MaxGroups)
        {
            return Error.Validation(AccessErrors.ConditionGroupsExceeded, AccessMessages.ConditionGroupsExceeded, MessageArguments.Of(("max", SysPermissionCondition.MaxGroups)));
        }

        if (siblings.Count(c => c.GroupNo == definition.GroupNo) + 1 > SysPermissionCondition.MaxClausesPerGroup)
        {
            return Error.Validation(AccessErrors.ConditionClausesExceeded, AccessMessages.ConditionClausesExceeded, MessageArguments.Of(("max", SysPermissionCondition.MaxClausesPerGroup)));
        }

        condition.GroupNo = definition.GroupNo;
        condition.AttributeName = attribute;
        condition.Operator = definition.Operator;
        condition.IsNegated = definition.IsNegated;
        condition.Value = value;
        condition.Description = string.IsNullOrWhiteSpace(definition.Description) ? null : definition.Description.Trim();
        condition.Status = definition.Status;
        return Result.Success();
    }

    /// <summary>
    /// 核对授权绑定确实存在
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="binding">授权绑定</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>权限码不在目录里、主体不可用或没有这个绑定即失败</returns>
    private async Task<Result> CheckBindingAsync(string owner, ConditionBinding binding, CancellationToken cancellationToken)
    {
        var descriptor = catalog.Find(binding.Permission);
        if (descriptor is null)
        {
            return Error.Validation(AccessErrors.PermissionUnknown, AccessMessages.PermissionUnknown, MessageArguments.Of(("code", binding.Permission)));
        }

        // 主体此刻的授予与拒绝里，要有权限码与动作都相同的一条
        var bindings = await BindingsAsync(owner, binding.Kind, binding.SubjectId, cancellationToken).ConfigureAwait(false);
        if (!bindings.TryGetValue(out var current))
        {
            return bindings.Error!;
        }

        return current.Any(b => b.Action == binding.Action && string.Equals(b.Permission, binding.Permission, StringComparison.Ordinal))
            ? Result.Success()
            : Error.Validation(AccessErrors.ConditionBindingMissing, AccessMessages.ConditionBindingMissing, MessageArguments.Of(("permission", binding.Permission), ("action", binding.Action.ToString())));
    }

    /// <summary>
    /// 核对主体在这一侧且能挂条件
    /// </summary>
    /// <remarks>
    /// 角色须在这一侧、启用、不是内置角色；用户须在这一侧
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="kind">主体类别（角色或用户）</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>主体是角色时返回角色，是用户时为空；不可用即失败</returns>
    private async Task<Result<Maybe<SysRole>>> CheckSubjectAsync(string owner, GrantSubjectKind kind, Guid subjectId, CancellationToken cancellationToken)
    {
        if (kind == GrantSubjectKind.Role)
        {
            if (!(await roles.FindAsync(subjectId, owner, cancellationToken).ConfigureAwait(false)).TryGetValue(out var role))
            {
                return Error.NotFound(AccessErrors.RoleNotFound, AccessMessages.RoleNotFound, MessageArguments.Of(("id", subjectId)));
            }

            return role.IsBuiltIn || role.Status != RoleStatus.Active
                ? Error.Validation(AccessErrors.ConditionSubjectInvalid, AccessMessages.ConditionSubjectInvalid, MessageArguments.Of(("name", role.Name)))
                : Result.Success(Maybe.Some(role));
        }

        return (await users.FindAsync(subjectId, owner, cancellationToken).ConfigureAwait(false)).HasValue
            ? Result.Success(Maybe.None<SysRole>())
            : Error.NotFound(AccessErrors.MemberNotFound, AccessMessages.MemberNotFound, MessageArguments.Of(("id", subjectId)));
    }
}
