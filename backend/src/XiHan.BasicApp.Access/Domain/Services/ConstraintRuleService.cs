// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 约束规则的一个规则项（写入用）
/// </summary>
/// <param name="TargetId">目标：角色 ID、权限码或用户 ID</param>
/// <param name="GroupNo">组号</param>
/// <param name="Remark">备注</param>
public sealed record ConstraintItemDefinition(string TargetId, int GroupNo, string? Remark);

/// <summary>
/// 约束规则的内容（新建与修改共用）
/// </summary>
/// <param name="Code">编码</param>
/// <param name="Name">名称</param>
/// <param name="Type">约束类型</param>
/// <param name="TargetType">目标类型</param>
/// <param name="MaxAllowed">数量上限</param>
/// <param name="Conditions">条件类的条件</param>
/// <param name="ViolationAction">违规处理方式</param>
/// <param name="Priority">优先级</param>
/// <param name="Status">状态</param>
/// <param name="EffectiveAt">生效时间</param>
/// <param name="ExpiresAt">失效时间</param>
/// <param name="Description">说明</param>
/// <param name="Remark">备注</param>
/// <param name="Items">规则项（整组替换）</param>
public sealed record ConstraintRuleDefinition(
    string Code,
    string Name,
    ConstraintType Type,
    ConstraintTargetType TargetType,
    int MaxAllowed,
    IReadOnlyList<PolicyConditionDefinition> Conditions,
    ConstraintViolationAction ViolationAction,
    int Priority,
    ConstraintRuleStatus Status,
    DateTimeOffset? EffectiveAt,
    DateTimeOffset? ExpiresAt,
    string? Description,
    string? Remark,
    IReadOnlyList<ConstraintItemDefinition> Items);

/// <summary>
/// 约束规则的写入规则
/// </summary>
/// <remarks>
/// 编码同一侧唯一、不含空白；目标类型须是约束类型用得了的
/// （职责分离与条件只约束角色，互斥只约束权限码，基数约束角色或用户）；至少一个规则项，职责分离与互斥至少两个，目标不能重复，
/// 且须是这一侧可用的（启用中的角色、目录里作用侧相符的权限码、这一侧的用户）；条件类的条件按条件引擎编译。写入后这一侧的规则缓存失效
/// </remarks>
/// <param name="rules">规则仓储</param>
/// <param name="items">规则项仓储</param>
/// <param name="roles">角色查找</param>
/// <param name="users">用户仓储</param>
/// <param name="sideUsers">这一侧的用户（含外部成员）</param>
/// <param name="catalog">权限目录</param>
/// <param name="policies">访问策略服务（条件的校验与编译共用）</param>
/// <param name="cache">规则缓存</param>
/// <param name="ids">标识生成器</param>
public sealed class ConstraintRuleService(
    IRepository<SysConstraintRule, Guid> rules,
    IRepository<SysConstraintRuleItem, Guid> items,
    RoleService roles,
    IRepository<SysUser, Guid> users,
    SideUsers sideUsers,
    PermissionCatalog catalog,
    AccessPolicyService policies,
    ConstraintRules cache,
    IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 按 ID 取这一侧的规则
    /// </summary>
    /// <param name="id">规则 ID</param>
    /// <param name="owner">所属侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>规则；不存在或属于别的侧为空</returns>
    public async Task<Maybe<SysConstraintRule>> FindAsync(Guid id, string owner, CancellationToken cancellationToken)
    {
        var found = await rules.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var rule) && string.Equals(rule.OwnerTenantId, owner, StringComparison.Ordinal) ? Maybe.Some(rule) : Maybe.None<SysConstraintRule>();
    }

    /// <summary>
    /// 一批规则的规则项
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="ruleIds">规则 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按规则 ID 分组的规则项，组号小的在前</returns>
    public async Task<ILookup<Guid, SysConstraintRuleItem>> ItemsOfAsync(string owner, IReadOnlyCollection<Guid> ruleIds, CancellationToken cancellationToken)
    {
        if (ruleIds.Count == 0)
        {
            return Array.Empty<SysConstraintRuleItem>().ToLookup(static i => i.RuleId);
        }

        var list = ruleIds.ToList();
        var rows = await items.ListAsync(EntityQuery.All<SysConstraintRuleItem>().Where(new Specification<SysConstraintRuleItem>(i => i.OwnerTenantId == owner && list.Contains(i.RuleId))), cancellationToken).ConfigureAwait(false);
        // 同一次写入的各项创建时间相同：再按 ID 排，每次读出的先后一致（规则项本身没有先后的含义）
        return rows.OrderBy(static i => i.GroupNo).ThenBy(static i => i.CreatedAt).ThenBy(static i => i.Id).ToLookup(static i => i.RuleId);
    }

    /// <summary>
    /// 新建
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="definition">规则内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新建的规则；校验不过或写入失败即失败</returns>
    public async Task<Result<SysConstraintRule>> CreateAsync(string owner, ConstraintRuleDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var rule = new SysConstraintRule { Id = ids.NewId(), OwnerTenantId = owner };
        // 校验通过才写到实体上，拿回规整过的规则项
        var applied = await ApplyAsync(rule, definition, cancellationToken).ConfigureAwait(false);
        if (!applied.TryGetValue(out var normalized))
        {
            return applied.Error!;
        }

        var added = await rules.AddAsync(rule, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 规则写好之后，再写挂在它下面的规则项
        var written = await ReplaceItemsAsync(rule, normalized, cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written.Error!;
        }

        // 失效这一侧的规则缓存，新规则立即参与判定
        await cache.InvalidateAsync(owner, cancellationToken).ConfigureAwait(false);
        return rule;
    }

    /// <summary>
    /// 整体修改（含启停）
    /// </summary>
    /// <param name="rule">要修改的规则，校验通过后新内容写到它上面</param>
    /// <param name="definition">新的规则内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>校验不过或写入失败即失败</returns>
    public async Task<Result> UpdateAsync(SysConstraintRule rule, ConstraintRuleDefinition definition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(definition);
        var applied = await ApplyAsync(rule, definition, cancellationToken).ConfigureAwait(false);
        if (!applied.TryGetValue(out var normalized))
        {
            return applied.Error!;
        }

        var updated = await rules.UpdateAsync(rule, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        // 规则项不逐条比对，整组换成新的
        var written = await ReplaceItemsAsync(rule, normalized, cancellationToken).ConfigureAwait(false);
        if (written.IsFailure)
        {
            return written;
        }

        await cache.InvalidateAsync(rule.OwnerTenantId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 启用或停用约束规则
    /// </summary>
    /// <remarks>
    /// 启用时重新校验规则项（目标可能已停用或删除）
    /// </remarks>
    /// <param name="rule">要启停的规则</param>
    /// <param name="status">目标状态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>启用时规则项已不可用，或写入失败即失败</returns>
    public async Task<Result> SetStatusAsync(SysConstraintRule rule, ConstraintRuleStatus status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        // 停用不用校验；启用前把现有规则项重新核对一遍
        if (status == ConstraintRuleStatus.Active)
        {
            var current = (await ItemsOfAsync(rule.OwnerTenantId, [rule.Id], cancellationToken).ConfigureAwait(false))[rule.Id]
                .Select(static i => new ConstraintItemDefinition(i.TargetId, i.GroupNo, i.Remark))
                .ToList();
            var checkedItems = await CheckItemsAsync(rule.OwnerTenantId, rule.Type, rule.TargetType, current, cancellationToken).ConfigureAwait(false);
            if (checkedItems.IsFailure)
            {
                return checkedItems.Error!;
            }
        }

        // 缓存里只放启用的规则，启用与停用都要失效
        rule.Status = status;
        var updated = await rules.UpdateAsync(rule, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated;
        }

        await cache.InvalidateAsync(rule.OwnerTenantId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 删除（连同规则项）
    /// </summary>
    /// <param name="rule">要删除的规则</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一步写入失败就返回那个失败</returns>
    public async Task<Result> DeleteAsync(SysConstraintRule rule, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rule);
        // 先清空规则项，再删规则，不留下没有规则的项
        var cleared = await ReplaceItemsAsync(rule, [], cancellationToken).ConfigureAwait(false);
        if (cleared.IsFailure)
        {
            return cleared;
        }

        var removed = await rules.RemoveAsync(rule, cancellationToken).ConfigureAwait(false);
        if (removed.IsFailure)
        {
            return removed;
        }

        await cache.InvalidateAsync(rule.OwnerTenantId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>
    /// 取规则项目标的显示名与编码
    /// </summary>
    /// <remarks>
    /// 角色取名称与编码，权限码取目录里的显示名（区域文案由调用方给，见 <c>PermissionTexts</c>），用户取显示名与登录名
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="targets">规则项目标</param>
    /// <param name="permissionName">权限的显示名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按（目标类型、目标）索引的名称与编码；已不存在的目标不在结果里</returns>
    public async Task<IReadOnlyDictionary<(ConstraintTargetType Type, string TargetId), (string Name, string? Code)>> TargetNamesAsync(string owner, IEnumerable<(ConstraintTargetType Type, string TargetId)> targets, Func<PermissionDescriptor, string> permissionName, CancellationToken cancellationToken)
    {
        var list = targets.Distinct().ToList();
        var names = new Dictionary<(ConstraintTargetType, string), (string, string?)>();
        // 按目标类型分三批取；角色与用户的目标是文本，解析不出 ID 的略过
        var roleIds = list.Where(static t => t.Type == ConstraintTargetType.Role).Select(static t => Guid.TryParse(t.TargetId, out var id) ? id : Guid.Empty).Where(static id => id != Guid.Empty).Distinct().ToList();
        foreach (var role in await roles.FindManyAsync(roleIds, owner, cancellationToken).ConfigureAwait(false))
        {
            names[(ConstraintTargetType.Role, role.Id.ToString("D"))] = (role.Name, role.Code);
        }

        var userIds = list.Where(static t => t.Type == ConstraintTargetType.User).Select(static t => Guid.TryParse(t.TargetId, out var id) ? id : Guid.Empty).Where(static id => id != Guid.Empty).Distinct().ToList();
        foreach (var user in await users.FindManyAsync(userIds, cancellationToken).ConfigureAwait(false))
        {
            names[(ConstraintTargetType.User, user.Id.ToString("D"))] = (user.DisplayName, user.UserName);
        }

        // 权限码不查库，取自权限目录；目录里已没有的略过
        foreach (var (_, code) in list.Where(static t => t.Type == ConstraintTargetType.Permission))
        {
            if (catalog.Find(code) is { } descriptor)
            {
                names[(ConstraintTargetType.Permission, code)] = (permissionName(descriptor), code);
            }
        }

        return names;
    }

    /// <summary>
    /// 校验规则内容并写到实体上
    /// </summary>
    /// <remarks>
    /// 全部校验通过才动实体，有一项不过实体保持原样
    /// </remarks>
    /// <param name="rule">要写的规则；新建时只有 ID 与所属侧</param>
    /// <param name="definition">规则内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>规整过的规则项；有一项校验不过即失败</returns>
    private async Task<Result<IReadOnlyList<ConstraintItemDefinition>>> ApplyAsync(SysConstraintRule rule, ConstraintRuleDefinition definition, CancellationToken cancellationToken)
    {
        // 编码去掉首尾空白后不能为空，中间也不能有空白
        var code = definition.Code.Trim();
        if (code.Length == 0 || code.Any(char.IsWhiteSpace))
        {
            return Error.Validation(AccessErrors.ConstraintCodeInvalid, AccessMessages.ConstraintCodeInvalid, MessageArguments.Of(("code", definition.Code)));
        }

        // 生效与失效时间都给了，失效要晚于生效
        if (definition.EffectiveAt is { } from && definition.ExpiresAt is { } to && to <= from)
        {
            return Error.Validation(AccessErrors.PolicyWindowInvalid, AccessMessages.PolicyWindowInvalid);
        }

        // 动态职责分离在激活会话角色时判定，没有可审批的变更
        if (definition.Type == ConstraintType.Dsd && definition.ViolationAction == ConstraintViolationAction.RequireApproval)
        {
            return Error.Validation(AccessErrors.ConstraintApprovalUnsupported, AccessMessages.ConstraintApprovalUnsupported);
        }

        // 条件类才收条件：至少一条，能被条件引擎编译，编译通过后存成 JSON
        string? conditions = null;
        if (definition.Type == ConstraintType.Condition)
        {
            if (definition.Conditions.Count == 0)
            {
                return Error.Validation(AccessErrors.ConstraintConditionsRequired, AccessMessages.ConstraintConditionsRequired, MessageArguments.Of(("maxGroups", SysAccessPolicy.MaxGroups), ("maxConditions", SysAccessPolicy.MaxConditions)));
            }

            var compiled = policies.Compile(definition.Conditions);
            if (compiled.IsFailure)
            {
                // 条数或组数超限换成约束规则自己的提示，其余编译错误照原样返回
                return compiled.Error!.Code == AccessErrors.PolicyConditionsExceeded
                    ? Error.Validation(AccessErrors.ConstraintConditionsRequired, AccessMessages.ConstraintConditionsRequired, MessageArguments.Of(("maxGroups", SysAccessPolicy.MaxGroups), ("maxConditions", SysAccessPolicy.MaxConditions)))
                    : compiled.Error!;
            }

            conditions = JsonSerializer.Serialize(AccessPolicyService.ViewOf(Guid.Empty, string.Empty, string.Empty, AccessPolicyAction.LogOnly, 0, null, null, definition.Conditions).Conditions, AccessJsonContext.Default.ListPolicyClauseView);
        }

        // 规则项的目标要与约束类型对得上，且此刻可用
        var checkedItems = await CheckItemsAsync(rule.OwnerTenantId, definition.Type, definition.TargetType, definition.Items, cancellationToken).ConfigureAwait(false);
        if (!checkedItems.TryGetValue(out var normalized))
        {
            return checkedItems.Error!;
        }

        // 编码在同一侧唯一；修改时查到的是自己不算
        var taken = await rules.ListAsync(EntityQuery.All<SysConstraintRule>().Where(new Specification<SysConstraintRule>(r => r.OwnerTenantId == rule.OwnerTenantId && r.Code == code)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        if (taken.Count > 0 && taken[0].Id != rule.Id)
        {
            return Error.Conflict(AccessErrors.ConstraintCodeTaken, AccessMessages.ConstraintCodeTaken, MessageArguments.Of(("code", code)));
        }

        // 校验都过了才写到实体；条件类用不到数量上限，固定写 1
        rule.Code = code;
        rule.Name = definition.Name.Trim();
        rule.Type = definition.Type;
        rule.TargetType = definition.TargetType;
        rule.MaxAllowed = definition.Type == ConstraintType.Condition ? 1 : definition.MaxAllowed;
        rule.Conditions = conditions;
        rule.ViolationAction = definition.ViolationAction;
        rule.Priority = definition.Priority;
        rule.Status = definition.Status;
        rule.EffectiveAt = definition.EffectiveAt;
        rule.ExpiresAt = definition.ExpiresAt;
        rule.Description = Trimmed(definition.Description);
        rule.Remark = Trimmed(definition.Remark);
        return Result.Success(normalized);
    }

    /// <summary>
    /// 校验并规整规则项
    /// </summary>
    /// <remarks>
    /// 依次核对目标类型、项数、重复与目标是否可用；角色与用户的 ID 规整成小写的标准写法
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="type">约束类型</param>
    /// <param name="targetType">目标类型</param>
    /// <param name="definitions">要校验的规则项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>规整过的规则项；有一项不过即失败</returns>
    private async Task<Result<IReadOnlyList<ConstraintItemDefinition>>> CheckItemsAsync(string owner, ConstraintType type, ConstraintTargetType targetType, IReadOnlyList<ConstraintItemDefinition> definitions, CancellationToken cancellationToken)
    {
        // 互斥只约束权限码，基数约束角色或用户，职责分离与条件只约束角色
        var fits = type switch
        {
            ConstraintType.MutualExclusion => targetType == ConstraintTargetType.Permission,
            ConstraintType.Cardinality => targetType is ConstraintTargetType.Role or ConstraintTargetType.User,
            _ => targetType == ConstraintTargetType.Role,
        };
        if (!fits)
        {
            return Error.Validation(AccessErrors.ConstraintTargetMismatch, AccessMessages.ConstraintTargetMismatch, MessageArguments.Of(("type", type.ToString()), ("targetType", targetType.ToString())));
        }

        // 职责分离与互斥说的是一组里不能同时持有，至少两项才成立
        var min = type is ConstraintType.Ssd or ConstraintType.Dsd or ConstraintType.MutualExclusion ? 2 : 1;
        if (definitions.Count < min)
        {
            return Error.Validation(AccessErrors.ConstraintItemsTooFew, AccessMessages.ConstraintItemsTooFew, MessageArguments.Of(("min", min)));
        }

        var normalized = new List<ConstraintItemDefinition>(definitions.Count);
        foreach (var item in definitions)
        {
            var raw = item.TargetId.Trim();
            string target;
            // 权限码原样存；角色与用户统一成标准写法，查重与判定都按文本比对
            if (targetType == ConstraintTargetType.Permission)
            {
                target = raw;
            }
            else if (Guid.TryParse(raw, out var id))
            {
                target = id.ToString("D");
            }
            else
            {
                return Error.Validation(AccessErrors.ConstraintTargetInvalid, AccessMessages.ConstraintTargetInvalid, MessageArguments.Of(("target", raw)));
            }

            // 同一条规则里目标不能重复，换一个组号也不行
            if (normalized.Any(n => string.Equals(n.TargetId, target, StringComparison.Ordinal)))
            {
                return Error.Validation(AccessErrors.ConstraintItemDuplicate, AccessMessages.ConstraintItemDuplicate, MessageArguments.Of(("target", target)));
            }

            normalized.Add(new ConstraintItemDefinition(target, item.GroupNo, Trimmed(item.Remark)));
        }

        // 最后查目标此刻是否可用，有一个不可用就整条不收
        var missing = await FirstUnavailableAsync(owner, targetType, normalized.Select(static n => n.TargetId).ToList(), cancellationToken).ConfigureAwait(false);
        return missing is null
            ? normalized
            : Error.Validation(AccessErrors.ConstraintTargetInvalid, AccessMessages.ConstraintTargetInvalid, MessageArguments.Of(("target", missing)));
    }

    /// <summary>
    /// 找出第一个在这一侧不可用的目标
    /// </summary>
    /// <remarks>
    /// 可用的目标：启用中的角色、目录里作用侧相符的权限码、这一侧的用户（注册在这里或外部成员）
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="targetType">目标类型</param>
    /// <param name="targets">规整过的目标；角色与用户须是合法的 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>第一个不可用的目标；全部可用为空</returns>
    private async Task<string?> FirstUnavailableAsync(string owner, ConstraintTargetType targetType, IReadOnlyList<string> targets, CancellationToken cancellationToken)
    {
        switch (targetType)
        {
            case ConstraintTargetType.Role:
                {
                    var found = (await roles.FindManyAsync([.. targets.Select(Guid.Parse)], owner, cancellationToken).ConfigureAwait(false))
                        .Where(static r => r.Status == RoleStatus.Active)
                        .Select(static r => r.Id.ToString("D"))
                        .ToHashSet(StringComparer.Ordinal);
                    return targets.FirstOrDefault(t => !found.Contains(t));
                }

            case ConstraintTargetType.User:
                {
                    var found = (await sideUsers.FindManyAsync([.. targets.Select(Guid.Parse)], owner, cancellationToken).ConfigureAwait(false))
                        .Select(static u => u.Id.ToString("D"))
                        .ToHashSet(StringComparer.Ordinal);
                    return targets.FirstOrDefault(t => !found.Contains(t));
                }

            default:
                {
                    // 权限码不查库：目录里要有，且作用侧与这一侧相符
                    var platform = RoleService.IsPlatform(owner);
                    return targets.FirstOrDefault(t => catalog.Find(t) is not { } descriptor || !PermissionCatalog.AllowsSide(descriptor, platform));
                }
        }
    }

    /// <summary>
    /// 整组替换规则项
    /// </summary>
    /// <param name="rule">规则</param>
    /// <param name="definitions">新的规则项；空列表即只清空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行写入失败就返回那个失败</returns>
    private async Task<Result> ReplaceItemsAsync(SysConstraintRule rule, IReadOnlyList<ConstraintItemDefinition> definitions, CancellationToken cancellationToken)
    {
        // 先删旧行再插新行：同一规则的目标有唯一索引，先插会撞上旧行
        var existing = (await ItemsOfAsync(rule.OwnerTenantId, [rule.Id], cancellationToken).ConfigureAwait(false))[rule.Id].ToList();
        if (existing.Count > 0)
        {
            foreach (var outcome in await items.RemoveRangeAsync(existing, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }
        }

        if (definitions.Count == 0)
        {
            return Result.Success();
        }

        var rows = definitions.Select(d => new SysConstraintRuleItem { Id = ids.NewId(), OwnerTenantId = rule.OwnerTenantId, RuleId = rule.Id, TargetId = d.TargetId, GroupNo = d.GroupNo, Remark = d.Remark }).ToList();
        foreach (var outcome in await items.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 去掉首尾空白，空白当作没填
    /// </summary>
    /// <param name="value">原文</param>
    /// <returns>去掉首尾空白的文本；没有内容为空</returns>
    private static string? Trimmed(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
