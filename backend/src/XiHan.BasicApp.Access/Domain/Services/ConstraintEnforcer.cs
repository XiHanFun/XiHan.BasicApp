// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 一次违规：哪条规则、哪一组（按组判定的类型）、涉及哪些目标
/// </summary>
/// <param name="Rule">规则</param>
/// <param name="GroupNo">组号；基数与条件类为空</param>
/// <param name="Targets">涉及的目标（角色 ID、权限码或用户 ID）</param>
public sealed record ConstraintViolation(ConstraintRuleView Rule, int? GroupNo, IReadOnlyList<string> Targets);

/// <summary>
/// 约束规则的求值
/// </summary>
/// <remarks>
/// 按类型判定
/// <list type="bullet">
/// <item>静态职责分离：用户持有的角色（没过期的指派与没过期的角色委托，按继承展开上级）里，同一组超过上限即违规；</item>
/// <item>动态职责分离：会话激活的角色（同样按继承展开）同理；</item>
/// <item>权限互斥：角色或用户直接持有的权限码里，同一组超过上限即违规；</item>
/// <item>基数：规则项里的角色成员数、或规则项里的用户持有的角色数超过上限即违规；</item>
/// <item>条件：指派规则项里的角色时，按条件引擎判定被指派的用户（主体）与发起这次指派的请求（环境），不成立即违规</item>
/// </list>
/// 只报这次变更带进来的违规（变更之前已有的不拦）；静态的判定不看角色启停，按结构判定
/// 违规按规则的处理方式落地（<see cref="Settle"/>）：拒绝的拦下变更；需审批的拦下、由调用方转为授权申请（给用户指派角色与直授权限），审批通过后执行时放行；
/// 警告与只记录的放行并记权限变更日志
/// </remarks>
/// <param name="rules">规则缓存</param>
/// <param name="hierarchy">继承图（按本次工作单元读，继承刚改过也看得到）</param>
/// <param name="members">指派仓储</param>
/// <param name="delegations">委托缓存</param>
/// <param name="delegated">委托仓储（按角色找受托人）</param>
/// <param name="policies">策略求值（条件编译）</param>
/// <param name="conditions">条件求值器</param>
/// <param name="options">授权包配置</param>
/// <param name="services">服务提供器（属性来源查库）</param>
/// <param name="clock">时间源</param>
public sealed class ConstraintEnforcer(
    ConstraintRules rules,
    RoleHierarchyService hierarchy,
    IRepository<SysUserRole, Guid> members,
    Delegations delegations,
    IRepository<SysPermissionDelegation, Guid> delegated,
    AccessPolicyEvaluator policies,
    IConditionEvaluator conditions,
    AccessOptions options,
    IServiceProvider services,
    TimeProvider clock)
{
    /// <summary>
    /// 取用户在这一侧持有的角色
    /// </summary>
    /// <remarks>
    /// 静态职责分离与基数用
    /// 没过期的指派（还没生效的也算）与没过期的角色委托
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="userId">用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>直接持有的角色，不含经继承得到的上级</returns>
    public async Task<HashSet<Guid>> HeldRolesAsync(string owner, Guid userId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var rows = await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.OwnerTenantId == owner && m.UserId == userId)), cancellationToken).ConfigureAwait(false);
        // 还没生效的指派也算：到点自动生效时不会再判定一次，只能现在就算进来
        var held = rows.Where(m => m.ExpiresAt is null || m.ExpiresAt > now).Select(static m => m.RoleId).ToHashSet();
        // 别人委托给他的角色同样算持有
        foreach (var delegation in await delegations.OfAsync(owner, userId, cancellationToken).ConfigureAwait(false))
        {
            if (delegation.RoleId is { } roleId && delegation.ExpiresAt > now)
            {
                held.Add(roleId);
            }
        }

        return held;
    }

    /// <summary>
    /// 角色在这一侧没过期的成员数（基数用）
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="roleId">角色</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>成员数，只数指派、不数委托，同一用户只算一次</returns>
    public async Task<int> MemberCountAsync(string owner, Guid roleId, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var rows = await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.OwnerTenantId == owner && m.RoleId == roleId)), cancellationToken).ConfigureAwait(false);
        return rows.Where(m => m.ExpiresAt is null || m.ExpiresAt > now).Select(static m => m.UserId).Distinct().Count();
    }

    /// <summary>
    /// 用户要多持有一些角色：静态职责分离、用户的角色数基数与条件
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="userId">用户</param>
    /// <param name="userName">登录名（条件的主体属性）</param>
    /// <param name="heldAfter">变更之后持有的角色（含新增的）</param>
    /// <param name="adding">这次新增的角色</param>
    /// <param name="context">调用上下文（条件的环境属性取这次请求）</param>
    /// <returns>违反的规则；没有违规为空列表</returns>
    public async Task<IReadOnlyList<ConstraintViolation>> CheckUserRolesAsync(string owner, Guid userId, string? userName, IReadOnlyCollection<Guid> heldAfter, IReadOnlyCollection<Guid> adding, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(heldAfter);
        ArgumentNullException.ThrowIfNull(adding);
        ArgumentNullException.ThrowIfNull(context);
        var now = clock.GetUtcNow();
        // 没有生效的规则，或这次没有新增角色，就不会带进新的违规
        var effective = await EffectiveAsync(owner, now, context.CancellationToken).ConfigureAwait(false);
        if (effective.Count == 0 || adding.Count == 0)
        {
            return [];
        }

        var violations = new List<ConstraintViolation>();
        // 静态职责分离：持有的与新增的都按继承展开上级，再按组判定
        var separation = effective.Where(static r => r.Type == ConstraintType.Ssd).ToList();
        if (separation.Count > 0)
        {
            var graph = await hierarchy.GraphOfAsync(owner, context.CancellationToken).ConfigureAwait(false);
            violations.AddRange(GroupViolations(separation, Expand(graph, heldAfter), Expand(graph, adding)));
        }

        // 基数：规则点名了这个用户，且变更之后的角色数超过上限
        var user = userId.ToString("D");
        violations.AddRange(effective
            .Where(r => r.Type == ConstraintType.Cardinality && r.TargetType == ConstraintTargetType.User && heldAfter.Count > r.MaxAllowed && r.Items.Any(i => string.Equals(i.TargetId, user, StringComparison.OrdinalIgnoreCase)))
            .Select(r => new ConstraintViolation(r, null, [user])));

        // 条件：规则点名了这次新增的角色时，条件成立才不算违规
        var conditional = effective.Where(static r => r.Type == ConstraintType.Condition).ToList();
        if (conditional.Count > 0)
        {
            IConditionAttributeSource? source = null;
            foreach (var rule in conditional)
            {
                // 这次新增的角色都不在规则项里，与这条规则无关
                var targets = adding.Select(static r => r.ToString("D")).Where(r => rule.Items.Any(i => string.Equals(i.TargetId, r, StringComparison.OrdinalIgnoreCase))).ToList();
                if (targets.Count == 0)
                {
                    continue;
                }

                // 几条规则共用一份属性来源：主体是被指派的用户，环境是发起这次指派的请求
                source ??= ConditionAttributeSource.Create(AccessRequests.ForAssignment(context, owner, userId, userName, heldAfter, now), services, options);
                // 条件借访问策略的编译来用；编译出错或没有条件都按不成立处理
                var compiled = policies.Compile(new AccessPolicyView(rule.Id, rule.Code, rule.Name, AccessPolicyAction.LogOnly, 0, null, null, rule.Conditions));
                var met = compiled.Errors.Count == 0 && !compiled.IsEmpty && (await conditions.EvaluateAsync(compiled, source, explain: false, context.CancellationToken).ConfigureAwait(false)).IsMatched;
                if (!met)
                {
                    violations.Add(new ConstraintViolation(rule, null, targets));
                }
            }
        }

        return violations;
    }

    /// <summary>
    /// 角色要多出一些成员：角色的成员数基数
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="roleId">角色</param>
    /// <param name="membersAfter">变更之后的成员数</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>超过上限的规则；没有违规为空列表</returns>
    public async Task<IReadOnlyList<ConstraintViolation>> CheckRoleMembersAsync(string owner, Guid roleId, int membersAfter, CancellationToken cancellationToken)
    {
        var role = roleId.ToString("D");
        return [.. (await EffectiveAsync(owner, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false))
            .Where(r => r.Type == ConstraintType.Cardinality && r.TargetType == ConstraintTargetType.Role && membersAfter > r.MaxAllowed && r.Items.Any(i => string.Equals(i.TargetId, role, StringComparison.OrdinalIgnoreCase)))
            .Select(r => new ConstraintViolation(r, null, [role]))];
    }

    /// <summary>
    /// 角色或用户要多直接持有一些权限码：权限互斥
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="heldAfter">变更之后直接持有的权限码（含新增的）</param>
    /// <param name="adding">这次新增的权限码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>违反的规则；没有违规为空列表</returns>
    public async Task<IReadOnlyList<ConstraintViolation>> CheckPermissionsAsync(string owner, IReadOnlyCollection<string> heldAfter, IReadOnlyCollection<string> adding, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(heldAfter);
        ArgumentNullException.ThrowIfNull(adding);
        var exclusive = (await EffectiveAsync(owner, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false)).Where(static r => r.Type == ConstraintType.MutualExclusion).ToList();
        // 没有互斥规则或没有新增，就不会带进新的违规；否则按组判定
        return exclusive.Count == 0 || adding.Count == 0
            ? []
            : [.. GroupViolations(exclusive, heldAfter.ToHashSet(StringComparer.Ordinal), adding.ToHashSet(StringComparer.Ordinal))];
    }

    /// <summary>
    /// 让一批要直接授予的权限码逐个过权限互斥
    /// </summary>
    /// <remarks>
    /// 前面放行的算已持有；拦截类违规的挑出来，警告与只记录的放行并记日志
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="held">主体此刻直接持有的权限码</param>
    /// <param name="candidates">要授予的权限码</param>
    /// <param name="context">调用上下文</param>
    /// <param name="roleId">主体是角色时的角色</param>
    /// <param name="userId">主体是用户时的用户</param>
    /// <param name="approvedBy">批准这次授予的授权申请；不是审批通过后执行的为空</param>
    /// <returns>被拦下的权限码与原因</returns>
    public async Task<IReadOnlyList<(string Permission, Error Reason)>> ScreenPermissionsAsync(string owner, IReadOnlyCollection<string> held, IReadOnlyList<string> candidates, InvocationContext context, Guid? roleId = null, Guid? userId = null, Guid? approvedBy = null)
    {
        ArgumentNullException.ThrowIfNull(held);
        ArgumentNullException.ThrowIfNull(candidates);
        ArgumentNullException.ThrowIfNull(context);
        var current = held.ToHashSet(StringComparer.Ordinal);
        var blocked = new List<(string Permission, Error Reason)>();
        foreach (var code in candidates)
        {
            // 已经直接持有的不算新增，不用判
            if (current.Contains(code))
            {
                continue;
            }

            // 逐个判定：前面放行的算进已持有，同一批里互斥的码由先来的占住名额
            var violations = await CheckPermissionsAsync(owner, [.. current, code], [code], context.CancellationToken).ConfigureAwait(false);
            if (Settle(context, violations, roleId, userId, approvedBy) is { } reason)
            {
                blocked.Add((code, reason));
                continue;
            }

            current.Add(code);
        }

        return blocked;
    }

    /// <summary>
    /// 检查角色多出上级后的静态职责分离
    /// </summary>
    /// <remarks>
    /// 一组角色的上级（含它们自己）要多出一些上级：静态职责分离（继承变更后，持有这个角色或它的下级的用户）
    /// </remarks>
    /// <param name="owner">所属侧</param>
    /// <param name="roleId">改了上级的角色</param>
    /// <param name="addedParents">新加的直接上级</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>受影响的用户与他触犯的规则；没有违规为空列表</returns>
    public async Task<IReadOnlyList<(Guid UserId, ConstraintViolation Violation)>> CheckInheritanceAsync(string owner, Guid roleId, IReadOnlyCollection<Guid> addedParents, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(addedParents);
        var now = clock.GetUtcNow();
        var separation = (await EffectiveAsync(owner, now, cancellationToken).ConfigureAwait(false)).Where(static r => r.Type == ConstraintType.Ssd).ToList();
        // 没有静态职责分离规则，或没有新加上级，就不会带进新的违规
        if (separation.Count == 0 || addedParents.Count == 0)
        {
            return [];
        }

        var graph = await hierarchy.GraphOfAsync(owner, cancellationToken).ConfigureAwait(false);
        // 这次带进来的是新加的上级连同它们的上级
        var contributed = Expand(graph, addedParents);
        // 受影响的是持有这个角色或它任一下级的用户：下级经它也接到新上级
        var affected = graph.DescendantsOf(roleId).Select(static d => d.RoleId).Append(roleId).ToList();
        var holders = (await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.OwnerTenantId == owner && affected.Contains(m.RoleId))), cancellationToken).ConfigureAwait(false))
            .Where(m => m.ExpiresAt is null || m.ExpiresAt > now)
            .Select(static m => m.UserId)
            .ToHashSet();
        // 别人把这些角色委托给他的同样算持有，与 HeldRolesAsync 一个口径
        var delegates = await delegated.ListAsync(EntityQuery.All<SysPermissionDelegation>().Where(new Specification<SysPermissionDelegation>(d => d.OwnerTenantId == owner && d.RoleId.HasValue && affected.Contains(d.RoleId.Value) && !d.RevokedAt.HasValue && d.ExpiresAt > now)), cancellationToken).ConfigureAwait(false);
        holders.UnionWith(delegates.Select(static d => d.DelegateeId));
        var violations = new List<(Guid, ConstraintViolation)>();
        // 逐个用户按他的全部角色展开再判，只报有新上级参与的违规
        foreach (var userId in holders)
        {
            var held = await HeldRolesAsync(owner, userId, cancellationToken).ConfigureAwait(false);
            violations.AddRange(GroupViolations(separation, Expand(graph, held), contributed).Select(v => (userId, v)));
        }

        return violations;
    }

    /// <summary>
    /// 按动态职责分离选出要激活的角色
    /// </summary>
    /// <remarks>
    /// 按顺序逐个尝试激活，加上它会违反拦截类 DSD 规则的不激活（同一组只留排序最前的）；警告与只记录类的违规照样激活并交回记录
    /// </remarks>
    /// <param name="owner">会话的一侧</param>
    /// <param name="ordered">候选角色，按优先顺序</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>激活的角色、没激活的角色与拦下它的违规、照样激活但要记录的违规</returns>
    public async Task<(IReadOnlyList<Guid> Activated, IReadOnlyList<(Guid RoleId, ConstraintViolation Violation)> Dropped, IReadOnlyList<ConstraintViolation> Tolerated)> SelectActivationAsync(string owner, IReadOnlyList<Guid> ordered, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ordered);
        var dynamic = (await EffectiveAsync(owner, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false)).Where(static r => r.Type == ConstraintType.Dsd).ToList();
        // 没有动态职责分离规则：候选全部激活
        if (dynamic.Count == 0)
        {
            return (ordered, [], []);
        }

        var graph = await hierarchy.GraphOfAsync(owner, cancellationToken).ConfigureAwait(false);
        var activated = new List<Guid>();
        var dropped = new List<(Guid, ConstraintViolation)>();
        var tolerated = new List<ConstraintViolation>();
        foreach (var roleId in ordered)
        {
            // 假设激活它：与已激活的一起按继承展开，看它会带进哪些违规
            var found = GroupViolations(dynamic, Expand(graph, [.. activated, roleId]), Expand(graph, [roleId])).ToList();
            // 会被拦下的不激活，已经激活的不受影响，所以排在前面的优先
            if (found.FirstOrDefault(static v => v.Rule.IsBlocking) is { } blocking)
            {
                dropped.Add((roleId, blocking));
                continue;
            }

            // 剩下的违规只是警告或只记录：照样激活，交给调用方记日志
            activated.Add(roleId);
            tolerated.AddRange(found);
        }

        return (activated, dropped, tolerated);
    }

    /// <summary>
    /// 动态职责分离：一个指定的激活集（本人换激活集）
    /// </summary>
    /// <param name="owner">会话的一侧</param>
    /// <param name="activated">要激活的全部角色</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>违反的规则；没有违规为空列表</returns>
    public async Task<IReadOnlyList<ConstraintViolation>> CheckActivationAsync(string owner, IReadOnlyCollection<Guid> activated, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(activated);
        var dynamic = (await EffectiveAsync(owner, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false)).Where(static r => r.Type == ConstraintType.Dsd).ToList();
        if (dynamic.Count == 0)
        {
            return [];
        }

        var graph = await hierarchy.GraphOfAsync(owner, cancellationToken).ConfigureAwait(false);
        // 激活集是整体换上的，里面每个角色都当作这次带进来的
        var expanded = Expand(graph, activated);
        return [.. GroupViolations(dynamic, expanded, expanded)];
    }

    /// <summary>
    /// 按处理方式落地违规
    /// </summary>
    /// <remarks>
    /// 有拒绝类的违规即返回 <c>ACCESS_CONFLICT_012</c>；有需审批类的、且这次变更不是审批通过后执行的，返回 <c>ACCESS_CONFLICT_018</c>（这次变更不做，什么都不记）
    /// 否则每条违规记一条权限变更日志：警告与只记录的照常记，需审批的记下批准它的授权申请
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="violations">违规</param>
    /// <param name="roleId">变更涉及的角色</param>
    /// <param name="userId">变更涉及的用户</param>
    /// <param name="approvedBy">批准这次变更的授权申请；不是审批通过后执行的为空</param>
    /// <returns>拦下时的错误；放行为空</returns>
    public static Error? Settle(InvocationContext context, IReadOnlyList<ConstraintViolation> violations, Guid? roleId = null, Guid? userId = null, Guid? approvedBy = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(violations);
        // 先看有没有拦下的：拦下就什么都不记，放行了才逐条记日志
        if (Blocking(violations, approvedBy is not null) is { } blocked)
        {
            return blocked;
        }

        foreach (var violation in violations)
        {
            Record(context, violation, roleId, userId, approvedBy);
        }

        return null;
    }

    /// <summary>
    /// 违规里拦下这次变更的那条，作为错误
    /// </summary>
    /// <remarks>
    /// 拒绝类优先于需审批类。只判定、不记日志：用于变更之前的预检，真正变更时仍经 <see cref="Settle"/> 落地
    /// </remarks>
    /// <param name="violations">违规</param>
    /// <param name="approved">这次变更已审批通过：需审批类不再拦</param>
    /// <returns>没有拦下时为空</returns>
    public static Error? Blocking(IReadOnlyList<ConstraintViolation> violations, bool approved = false)
    {
        ArgumentNullException.ThrowIfNull(violations);
        // 拒绝类在前：审批通过了也照样拦
        if (violations.FirstOrDefault(static v => v.Rule.Action == ConstraintViolationAction.Deny) is { } denied)
        {
            return Error.Conflict(AccessErrors.ConstraintViolated, AccessMessages.ConstraintViolated, RuleArguments(denied.Rule));
        }

        // 需审批类：还没审批通过才拦
        return !approved && violations.FirstOrDefault(static v => v.Rule.Action == ConstraintViolationAction.RequireApproval) is { } pending
            ? Error.Conflict(AccessErrors.ConstraintApprovalRequired, AccessMessages.ConstraintApprovalRequired, RuleArguments(pending.Rule))
            : null;
    }

    /// <summary>
    /// 消息参数：规则的编码与名称
    /// </summary>
    /// <param name="rule">违反的规则</param>
    /// <returns>键为 <c>code</c> 与 <c>name</c> 的消息参数</returns>
    public static IReadOnlyDictionary<string, object?> RuleArguments(ConstraintRuleView rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        return MessageArguments.Of(("code", rule.Code), ("name", rule.Name));
    }

    /// <summary>
    /// 记一条放行了的违规
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="violation">违规</param>
    /// <param name="roleId">变更涉及的角色</param>
    /// <param name="userId">变更涉及的用户</param>
    /// <param name="approvedBy">批准这次变更的授权申请</param>
    public static void Record(InvocationContext context, ConstraintViolation violation, Guid? roleId = null, Guid? userId = null, Guid? approvedBy = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(violation);
        // 说明里带上组号与批准它的授权申请，事后查得到是哪一组、凭什么放行
        var group = violation.GroupNo is { } number ? $" group:{number}" : string.Empty;
        var request = approvedBy is { } id ? $" request:{id:D}" : string.Empty;
        context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.ConstraintViolation)
        {
            RoleId = roleId,
            TargetUserId = userId,
            PermissionCodes = violation.Rule.TargetType == ConstraintTargetType.Permission ? violation.Targets : [],
            Detail = $"{violation.Rule.Code} {violation.Rule.Type} {violation.Rule.Action}{group} targets:{string.Join(',', violation.Targets)}{request}",
        });
    }

    /// <summary>
    /// 这一侧此刻生效的规则
    /// </summary>
    /// <param name="owner">所属侧</param>
    /// <param name="now">判定时刻</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>启用且在有效期内的规则，按优先级从大到小</returns>
    private async Task<IReadOnlyList<ConstraintRuleView>> EffectiveAsync(string owner, DateTimeOffset now, CancellationToken cancellationToken)
        => [.. (await rules.OfAsync(owner, cancellationToken).ConfigureAwait(false)).Where(r => r.IsEffectiveAt(now))];

    /// <summary>
    /// 角色连同它经继承可达的全部上级
    /// </summary>
    /// <remarks>
    /// 不看启停：停用的角色也照样展开
    /// </remarks>
    /// <param name="graph">继承图</param>
    /// <param name="roleIds">角色</param>
    /// <returns>角色 ID 的集合，比对不分大小写</returns>
    private static HashSet<string> Expand(RoleGraph graph, IEnumerable<Guid> roleIds)
    {
        var expanded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var roleId in roleIds)
        {
            expanded.Add(roleId.ToString("D"));
            foreach (var ancestor in graph.AncestorsOf(roleId))
            {
                expanded.Add(ancestor.RoleId.ToString("D"));
            }
        }

        return expanded;
    }

    /// <summary>
    /// 按组判定违规
    /// </summary>
    /// <remarks>
    /// 同一组里持有的项超过上限、且其中有这次带进来的，即一次违规
    /// </remarks>
    /// <param name="applicable">要判定的规则</param>
    /// <param name="held">变更之后持有的项</param>
    /// <param name="contributed">这次带进来的项</param>
    /// <returns>违规，一组一条</returns>
    private static IEnumerable<ConstraintViolation> GroupViolations(IEnumerable<ConstraintRuleView> applicable, HashSet<string> held, HashSet<string> contributed)
    {
        foreach (var rule in applicable)
        {
            foreach (var group in rule.Items.GroupBy(static i => i.GroupNo))
            {
                var matched = group.Select(static i => i.TargetId).Where(held.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                // 超过上限但没有这次带进来的项，是变更之前就有的违规，不拦
                if (matched.Count > rule.MaxAllowed && matched.Any(contributed.Contains))
                {
                    yield return new ConstraintViolation(rule, group.Key, matched);
                }
            }
        }
    }
}
