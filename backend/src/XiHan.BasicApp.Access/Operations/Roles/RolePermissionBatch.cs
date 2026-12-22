// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Operations.Roles;

/// <summary>
/// 角色授予 / 撤销的共同骨架
/// </summary>
/// <remarks>
/// 找角色、逐项校验权限码（在目录里、作用侧相符），授予时再过一道筛选（约束规则），通过的一次交给框架授予存储，逐项结果合并；真正生效的权限码登记一条权限变更日志
/// </remarks>
internal static class RolePermissionBatch
{
    /// <summary>
    /// 执行一批
    /// </summary>
    /// <param name="request">角色与一批权限码</param>
    /// <param name="context">调用上下文</param>
    /// <param name="service">角色域服务</param>
    /// <param name="catalog">权限目录</param>
    /// <param name="change">权限变更日志记成哪种变更</param>
    /// <param name="apply">真正写入的做法：给角色与通过校验的权限码，返回逐项结果</param>
    /// <param name="screen">写入之前再筛一道（约束规则），返回拦下的权限码与原因，不给即不筛</param>
    /// <returns>逐个权限码的结果。角色不在这一侧时整体失败</returns>
    public static async ValueTask<Result<PermissionBatchResult>> RunAsync(
        RolePermissionsRequest request,
        InvocationContext context,
        RoleService service,
        PermissionCatalog catalog,
        PermissionChangeType change,
        Func<SysRole, IReadOnlyList<string>, CancellationToken, ValueTask<IReadOnlyList<PermissionOutcome>>> apply,
        Func<SysRole, IReadOnlyList<string>, CancellationToken, Task<IReadOnlyList<(string Permission, Error Reason)>>>? screen = null)
    {
        var owner = SideRows.SideOf(context);
        if (!(await service.FindAsync(request.Id, owner, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var role))
        {
            return Error.NotFound(AccessErrors.RoleNotFound, AccessMessages.RoleNotFound, MessageArguments.Of(("id", request.Id)));
        }

        var platformSide = TenantIds.IsPlatform(owner);
        var accepted = new List<string>();
        var failed = new List<PermissionFailure>();
        // 逐个校验：要在目录里，且作用侧与角色的一侧相符。不合格的记失败，其余照常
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
            else
            {
                accepted.Add(code);
            }
        }

        // 授予时再过约束规则，被拦下的从待写入里去掉、连同原因记进失败
        if (screen is not null && accepted.Count > 0)
        {
            var blocked = await screen(role, accepted, context.CancellationToken).ConfigureAwait(false);
            failed.AddRange(blocked.Select(static item => PermissionFailure.From(item.Permission, item.Reason)));
            accepted.RemoveAll(code => blocked.Any(item => string.Equals(item.Permission, code, StringComparison.Ordinal)));
        }

        // 剩下的一次交给调用方写入，按逐项结果归到成功或失败
        var succeeded = new List<string>(accepted.Count);
        if (accepted.Count > 0)
        {
            foreach (var outcome in await apply(role, accepted, context.CancellationToken).ConfigureAwait(false))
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
            context.AddAuditLog(new PermissionChangeLogEntry(change) { RoleId = role.Id, RoleName = role.Name, PermissionCodes = succeeded });
        }

        return new PermissionBatchResult(succeeded, failed);
    }
}
