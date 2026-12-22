// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 角色指派
/// </summary>
/// <remarks>
/// 「给角色指派成员」的规则（同侧、约束规则、权限变更日志、指派缓存失效）集中在这里：
/// <c>roles.assign</c> 与审批通过后的授予（授权申请）都经它，规则只有一份
/// 到期的指派行还留着，再指派即按这次的有效期续上，判定与日志同新成员
/// 同侧指注册在这一侧的用户，或这个租户的外部成员与运维支持成员
/// </remarks>
/// <param name="service">角色域服务</param>
/// <param name="users">这一侧的用户</param>
/// <param name="members">指派仓储</param>
/// <param name="ids">标识生成器</param>
/// <param name="assignments">指派缓存（新成员的判定立即看到）</param>
/// <param name="enforcer">约束规则求值</param>
/// <param name="clock">时钟，判定指派到期没有</param>
public sealed class RoleAssignmentService(RoleService service, SideUsers users, IRepository<SysUserRole, Guid> members, IIdGenerator<Guid> ids, RoleAssignments assignments, ConstraintEnforcer enforcer, TimeProvider clock)
{
    /// <summary>
    /// 给角色指派成员
    /// </summary>
    /// <param name="request">角色与成员、有效期</param>
    /// <param name="context">调用上下文</param>
    /// <param name="approvedBy">批准这次指派的授权申请（审批通过后执行时给出，需审批的约束规则随之放行）</param>
    /// <returns>逐个成员的结果与其中要求审批的成员；角色不存在或有效期不合法时整体失败</returns>
    public async Task<Result<RoleAssignmentResult>> AssignAsync(RoleMembersRequest request, InvocationContext context, Guid? approvedBy = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var window = GrantWindow.Validate(request.EffectiveAt, request.ExpiresAt);
        if (window.IsFailure)
        {
            return window.Error!;
        }

        var owner = SideRows.SideOf(context);
        if (!(await service.FindAsync(request.Id, owner, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var role))
        {
            return Error.NotFound(AccessErrors.RoleNotFound, AccessMessages.RoleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        var roleId = role.Id;
        // 逐个判定要用的先一次取齐：这一侧的用户、已有的指派、当前成员数
        var found = (await users.FindManyWithSupportAsync(request.UserIds, owner, context.CancellationToken).ConfigureAwait(false)).ToDictionary(static u => u.Id);
        var existing = (await members.ListAsync(EntityQuery.All<SysUserRole>().Where(new Specification<SysUserRole>(m => m.RoleId == roleId)), context.CancellationToken).ConfigureAwait(false)).ToDictionary(static m => m.UserId);
        var now = clock.GetUtcNow();
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        var needApproval = new List<ApprovalNeeded>();
        var additions = new List<SysUserRole>();
        var renewals = new List<SysUserRole>();
        var memberCount = await enforcer.MemberCountAsync(owner, roleId, context.CancellationToken).ConfigureAwait(false);
        foreach (var userId in request.UserIds.Distinct())
        {
            if (!found.TryGetValue(userId, out var user))
            {
                failed.Add(new BatchFailure(userId, AccessErrors.MemberNotFound, AccessMessages.MemberNotFound.L(("id", userId))));
                continue;
            }

            // 指派没到期的（含还没到生效时间的）不重复写，也不改它的有效期，直接算成功；到期的等于不是成员，往下按新成员判
            var current = existing.GetValueOrDefault(userId);
            if (current is null || current.ExpiresAt <= now)
            {
                // 按指派之后的样子判：用户多持有这个角色，角色多出这个成员（这批里前面通过的也数上）
                var held = await enforcer.HeldRolesAsync(owner, userId, context.CancellationToken).ConfigureAwait(false);
                held.Add(roleId);
                var violations = new List<ConstraintViolation>(await enforcer.CheckUserRolesAsync(owner, userId, user.UserName, held, [roleId], context).ConfigureAwait(false));
                violations.AddRange(await enforcer.CheckRoleMembersAsync(owner, roleId, memberCount + additions.Count + renewals.Count + 1, context.CancellationToken).ConfigureAwait(false));
                // 被约束规则拦下的记失败；其中要求审批的另外挑出来，由调用方转为授权申请
                if (ConstraintEnforcer.Settle(context, violations, roleId, userId, approvedBy) is { } blocked)
                {
                    failed.Add(BatchFailure.From(userId, blocked));
                    if (blocked.Code == AccessErrors.ConstraintApprovalRequired)
                    {
                        needApproval.Add(new ApprovalNeeded(userId, null, blocked));
                    }

                    continue;
                }

                // 一人在一个角色里只有一行：没有行的新加，到期的在原来那行上换成这次的有效期
                if (current is null)
                {
                    additions.Add(new SysUserRole { Id = ids.NewId(), OwnerTenantId = owner, UserId = userId, RoleId = roleId, EffectiveAt = request.EffectiveAt, ExpiresAt = request.ExpiresAt });
                }
                else
                {
                    current.EffectiveAt = request.EffectiveAt;
                    current.ExpiresAt = request.ExpiresAt;
                    renewals.Add(current);
                }
            }

            succeeded.Add(userId);
        }

        if (additions.Count > 0)
        {
            foreach (var outcome in await members.AddRangeAsync(additions, context.CancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome.Error!;
                }
            }
        }

        if (renewals.Count > 0)
        {
            foreach (var outcome in await members.UpdateRangeAsync(renewals, context.CancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome.Error!;
                }
            }
        }

        // 已经是成员的不算变更；新加入的与到期后续上的每人一条权限变更日志
        foreach (var member in additions.Concat(renewals))
        {
            await assignments.InvalidateAsync(owner, member.UserId, context.CancellationToken).ConfigureAwait(false);
            context.AddAuditLog(new PermissionChangeLogEntry(PermissionChangeType.RoleAssign) { RoleId = roleId, RoleName = role.Name, TargetUserId = member.UserId, TargetUserName = found[member.UserId].UserName });
        }

        return new RoleAssignmentResult(new BatchResult(succeeded, failed), needApproval);
    }
}
