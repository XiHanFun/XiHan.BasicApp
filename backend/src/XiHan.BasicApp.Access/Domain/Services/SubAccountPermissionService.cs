// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Access.Operations.UserGrants;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Access.Domain.Services;

/// <summary>
/// 一个子账号在主账号能勾的范围里的权限
/// </summary>
/// <remarks>
/// 三份互不重叠：禁止的优先，其次是角色与委托带来的，剩下的才是可以改的
/// </remarks>
/// <param name="Granted">直接勾给它的</param>
/// <param name="Inherited">角色与委托带来的</param>
/// <param name="Denied">管理员明确禁止的</param>
public sealed record SubAccountPermissionView(IReadOnlyList<string> Granted, IReadOnlyList<string> Inherited, IReadOnlyList<string> Denied);

/// <summary>
/// 主账号给子账号勾权限
/// </summary>
/// <remarks>
/// 勾的权限直接授给账号，不挂角色：挂主账号的角色，以后加进角色的权限会自动落到子账号上
/// 管理员的设置优先：角色与委托带来的、管理员明确禁止的，这里都不动
/// </remarks>
/// <param name="effective">有效权限（主账号能勾的范围）</param>
/// <param name="evaluator">授予全貌</param>
/// <param name="catalog">权限目录</param>
/// <param name="userGrants">直授</param>
/// <param name="grants">用户直接授予</param>
/// <param name="rules">授予规则</param>
/// <param name="clock">时间源</param>
public sealed class SubAccountPermissionService(EffectivePermissions effective, GrantEvaluator evaluator, PermissionCatalog catalog, UserGrantService userGrants, Infrastructure.UserGrants grants, PermissionRuleWriter rules, TimeProvider clock)
{
    /// <summary>
    /// 提示里最多列出几个权限
    /// </summary>
    private const int MaxListed = 5;

    /// <summary>
    /// 主账号能勾给子账号的权限
    /// </summary>
    /// <remarks>
    /// 主账号此刻自己持有的，去掉管理子账号的那几个。别人委托给主账号的不算：委托不再往下传，勾了也不生效
    /// </remarks>
    /// <param name="party">主账号的外部主体</param>
    /// <param name="context">调用上下文（主账号）</param>
    /// <returns>权限，按权限码排序；授予存储读不到时是它的失败</returns>
    public async Task<Result<IReadOnlyList<PermissionDescriptor>>> GrantableAsync(ExternalPartyInfo party, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(context);
        // 当前会话真正能用的，已经过了对外开放、套餐与会话角色几道收窄
        var resolved = await effective.ResolveAsync(context.GetSecurity(), context.CancellationToken).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var held))
        {
            return resolved.Error!;
        }

        // 再与主账号自己持有的求交，判定子账号时用的就是这一份
        var viewed = await evaluator.ViewOfAsync(party.OwnerTenantId, party.MasterUserId.GetValueOrDefault(), clock.GetUtcNow(), context.CancellationToken).ConfigureAwait(false);
        if (!viewed.TryGetValue(out var view))
        {
            return viewed.Error!;
        }

        var own = view.WithoutDelegations();
        return catalog.All.Where(p => held.Contains(p.Code) && !SubAccountLimits.Covers(p.Code) && own.Allows(p.Code)).ToList();
    }

    /// <summary>
    /// 子账号此刻真正能用几个权限
    /// </summary>
    /// <param name="userId">子账号</param>
    /// <param name="owner">所属侧</param>
    /// <param name="grantable">主账号能勾的权限（<see cref="GrantableAsync"/>），子账号的权限以它为上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>权限数；授予存储读不到时是它的失败</returns>
    public async Task<Result<int>> CountAsync(Guid userId, string owner, IReadOnlyList<PermissionDescriptor> grantable, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(grantable);
        var viewed = await evaluator.ViewOfAsync(owner, userId, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        return viewed.Map(view => grantable.Count(p => view.Allows(p.Code)));
    }

    /// <summary>
    /// 子账号在能勾的范围里的权限
    /// </summary>
    /// <param name="userId">子账号</param>
    /// <param name="owner">所属侧</param>
    /// <param name="grantable">主账号能勾的权限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可改的、角色带来的与禁止的三份；授予存储读不到时是它的失败</returns>
    public async Task<Result<SubAccountPermissionView>> ViewAsync(Guid userId, string owner, IReadOnlyList<PermissionDescriptor> grantable, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(grantable);
        var read = await StateAsync(userId, owner, cancellationToken).ConfigureAwait(false);
        if (!read.TryGetValue(out var state))
        {
            return read.Error!;
        }

        var codes = grantable.Select(static p => p.Code).ToList();
        return new SubAccountPermissionView(
            codes.Where(c => !state.IsLocked(c) && state.IsGranted(c)).ToList(),
            codes.Where(c => !state.IsDenied(c) && state.IsInherited(c)).ToList(),
            codes.Where(state.IsDenied).ToList());
    }

    /// <summary>
    /// 给刚建的子账号授予勾选的权限
    /// </summary>
    /// <param name="user">刚建的子账号，还没有任何授予</param>
    /// <param name="permissions">勾选的权限码</param>
    /// <param name="grantable">主账号能勾的权限</param>
    /// <param name="context">调用上下文</param>
    /// <returns>勾了范围外的，或有一个没能授予，即失败</returns>
    public async Task<Result> GrantInitialAsync(SysUser user, IReadOnlyList<string> permissions, IReadOnlyList<PermissionDescriptor> grantable, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(context);
        var wanted = Normalize(permissions);
        var allowed = EnsureGrantable(wanted, grantable, static _ => false, context);
        return allowed.IsFailure ? allowed : await GrantAsync(user.Id, wanted, context).ConfigureAwait(false);
    }

    /// <summary>
    /// 把子账号的权限改成勾选的样子
    /// </summary>
    /// <remarks>
    /// 新勾的授予、去掉的撤销，没变的不写，管理员设过的有效期与条件因此保留
    /// 主账号已经没有的权限不会出现在勾选里，随这次保存一起撤销，免得以后主账号重新得到它时子账号悄悄恢复
    /// </remarks>
    /// <param name="user">子账号</param>
    /// <param name="permissions">勾选的权限码</param>
    /// <param name="grantable">主账号能勾的权限</param>
    /// <param name="context">调用上下文</param>
    /// <returns>勾了不能给的，或有一个没能授予或撤销，即失败</returns>
    public async Task<Result> SaveAsync(SysUser user, IReadOnlyList<string> permissions, IReadOnlyList<PermissionDescriptor> grantable, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(context);
        var owner = SideRows.SideOf(context);
        var read = await StateAsync(user.Id, owner, context.CancellationToken).ConfigureAwait(false);
        if (!read.TryGetValue(out var state))
        {
            return read.Error!;
        }

        var wanted = Normalize(permissions);
        var allowed = EnsureGrantable(wanted, grantable, state.IsDenied, context);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        // 先撤后授：互斥规则按撤完之后的样子判，把一个换成另一个才不会被拦
        // 目录里已经没有的码（如卸载了的插件）本来就不起作用，留给管理员清理
        var platformSide = context.GetSecurity().Tenant is null;
        var removals = state.Direct.Where(c => !wanted.Contains(c) && !state.IsLocked(c) && catalog.Find(c) is { } known && PermissionCatalog.AllowsSide(known, platformSide)).ToList();
        if (removals.Count > 0)
        {
            var revoked = await userGrants.RevokeAsync(new UserPermissionsRequest(user.Id, removals), context).ConfigureAwait(false);
            if (!revoked.TryGetValue(out var batch))
            {
                return revoked.Error!;
            }

            if (batch.Failed.Count > 0)
            {
                return Rejected(batch.Failed[0], context);
            }
        }

        // 角色与委托已经给了的不用再授
        return await GrantAsync(user.Id, wanted.Where(c => !state.IsInherited(c) && !state.IsGranted(c)).ToList(), context).ConfigureAwait(false);
    }

    /// <summary>
    /// 直接授予一批权限，有一个不成就整体失败
    /// </summary>
    /// <remarks>
    /// 被约束规则拦下与要求审批的都算不成：子账号的权限不走审批，写了一半的随调用的事务回滚
    /// </remarks>
    /// <param name="userId">子账号</param>
    /// <param name="permissions">权限码；为空集即什么都不做</param>
    /// <param name="context">调用上下文</param>
    /// <returns>全部授予成功为成功，否则说明是哪一个权限</returns>
    private async Task<Result> GrantAsync(Guid userId, List<string> permissions, InvocationContext context)
    {
        if (permissions.Count == 0)
        {
            return Result.Success();
        }

        var granted = await userGrants.GrantAsync(new UserPermissionsRequest(userId, permissions), context).ConfigureAwait(false);
        if (!granted.TryGetValue(out var result))
        {
            return granted.Error!;
        }

        return result.Batch.Failed.Count > 0 ? Rejected(result.Batch.Failed[0], context) : Result.Success();
    }

    /// <summary>
    /// 读子账号现在的授予、规则与全貌
    /// </summary>
    /// <param name="userId">子账号</param>
    /// <param name="owner">所属侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>现状；授予存储读不到时是它的失败</returns>
    private async Task<Result<SubAccountState>> StateAsync(Guid userId, string owner, CancellationToken cancellationToken)
    {
        var listed = await grants.ListAsync(userId, owner, cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var direct))
        {
            return listed.Error!;
        }

        var now = clock.GetUtcNow();
        var viewed = await evaluator.ViewOfAsync(owner, userId, now, cancellationToken).ConfigureAwait(false);
        if (!viewed.TryGetValue(out var view))
        {
            return viewed.Error!;
        }

        // 过期的授予等于没有，主账号可以重新勾上；过期的禁止同样不再算数，还没生效的禁止照样算
        var ruleRows = await rules.ListAsync(owner, GrantSubjectKind.User, userId, cancellationToken).ConfigureAwait(false);
        var expired = ruleRows.Where(r => r.Action == PermissionAction.Grant && r.ExpiresAt <= now).Select(static r => r.Permission).ToHashSet(StringComparer.Ordinal);
        var denied = ruleRows.Where(r => r.Action == PermissionAction.Deny && !(r.ExpiresAt <= now)).Select(static r => r.Permission).ToHashSet(StringComparer.Ordinal);
        return new SubAccountState(direct, expired, denied, view);
    }

    /// <summary>
    /// 核对勾选的都给得了
    /// </summary>
    /// <param name="wanted">勾选的权限码</param>
    /// <param name="grantable">主账号能勾的权限</param>
    /// <param name="denied">管理员对这个子账号是否明确禁止</param>
    /// <param name="context">调用上下文（名称取调用方的区域）</param>
    /// <returns>有给不了的为 <c>ACCESS_VALIDATION_066</c>，列出前几个的名称</returns>
    private Result EnsureGrantable(List<string> wanted, IReadOnlyList<PermissionDescriptor> grantable, Func<string, bool> denied, InvocationContext context)
    {
        var allowed = grantable.Select(static p => p.Code).ToHashSet(StringComparer.Ordinal);
        var rejected = wanted.Where(c => !allowed.Contains(c) || denied(c)).ToList();
        if (rejected.Count == 0)
        {
            return Result.Success();
        }

        var listed = string.Join(", ", rejected.Take(MaxListed).Select(c => NameOf(c, context))) + (rejected.Count > MaxListed ? ", …" : string.Empty);
        return Error.Validation(AccessErrors.SubAccountPermissionNotGrantable, AccessMessages.SubAccountPermissionNotGrantable, MessageArguments.Of(("permissions", listed)));
    }

    /// <summary>
    /// 把直授里失败的一项换成整个保存的失败
    /// </summary>
    /// <param name="failure">失败的一项</param>
    /// <param name="context">调用上下文（名称取调用方的区域）</param>
    /// <returns>说明是哪个权限、为什么</returns>
    private Error Rejected(PermissionFailure failure, InvocationContext context)
        => Error.Conflict(AccessErrors.SubAccountPermissionRejected, AccessMessages.SubAccountPermissionRejected, MessageArguments.Of(("permission", NameOf(failure.Permission, context)), ("reason", failure.Message)));

    /// <summary>
    /// 权限在提示里的名称
    /// </summary>
    /// <param name="code">权限码</param>
    /// <param name="context">调用上下文</param>
    /// <returns>调用方区域的显示名；目录里没有即权限码本身</returns>
    private string NameOf(string code, InvocationContext context) => catalog.Find(code) is { } permission ? PermissionTexts.NameOf(permission, context) : code;

    /// <summary>
    /// 去掉勾选里的首尾空白与重复
    /// </summary>
    /// <param name="permissions">勾选的权限码</param>
    /// <returns>规整后的权限码</returns>
    private static List<string> Normalize(IReadOnlyList<string> permissions)
    {
        ArgumentNullException.ThrowIfNull(permissions);
        return permissions.Select(static p => p.Trim()).Distinct(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// 子账号现在的授予、规则与全貌
    /// </summary>
    /// <param name="Direct">直接授予的权限码，过期的也在里面</param>
    /// <param name="Expired">其中已过期的</param>
    /// <param name="Denied">管理员明确禁止且没过期的权限码（可含 <c>*</c>）</param>
    /// <param name="View">授予全貌</param>
    private sealed record SubAccountState(IReadOnlyList<string> Direct, IReadOnlySet<string> Expired, IReadOnlySet<string> Denied, GrantView View)
    {
        /// <summary>
        /// 管理员有没有明确禁止
        /// </summary>
        /// <param name="code">权限码</param>
        /// <returns>同码或 <c>*</c> 上有禁止为真</returns>
        public bool IsDenied(string code) => Denied.Contains(code) || Denied.Contains(PermissionGrant.All);

        /// <summary>
        /// 是不是角色或委托带来的
        /// </summary>
        /// <param name="code">权限码</param>
        /// <returns>角色或委托给出为真</returns>
        public bool IsInherited(string code) => View.Inherits(code);

        /// <summary>
        /// 主账号动不动得了
        /// </summary>
        /// <param name="code">权限码</param>
        /// <returns>禁止的、角色与委托带来的都不能动，为真</returns>
        public bool IsLocked(string code) => IsDenied(code) || IsInherited(code);

        /// <summary>
        /// 有没有直接授予
        /// </summary>
        /// <param name="code">权限码</param>
        /// <returns>有且没过期为真</returns>
        public bool IsGranted(string code) => Direct.Contains(code) && !Expired.Contains(code);
    }
}
