// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// 会话的角色激活
/// </summary>
/// <remarks>
/// Access 对 <see cref="ISessionRoleActivator"/> 的实现
/// 激活集记在 <see cref="SysSessionRole"/>，
/// 候选按角色的排序号、再按编码排列，逐个尝试，加上它会违反拦截类动态职责分离规则的不激活（同一 DSD 组只留排序最前的）
/// 激活的原因记调用的操作 ID（<c>auth.login</c>、<c>auth.switch-tenant</c> 等），停用的原因见 <see cref="SysSessionRole.Reason"/>
/// 开会话与续签时有角色被 DSD 停掉或不再持有，另记一条登录日志（<see cref="LoginEvent.RoleActivation"/>，说明里是原因与角色）
/// </remarks>
/// <param name="rows">会话角色仓储</param>
/// <param name="roles">角色查找（排序）</param>
/// <param name="enforcer">约束规则求值</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源</param>
public sealed class SessionRoleActivator(IRepository<SysSessionRole, Guid> rows, RoleService roles, ConstraintEnforcer enforcer, IIdGenerator<Guid> ids, TimeProvider clock) : ISessionRoleActivator
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> StartAsync(Guid sessionId, Guid userId, string tenantId, IReadOnlyList<string> heldRoleIds, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(heldRoleIds);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var now = clock.GetUtcNow();
        var existing = await RowsOfAsync(sessionId, cancellationToken).ConfigureAwait(false);
        var reason = ReasonOf(context);

        // 重新来过：旧的激活一律停用（换了一侧或重新登录）
        foreach (var row in existing.Where(static r => r.Status == SessionRoleStatus.Active))
        {
            Deactivate(row, SessionRoleStatus.Inactive, reason, now);
        }

        // 候选按角色排序逐个尝试：与前面激活的冲突的不激活，只是警告的照样激活
        var ordered = await OrderAsync(tenantId, Parse(heldRoleIds), cancellationToken).ConfigureAwait(false);
        var (activated, dropped, tolerated) = await enforcer.SelectActivationAsync(tenantId, ordered, cancellationToken).ConfigureAwait(false);
        var added = new List<SysSessionRole>();
        foreach (var roleId in activated)
        {
            Activate(existing, added, sessionId, userId, tenantId, roleId, reason, now);
        }

        // 被规则挡下的也留一行停用，原因写明是哪条规则；只是警告的记一条日志
        foreach (var (roleId, violation) in dropped)
        {
            Deactivate(Upsert(existing, added, sessionId, userId, tenantId, roleId, now), SessionRoleStatus.Inactive, "dsd:" + violation.Rule.Code, now);
        }

        foreach (var violation in tolerated)
        {
            ConstraintEnforcer.Record(context, violation, userId: userId);
        }

        await SaveAsync(existing, added, cancellationToken).ConfigureAwait(false);
        LogChanges(context, tenantId, userId, sessionId, dropped, []);
        return [.. activated.Select(static r => r.ToString("D"))];
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<string>> RefreshAsync(Guid sessionId, Guid userId, string tenantId, IReadOnlyList<string> heldRoleIds, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(heldRoleIds);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        var now = clock.GetUtcNow();
        var existing = (await RowsOfAsync(sessionId, cancellationToken).ConfigureAwait(false)).Where(r => string.Equals(r.OwnerTenantId, tenantId, StringComparison.Ordinal)).ToList();
        var held = Parse(heldRoleIds).ToHashSet();

        // 不再持有的记到期；本人或 DSD 停掉的不自动恢复，只有没出现过的与到期后又指派回来的才尝试激活
        var lapsed = existing.Where(r => r.Status == SessionRoleStatus.Active && !held.Contains(r.RoleId)).ToList();
        foreach (var row in lapsed)
        {
            Deactivate(row, SessionRoleStatus.Expired, "not-held", now);
        }

        // 还激活着的排在新角色前面一起核对：有冲突时留下会话正在用的
        var keep = await OrderAsync(tenantId, [.. existing.Where(r => r.Status == SessionRoleStatus.Active).Select(static r => r.RoleId)], cancellationToken).ConfigureAwait(false);
        var known = existing.Where(static r => r.Status != SessionRoleStatus.Expired).Select(static r => r.RoleId).ToHashSet();
        var fresh = await OrderAsync(tenantId, [.. held.Where(r => !known.Contains(r))], cancellationToken).ConfigureAwait(false);
        var (activated, dropped, tolerated) = await enforcer.SelectActivationAsync(tenantId, [.. keep, .. fresh], cancellationToken).ConfigureAwait(false);
        var added = new List<SysSessionRole>();
        foreach (var roleId in activated.Where(r => !keep.Contains(r)))
        {
            Activate(existing, added, sessionId, userId, tenantId, roleId, ReasonOf(context), now);
        }

        // 被规则挡下的记停用（原来激活着的也可能因规则变了而停掉），只是警告的记一条日志
        foreach (var (roleId, violation) in dropped)
        {
            Deactivate(Upsert(existing, added, sessionId, userId, tenantId, roleId, now), SessionRoleStatus.Inactive, "dsd:" + violation.Rule.Code, now);
        }

        foreach (var violation in tolerated)
        {
            ConstraintEnforcer.Record(context, violation, userId: userId);
        }

        await SaveAsync(existing, added, cancellationToken).ConfigureAwait(false);
        LogChanges(context, tenantId, userId, sessionId, dropped, [.. lapsed.Select(static r => r.RoleId)]);
        return [.. activated.Select(static r => r.ToString("D"))];
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<string>>> ActivateAsync(Guid sessionId, Guid userId, string tenantId, IReadOnlyList<string> heldRoleIds, IReadOnlyList<string> requestedRoleIds, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(heldRoleIds);
        ArgumentNullException.ThrowIfNull(requestedRoleIds);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        // 要激活的须都此刻持有，有一个不是就整个拒绝
        var held = Parse(heldRoleIds).ToHashSet();
        var requested = new List<Guid>();
        foreach (var raw in requestedRoleIds.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!Guid.TryParse(raw, out var roleId) || !held.Contains(roleId))
            {
                return Error.Validation(AccessErrors.ActivationRoleNotHeld, AccessMessages.ActivationRoleNotHeld, MessageArguments.Of(("id", raw)));
            }

            requested.Add(roleId);
        }

        // 这批角色合起来不能违反动态职责分离，被拦下时激活集不变
        var violations = await enforcer.CheckActivationAsync(tenantId, requested, cancellationToken).ConfigureAwait(false);
        if (ConstraintEnforcer.Settle(context, violations, userId: userId) is { } blocked)
        {
            return blocked;
        }

        var now = clock.GetUtcNow();
        // 这一侧原来激活着、这次没选的停掉：还持有的记停用，不再持有的记到期
        var existing = (await RowsOfAsync(sessionId, cancellationToken).ConfigureAwait(false)).Where(r => string.Equals(r.OwnerTenantId, tenantId, StringComparison.Ordinal)).ToList();
        foreach (var row in existing.Where(r => r.Status == SessionRoleStatus.Active && !requested.Contains(r.RoleId)))
        {
            Deactivate(row, held.Contains(row.RoleId) ? SessionRoleStatus.Inactive : SessionRoleStatus.Expired, held.Contains(row.RoleId) ? "manual" : "not-held", now);
        }

        // 选中的全部记成激活中，停用过的行就地改回来
        var added = new List<SysSessionRole>();
        var ordered = await OrderAsync(tenantId, requested, cancellationToken).ConfigureAwait(false);
        foreach (var roleId in ordered)
        {
            Activate(existing, added, sessionId, userId, tenantId, roleId, "manual", now);
        }

        await SaveAsync(existing, added, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<string>>([.. ordered.Select(static r => r.ToString("D"))]);
    }

    /// <summary>
    /// 会话在各侧的角色行
    /// </summary>
    /// <param name="sessionId">会话</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>角色行，含已停用与已到期的</returns>
    private async Task<List<SysSessionRole>> RowsOfAsync(Guid sessionId, CancellationToken cancellationToken)
        => [.. await rows.ListAsync(EntityQuery.All<SysSessionRole>().Where(new Specification<SysSessionRole>(r => r.SessionId == sessionId)), cancellationToken).ConfigureAwait(false)];

    /// <summary>
    /// 按角色的排序号、再按编码排好
    /// </summary>
    /// <remarks>
    /// 这一侧找不到的角色排在最后
    /// </remarks>
    /// <param name="tenantId">会话的一侧</param>
    /// <param name="roleIds">角色</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>排好的角色 ID，去重</returns>
    private async Task<List<Guid>> OrderAsync(string tenantId, List<Guid> roleIds, CancellationToken cancellationToken)
    {
        if (roleIds.Count == 0)
        {
            return [];
        }

        var found = (await roles.FindManyAsync(roleIds, tenantId, cancellationToken).ConfigureAwait(false)).ToDictionary(static r => r.Id);
        return [.. roleIds.Distinct()
            .OrderBy(r => found.TryGetValue(r, out var role) ? role.Order : int.MaxValue)
            .ThenBy(r => found.TryGetValue(r, out var role) ? role.Code : r.ToString("D"), StringComparer.Ordinal)];
    }

    /// <summary>
    /// 角色被停掉或不再持有时记一条登录日志
    /// </summary>
    /// <remarks>
    /// 说明里写明原因与角色：被规则挡下的是 <c>dsd:&lt;规则编码&gt;</c>，不再持有的是 <c>not-held</c>。没有变化就不记
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="tenantId">会话的一侧</param>
    /// <param name="userId">用户</param>
    /// <param name="sessionId">会话</param>
    /// <param name="dropped">被动态职责分离挡下的角色与拦下它的违规</param>
    /// <param name="lapsed">不再持有的角色</param>
    private static void LogChanges(InvocationContext context, string tenantId, Guid userId, Guid sessionId, IReadOnlyList<(Guid RoleId, ConstraintViolation Violation)> dropped, IReadOnlyList<Guid> lapsed)
    {
        if (dropped.Count == 0 && lapsed.Count == 0)
        {
            return;
        }

        context.AddAuditLog(new LoginLogEntry(LoginEvent.RoleActivation)
        {
            TenantId = tenantId,
            UserId = userId,
            SessionId = sessionId,
            Detail = string.Join("; ", dropped.Select(static d => $"dsd:{d.Violation.Rule.Code} -{d.RoleId:D}").Concat(lapsed.Select(static r => $"not-held -{r:D}"))),
        });
    }

    /// <summary>
    /// 把文本换成角色 ID
    /// </summary>
    /// <param name="roleIds">角色 ID 的文本</param>
    /// <returns>去重后的角色 ID，不是 ID 的丢掉</returns>
    private static List<Guid> Parse(IEnumerable<string> roleIds)
        => [.. roleIds.Select(static v => Guid.TryParse(v, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct()];

    /// <summary>
    /// 记在会话角色上的原因：调用的操作 ID
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>操作 ID；调用没落在操作上为 <c>internal</c></returns>
    private static string ReasonOf(InvocationContext context)
        => context.FindOperation().TryGetValue(out var operation) ? operation.Id : "internal";

    /// <summary>
    /// 把一个角色记成激活中
    /// </summary>
    /// <param name="existing">会话已有的行，改动的行就在里面</param>
    /// <param name="added">这次新建的行，没有现成行时补进来</param>
    /// <param name="sessionId">会话</param>
    /// <param name="userId">用户</param>
    /// <param name="tenantId">会话的一侧</param>
    /// <param name="roleId">角色</param>
    /// <param name="reason">激活的原因</param>
    /// <param name="now">此刻</param>
    private void Activate(List<SysSessionRole> existing, List<SysSessionRole> added, Guid sessionId, Guid userId, string tenantId, Guid roleId, string reason, DateTimeOffset now)
    {
        var row = Upsert(existing, added, sessionId, userId, tenantId, roleId, now);
        row.Status = SessionRoleStatus.Active;
        row.ActivatedAt = now;
        row.DeactivatedAt = null;
        row.Reason = reason;
    }

    /// <summary>
    /// 找到一个角色的行，没有就新建
    /// </summary>
    /// <remarks>
    /// 先找已有的，再找这次新建的：同一会话同一侧同一角色只能有一行
    /// </remarks>
    /// <param name="existing">会话已有的行</param>
    /// <param name="added">这次新建的行，没有现成行时补进来</param>
    /// <param name="sessionId">会话</param>
    /// <param name="userId">用户</param>
    /// <param name="tenantId">会话的一侧</param>
    /// <param name="roleId">角色</param>
    /// <param name="now">此刻</param>
    /// <returns>这个角色的行，状态由调用方接着写</returns>
    private SysSessionRole Upsert(List<SysSessionRole> existing, List<SysSessionRole> added, Guid sessionId, Guid userId, string tenantId, Guid roleId, DateTimeOffset now)
    {
        if (existing.FirstOrDefault(r => r.RoleId == roleId && string.Equals(r.OwnerTenantId, tenantId, StringComparison.Ordinal)) is { } found)
        {
            return found;
        }

        if (added.FirstOrDefault(r => r.RoleId == roleId) is { } pending)
        {
            return pending;
        }

        var row = new SysSessionRole { Id = ids.NewId(), OwnerTenantId = tenantId, SessionId = sessionId, UserId = userId, RoleId = roleId, ActivatedAt = now };
        added.Add(row);
        return row;
    }

    /// <summary>
    /// 把一行记成停用或到期
    /// </summary>
    /// <param name="row">会话角色的行</param>
    /// <param name="status">停用或到期</param>
    /// <param name="reason">停用或到期的原因</param>
    /// <param name="now">此刻</param>
    private static void Deactivate(SysSessionRole row, SessionRoleStatus status, string reason, DateTimeOffset now)
    {
        row.Status = status;
        row.DeactivatedAt = now;
        row.Reason = reason;
    }

    /// <summary>
    /// 把会话的角色行写回库
    /// </summary>
    /// <remarks>
    /// 已有的行整体写回（状态可能变了），新行一次加入。写入失败直接抛出
    /// </remarks>
    /// <param name="existing">会话已有的行</param>
    /// <param name="added">这次新建的行</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task SaveAsync(IReadOnlyList<SysSessionRole> existing, List<SysSessionRole> added, CancellationToken cancellationToken)
    {
        foreach (var row in existing)
        {
            (await rows.UpdateAsync(row, cancellationToken).ConfigureAwait(false)).ThrowIfFailure();
        }

        if (added.Count > 0)
        {
            foreach (var outcome in await rows.AddRangeAsync(added, cancellationToken).ConfigureAwait(false))
            {
                outcome.ThrowIfFailure();
            }
        }
    }
}
