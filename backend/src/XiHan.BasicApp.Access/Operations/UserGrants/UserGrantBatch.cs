// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Access.Operations.Roles;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.UserGrants;

/// <summary>
/// 用户直接授权的共同骨架
/// </summary>
/// <remarks>
/// 用户须在这一侧（注册在这一侧，或这个租户的外部成员），权限码须在目录里且作用侧相符，通过的交给写入委托，逐项结果合并；真正生效的权限码登记一条权限变更日志
/// </remarks>
internal static class UserGrantBatch
{
    /// <summary>
    /// 找到这一侧的用户
    /// </summary>
    /// <param name="users">这一侧的用户</param>
    /// <param name="userId">用户 ID</param>
    /// <param name="owner">所属侧：平台为 <c>platform</c>，否则是租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户。不存在或不在这一侧时失败</returns>
    public static async Task<Result<SysUser>> FindUserAsync(SideUsers users, Guid userId, string owner, CancellationToken cancellationToken)
        => (await users.FindAsync(userId, owner, cancellationToken).ConfigureAwait(false)).TryGetValue(out var user)
            ? user
            : Error.NotFound(AccessErrors.MemberNotFound, AccessMessages.MemberNotFound, MessageArguments.Of(("id", userId)));

    /// <summary>
    /// 执行一批
    /// </summary>
    /// <param name="request">用户与一批权限码</param>
    /// <param name="context">调用上下文</param>
    /// <param name="users">这一侧的用户</param>
    /// <param name="catalog">权限目录</param>
    /// <param name="change">权限变更日志记成哪种变更</param>
    /// <param name="apply">真正写入的做法：给用户、所属侧与通过校验的权限码，返回逐项结果</param>
    /// <param name="screen">写入之前再筛一道（约束规则），返回拦下的权限码与原因，不给即不筛</param>
    /// <returns>逐个权限码的结果。用户不在这一侧时整体失败</returns>
    public static async ValueTask<Result<PermissionBatchResult>> RunAsync(
        UserPermissionsRequest request,
        InvocationContext context,
        SideUsers users,
        PermissionCatalog catalog,
        PermissionChangeType change,
        Func<SysUser, string, IReadOnlyList<string>, CancellationToken, ValueTask<IReadOnlyList<PermissionOutcome>>> apply,
        Func<SysUser, string, IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<(string Permission, Error Reason)>>>? screen = null)
    {
        var owner = SideRows.SideOf(context);
        var found = await FindUserAsync(users, request.UserId, owner, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var user))
        {
            return found.Error!;
        }

        var platformSide = TenantIds.IsPlatform(owner);
        var accepted = new List<string>();
        var failed = new List<PermissionFailure>();
        // 逐个校验：要在目录里，且作用侧与这一侧相符。不合格的记失败，其余照常
        foreach (var code in request.Permissions.Select(static p => p.Trim()).Distinct(StringComparer.Ordinal))
        {
            var descriptor = catalog.Find(code);
            if (descriptor is null)
            {
                failed.Add(new PermissionFailure(code, AccessErrors.PermissionUnknown, AccessMessages.PermissionUnknown.L(("code", code))));
            }
            else if (!PermissionCatalog.AllowsSide(descriptor, platformSide))
            {
                failed.Add(new PermissionFailure(code, AccessErrors.PermissionScopeMismatch, AccessMessages.PermissionScopeMismatch.L(("code", code), ("side", platformSide ? "platform" : "tenant"))));
            }
            // 外部账号只能直授对外开放的权限码，拒绝与撤销不受这一条限制
            else if (change == PermissionChangeType.UserGrant && user.ExternalPartyId is not null && !descriptor.External)
            {
                failed.Add(new PermissionFailure(code, AccessErrors.PermissionNotExternal, AccessMessages.PermissionNotExternal.L(("code", code))));
            }
            else
            {
                accepted.Add(code);
            }
        }

        // 授予时再过约束规则，被拦下的从待写入里去掉、连同原因记进失败
        if (screen is not null && accepted.Count > 0)
        {
            var blocked = await screen(user, owner, accepted, context.CancellationToken).ConfigureAwait(false);
            failed.AddRange(blocked.Select(static item => PermissionFailure.From(item.Permission, item.Reason)));
            accepted.RemoveAll(code => blocked.Any(item => string.Equals(item.Permission, code, StringComparison.Ordinal)));
        }

        // 剩下的一次交给调用方写入，按逐项结果归到成功或失败
        var succeeded = new List<string>(accepted.Count);
        if (accepted.Count > 0)
        {
            foreach (var outcome in await apply(user, owner, accepted, context.CancellationToken).ConfigureAwait(false))
            {
                if (outcome.Outcome.IsSuccess)
                {
                    succeeded.Add(outcome.Grant.Permission);
                }
                else
                {
                    failed.Add(PermissionFailure.From(outcome.Grant.Permission, outcome.Outcome.Error!));
                }
            }
        }

        // 有真正生效的才记一条权限变更日志，只列成功的权限码
        if (succeeded.Count > 0)
        {
            context.AddAuditLog(new PermissionChangeLogEntry(change) { TargetUserId = user.Id, TargetUserName = user.UserName, PermissionCodes = succeeded });
        }

        return new PermissionBatchResult(succeeded, failed);
    }
}
