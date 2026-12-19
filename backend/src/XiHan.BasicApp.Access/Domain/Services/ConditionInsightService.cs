// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Operations.PermissionConditions;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Conditions;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 权限条件的试算、影响试算与盘点
/// </summary>
/// <remarks>
/// 试算按用户此刻的有效指派与委托组装授予全貌、
/// 按给定的请求情形逐组逐子句说明；影响试算列出一个绑定影响到的人（角色即它及其下级角色的有效成员，最多 200 人按登录名）；盘点给出这一侧每条子句的诊断与所在组的结论
/// </remarks>
/// <param name="evaluator">授予全貌</param>
/// <param name="decider">条件判定</param>
/// <param name="conditions">条件写入规则（绑定）</param>
/// <param name="hierarchy">继承图</param>
/// <param name="users">用户仓储</param>
/// <param name="sideUsers">这一侧的用户（含外部成员）</param>
/// <param name="members">角色指派仓储</param>
/// <param name="conditionRows">条件仓储</param>
/// <param name="roles">角色查找</param>
/// <param name="catalog">权限目录</param>
/// <param name="registry">条件属性登记表</param>
/// <param name="compiler">条件编译器</param>
/// <param name="options">授权包配置</param>
/// <param name="services">服务提供器（属性来源查库）</param>
/// <param name="clock">时间源</param>
public sealed class ConditionInsightService(
    GrantEvaluator evaluator,
    ConditionDecider decider,
    PermissionConditionService conditions,
    RoleHierarchyService hierarchy,
    IRepository<SysUser, Guid> users,
    SideUsers sideUsers,
    IRepository<SysUserRole, Guid> members,
    IRepository<SysPermissionCondition, Guid> conditionRows,
    RoleService roles,
    PermissionCatalog catalog,
    IConditionAttributeRegistry registry,
    IConditionCompiler compiler,
    AccessOptions options,
    IServiceProvider services,
    TimeProvider clock)
{
    /// <summary>
    /// 影响试算最多列几人
    /// </summary>
    public const int BatchLimit = 200;

    /// <summary>
    /// 单人试算
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="request">要试的用户、权限码与假设的请求情形</param>
    /// <param name="localize">把错误翻译成调用方语言</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结论与每条授予路径的说明；权限码或地址不对、用户不在这一侧即失败</returns>
    public async Task<Result<ConditionTrialResponse>> TrialAsync(string owner, ConditionTrialRequest request, Func<Error, string> localize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(localize);
        var checkedRequest = Check(request.Permission, request.Ip);
        if (checkedRequest.IsFailure)
        {
            return checkedRequest.Error!;
        }

        if (!(await sideUsers.FindWithSupportAsync(request.UserId, owner, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user))
        {
            return Error.NotFound(AccessErrors.MemberNotFound, AccessMessages.MemberNotFound, MessageArguments.Of(("id", request.UserId)));
        }

        // 按判定时刻的有效指派与委托拼出他的全部授予，不看他手上的令牌
        var time = request.Time ?? clock.GetUtcNow();
        var viewed = await evaluator.ViewOfAsync(owner, user.Id, time, cancellationToken).ConfigureAwait(false);
        if (!viewed.TryGetValue(out var view))
        {
            return viewed.Error!;
        }

        // 假设的情形当成一次请求去判定；说明模式下每条路径都算出来，不因为已经成立就停
        var source = ConditionAttributeSource.Create(RequestOf(owner, user, view, request.Permission, request.Ip, request.UserAgent, request.Path, request.Method, request.IsImpersonating, time), services, options);
        var decision = await decider.DecideAsync(view, request.Permission, source, explain: true, cancellationToken).ConfigureAwait(false);
        // 结论里只有角色与用户的 ID，补上名称给人看
        var names = await NamesAsync(owner, decision, cancellationToken).ConfigureAwait(false);
        return new ConditionTrialResponse(
            decision.Verdict,
            user.Id,
            user.UserName,
            request.Permission,
            request.Ip,
            time,
            options.ConditionTimeZone.Id,
            [.. decision.Denies.Select(d => SetOf(d, names, localize))],
            [.. decision.Paths.Select(p => new ConditionTrialPathResponse(
                p.Source,
                p.RoleId,
                p.RoleId is { } roleId ? names.GetValueOrDefault(roleId) : null,
                p.HasUnconditionalGrant,
                [.. p.GrantSets.Select(s => SetOf(s, names, localize))],
                [.. p.DenySets.Select(s => SetOf(s, names, localize))],
                p.Holds))]);
    }

    /// <summary>
    /// 影响试算：一个绑定影响到的人此刻各自的结论
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="request">绑定的主体、权限码与假设的请求情形</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐人的结论；权限码或地址不对、主体不可用即失败</returns>
    public async Task<Result<ConditionBatchTrialResponse>> BatchTrialAsync(string owner, ConditionBatchTrialRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var checkedRequest = Check(request.Permission, request.Ip);
        if (checkedRequest.IsFailure)
        {
            return checkedRequest.Error!;
        }

        // 主体不在这一侧、角色停用或是内置角色，就没有可试的
        var bindings = await conditions.BindingsAsync(owner, request.SubjectKind, request.SubjectId, cancellationToken).ConfigureAwait(false);
        if (bindings.IsFailure)
        {
            return bindings.Error!;
        }

        var time = request.Time ?? clock.GetUtcNow();
        // 找出受影响的人，按登录名排好
        var holders = await HoldersAsync(owner, request.SubjectKind, request.SubjectId, time, cancellationToken).ConfigureAwait(false);
        var people = (await sideUsers.FindManyWithSupportAsync(holders, owner, cancellationToken).ConfigureAwait(false))
            .OrderBy(static u => u.UserName, StringComparer.OrdinalIgnoreCase)
            .ToList();
        var items = new List<ConditionBatchTrialItemResponse>();
        // 逐人判定，最多算到上限；只要结论，不要说明
        foreach (var user in people.Take(BatchLimit))
        {
            var viewed = await evaluator.ViewOfAsync(owner, user.Id, time, cancellationToken).ConfigureAwait(false);
            if (!viewed.TryGetValue(out var view))
            {
                return viewed.Error!;
            }

            var source = ConditionAttributeSource.Create(RequestOf(owner, user, view, request.Permission, request.Ip, request.UserAgent, request.Path, request.Method, false, time), services, options);
            var decision = await decider.DecideAsync(view, request.Permission, source, explain: false, cancellationToken).ConfigureAwait(false);
            items.Add(new ConditionBatchTrialItemResponse(user.Id, user.UserName, decision.Verdict));
        }

        // 给出总人数与有没有被截断，让人知道列表不是全部
        return new ConditionBatchTrialResponse(request.Permission, people.Count, people.Count > BatchLimit, items);
    }

    /// <summary>
    /// 盘点：这一侧每条子句的诊断与所在组的结论
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="localize">把错误翻译成调用方语言</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>盘点结果，每条子句一行</returns>
    public async Task<ConditionInventoryResponse> InventoryAsync(string owner, Func<Error, string> localize, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(localize);
        var rows = await conditionRows.ListAsync(EntityQuery.All<SysPermissionCondition>().Where(new Specification<SysPermissionCondition>(c => c.OwnerTenantId == owner)), cancellationToken).ConfigureAwait(false);
        // 每个主体此刻还在的绑定；主体已删或停用时取不到，当作一个都不在
        var active = new Dictionary<(GrantSubjectKind, Guid), HashSet<(string, PermissionAction)>>();
        var names = new Dictionary<Guid, string>();
        foreach (var subject in rows.Select(static c => (c.SubjectKind, c.SubjectId)).Distinct())
        {
            var bindings = await conditions.BindingsAsync(owner, subject.SubjectKind, subject.SubjectId, cancellationToken).ConfigureAwait(false);
            active[subject] = bindings.TryGetValue(out var current) ? [.. current.Select(static b => (b.Permission, b.Action))] : [];
        }

        // 主体的名称：角色用名称，用户用显示名加登录名；已删的没有名称
        foreach (var role in await roles.FindManyAsync([.. rows.Where(static c => c.SubjectKind == GrantSubjectKind.Role).Select(static c => c.SubjectId).Distinct()], owner, cancellationToken).ConfigureAwait(false))
        {
            names[role.Id] = role.Name;
        }

        foreach (var user in await users.FindManyAsync([.. rows.Where(static c => c.SubjectKind == GrantSubjectKind.User).Select(static c => c.SubjectId).Distinct()], cancellationToken).ConfigureAwait(false))
        {
            names[user.Id] = $"{user.DisplayName} (@{user.UserName})";
        }

        // 逐条子句诊断：属性没登记或用了别名、编译不过、绑定已经不在，可以同时有几样
        var diagnosed = rows.Select(c =>
        {
            var diagnostics = new List<ConditionDiagnostic>();
            string? message = null;
            if (!registry.TryResolve(c.AttributeName, out var resolution))
            {
                diagnostics.Add(ConditionDiagnostic.UnregisteredAttribute);
            }
            else if (resolution.IsAlias)
            {
                diagnostics.Add(ConditionDiagnostic.LegacyName);
            }

            var compiled = compiler.Compile(new ConditionSet([new ConditionGroup([new ConditionClause(c.AttributeName, c.Operator, c.Value, c.IsNegated)])]), new ConditionCompileOptions { TimeZone = options.ConditionTimeZone });
            // 属性没登记的上面已经记过，不再重复记成编译不过
            if (compiled.Errors.Count > 0 && resolution is not null)
            {
                diagnostics.Add(ConditionDiagnostic.InvalidCondition);
                message = localize(compiled.Errors[0].Error);
            }

            if (!active.GetValueOrDefault((c.SubjectKind, c.SubjectId), []).Contains((c.Permission, c.Action)))
            {
                diagnostics.Add(ConditionDiagnostic.BindingInactive);
            }

            return (Row: c, Diagnostics: diagnostics, Message: message);
        }).ToList();

        // 组的结论：绑定不在 > 全部停用 > 有用不了的启用子句 > 正常
        var conclusions = diagnosed
            .GroupBy(static d => (d.Row.SubjectKind, d.Row.SubjectId, d.Row.Permission, d.Row.Action, d.Row.GroupNo))
            .ToDictionary(static g => g.Key, static g =>
                g.Any(static d => d.Diagnostics.Contains(ConditionDiagnostic.BindingInactive)) ? ConditionGroupConclusion.BindingInactive
                : g.All(static d => d.Row.Status != ConditionStatus.Active) ? ConditionGroupConclusion.Disabled
                : g.Any(static d => d.Row.Status == ConditionStatus.Active && (d.Diagnostics.Contains(ConditionDiagnostic.UnregisteredAttribute) || d.Diagnostics.Contains(ConditionDiagnostic.InvalidCondition))) ? ConditionGroupConclusion.NeverMatches
                : ConditionGroupConclusion.Evaluable);
        // 同一绑定、同一组的子句排在一起，每条带上所在组的结论
        var items = diagnosed
            .OrderBy(static d => d.Row.SubjectKind).ThenBy(static d => d.Row.SubjectId).ThenBy(static d => d.Row.Permission, StringComparer.Ordinal).ThenBy(static d => d.Row.Action).ThenBy(static d => d.Row.GroupNo).ThenBy(static d => d.Row.CreatedAt)
            .Select(d => new ConditionInventoryItemResponse(
                d.Row.Id, d.Row.SubjectKind, d.Row.SubjectId, names.GetValueOrDefault(d.Row.SubjectId), d.Row.Permission, d.Row.Action, d.Row.GroupNo, d.Row.AttributeName, d.Row.Operator, d.Row.IsNegated, d.Row.Value, d.Row.Status,
                d.Diagnostics, d.Message, conclusions[(d.Row.SubjectKind, d.Row.SubjectId, d.Row.Permission, d.Row.Action, d.Row.GroupNo)]))
            .ToList();
        return new ConditionInventoryResponse(clock.GetUtcNow(), rows.Count, rows.Select(static c => (c.SubjectKind, c.SubjectId, c.Permission, c.Action)).Distinct().Count(), items);
    }

    /// <summary>
    /// 校验权限码与地址
    /// </summary>
    /// <param name="permission">权限码</param>
    /// <param name="ip">地址，可以不填</param>
    /// <returns>权限码不在目录里、地址写错即失败</returns>
    private Result Check(string permission, string? ip)
    {
        if (catalog.Find(permission.Trim()) is null)
        {
            return Error.Validation(AccessErrors.PermissionUnknown, AccessMessages.PermissionUnknown, MessageArguments.Of(("code", permission)));
        }

        return string.IsNullOrWhiteSpace(ip) || IPAddress.TryParse(ip.Trim(), out _)
            ? Result.Success()
            : Error.Validation(AccessErrors.TrialIpInvalid, AccessMessages.TrialIpInvalid, MessageArguments.Of(("ip", ip)));
    }

    /// <summary>
    /// 把试算的情形拼成一次请求
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="user">假设的用户</param>
    /// <param name="view">他的全部授予，角色从里面取</param>
    /// <param name="permission">权限码</param>
    /// <param name="ip">地址</param>
    /// <param name="userAgent">客户端 User-Agent</param>
    /// <param name="path">请求路径</param>
    /// <param name="method">请求方法</param>
    /// <param name="impersonating">是否当作模仿登录</param>
    /// <param name="time">判定时刻</param>
    /// <returns>判定所用的请求事实</returns>
    private static ConditionRequest RequestOf(string owner, SysUser user, GrantView view, string permission, string? ip, string? userAgent, string? path, string? method, bool impersonating, DateTimeOffset time)
        => new(owner, user.Id, user.UserName, impersonating, [.. view.Roles.Select(static r => r.RoleId)], [permission], path, method, null, ip?.Trim(), userAgent, "http", time);

    /// <summary>
    /// 一个绑定影响到的人
    /// </summary>
    /// <remarks>
    /// 角色：它与它的全部下级角色此刻的有效成员。用户：本人
    /// </remarks>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="kind">主体类别</param>
    /// <param name="subjectId">主体 ID</param>
    /// <param name="time">判定时刻</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户 ID，不重复</returns>
    private async Task<IReadOnlyList<Guid>> HoldersAsync(string owner, GrantSubjectKind kind, Guid subjectId, DateTimeOffset time, CancellationToken cancellationToken)
    {
        if (kind == GrantSubjectKind.User)
        {
            return [subjectId];
        }

        // 下级角色继承上级的授权，所以连下级的成员一起算
        var graph = await hierarchy.GraphOfAsync(owner, cancellationToken).ConfigureAwait(false);
        var roleIds = graph.DescendantsOf(subjectId).Select(static d => d.RoleId).Append(subjectId).ToList();
        var rows = await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.OwnerTenantId == owner && roleIds.Contains(m.RoleId))), cancellationToken).ConfigureAwait(false);
        // 不在有效期内的指派不算，同一人在几个角色里只算一次
        return [.. rows.Where(m => m.IsEffectiveAt(time)).Select(static m => m.UserId).Distinct()];
    }

    /// <summary>
    /// 结论里提到的角色与用户的名称
    /// </summary>
    /// <param name="owner">所属侧：<c>platform</c> 或租户 ID</param>
    /// <param name="decision">判定的结论</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>ID 到名称；已删的不在里面</returns>
    private async Task<Dictionary<Guid, string>> NamesAsync(string owner, ConditionDecision decision, CancellationToken cancellationToken)
    {
        // 把拒绝与各条路径上的条件集摊平，再加上每条路径的链首角色，分角色与用户各查一次
        var sets = decision.Denies.Concat(decision.Paths.SelectMany(static p => p.GrantSets.Concat(p.DenySets))).ToList();
        var roleIds = sets.Where(static s => s.Kind == GrantSubjectKind.Role).Select(static s => s.SubjectId).Concat(decision.Paths.Where(static p => p.RoleId.HasValue).Select(static p => p.RoleId!.Value)).Distinct().ToList();
        var names = (await roles.FindManyAsync(roleIds, owner, cancellationToken).ConfigureAwait(false)).ToDictionary(static r => r.Id, static r => r.Name);
        foreach (var user in await users.FindManyAsync([.. sets.Where(static s => s.Kind == GrantSubjectKind.User).Select(static s => s.SubjectId).Distinct()], cancellationToken).ConfigureAwait(false))
        {
            names[user.Id] = $"{user.DisplayName} (@{user.UserName})";
        }

        return names;
    }

    /// <summary>
    /// 把一个条件集的求值结果转成响应
    /// </summary>
    /// <param name="set">求值结果</param>
    /// <param name="names">主体 ID 到名称</param>
    /// <param name="localize">把错误翻译成调用方语言</param>
    /// <returns>响应，逐组逐子句带说明</returns>
    private static ConditionTrialSetResponse SetOf(ConditionSetResult set, Dictionary<Guid, string> names, Func<Error, string> localize)
        => new(
            set.Kind,
            set.SubjectId,
            names.GetValueOrDefault(set.SubjectId),
            set.Binding,
            set.Action,
            set.Applies,
            set.Evaluation?.Outcome,
            [.. (set.Evaluation?.Groups ?? []).Select(g => new ConditionTrialGroupResponse(
                g.Key,
                g.Outcome,
                [.. g.Clauses.Select(c => new ConditionTrialClauseResponse(c.Key, c.AttributeName, c.Operator, c.IsNegated, c.Value, c.Outcome, c.AttributeValues, c.Reason is { } reason ? localize(reason) : null))]))],
            [.. set.Errors.Select(e => localize(e.Error))]);
}
