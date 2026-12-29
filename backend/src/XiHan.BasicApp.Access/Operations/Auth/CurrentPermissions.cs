// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Infrastructure;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Identity.Domain.Services;
using SecurityPolicies = XiHan.BasicApp.Contracts.Security.Policies;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Access.Operations.Auth;

/// <summary>
/// 取当前主体的权限
/// </summary>
/// <remarks>
/// 操作 <c>auth.permissions</c>，自助操作，只要求已认证
/// 有效权限码、角色、按权限裁剪的菜单树与页面码
/// </remarks>
/// <param name="effective">有效权限解析</param>
/// <param name="evaluator">授予全貌（此刻算数的角色）</param>
/// <param name="roles">角色仓储</param>
/// <param name="menus">菜单仓储</param>
/// <param name="options">安全选项（角色声明名）</param>
/// <param name="pages">已登记的全部页面（已安装但没加载的插件页面不下发）</param>
/// <param name="parties">外部主体目录（外部账号的首页）</param>
/// <param name="categories">外部主体的类别（外部账号的首页）</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Policy = SecurityPolicies.Authenticated)]
public sealed class CurrentPermissions(EffectivePermissions effective, GrantEvaluator evaluator, IRepository<SysRole, Guid> roles, IRepository<SysMenu, Guid> menus, SecurityOptions options, RegisteredPages pages, IExternalPartyDirectory parties, ExternalCategories categories) : IOperation<PermissionsRequest, PermissionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "auth.permissions";

    /// <inheritdoc />
    public async ValueTask<Result<PermissionsResponse>> HandleAsync(PermissionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var security = context.GetSecurity();
        var resolved = await effective.ResolveAsync(security, context.CancellationToken).ConfigureAwait(false);
        if (!resolved.TryGetValue(out var permissions))
        {
            return resolved.Error!;
        }

        // 角色列表与判定同源：令牌声明里此刻仍算数的（指派在有效期内、角色启用）；外部主体退回令牌声明
        var viewed = await evaluator.ViewAsync(security, context.CancellationToken).ConfigureAwait(false);
        if (!viewed.TryGetValue(out var found))
        {
            return viewed.Error!;
        }

        var roleIds = found.TryGetValue(out var view)
            ? view.Roles.Select(static r => r.RoleId).ToList()
            : security.Principal.ClaimValues(options.RoleClaim).Select(static value => Guid.TryParse(value, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct().ToList();
        var summaries = roleIds.Count == 0
            ? []
            : (await roles.FindManyAsync(roleIds, context.CancellationToken).ConfigureAwait(false))
                .OrderBy(static r => r.Order).ThenBy(static r => r.Code, StringComparer.Ordinal)
                .Select(static r => new RoleSummary(r.Id, r.Code, r.Name))
                .ToList();

        // 停用的插件页面节点留着（保留运营的展示调整），只是不下发
        var rows = (await menus.ListAllAsync(EntityQuery.All<SysMenu>(), context.CancellationToken).ConfigureAwait(false))
            .Where(m => m.Kind != MenuKind.Page || !pages.IsHidden(m.Package))
            .ToList();
        var tree = MenuTree.Prune(MenuTree.Build(rows), permissions);
        string? homePath = null;
        if (ExternalAccounts.PartyOf(security).TryGetValue(out var partyId) && await parties.FindAsync(partyId, context.CancellationToken).ConfigureAwait(false) is { } party)
        {
            homePath = await categories.HomePathAsync(party.Category, context.CancellationToken).ConfigureAwait(false);
        }

        return new PermissionsResponse(permissions.Order(StringComparer.Ordinal).ToList(), summaries, tree, MenuTree.Codes(tree), security.Tenant is null, homePath);
    }
}
