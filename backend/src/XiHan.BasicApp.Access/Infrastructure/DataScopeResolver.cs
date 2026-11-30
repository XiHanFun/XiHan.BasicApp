// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;

namespace XiHan.BasicApp.Access.Infrastructure;

/// <summary>
/// <see cref="IDataScopeResolver"/> 的实现（作用域，结果按调用缓存）
/// </summary>
/// <remarks>
/// 用户与部门：平台侧不受限；租户侧先看用户级覆盖（<see cref="SysUserDataScope"/>）——有即完全取代角色的数据范围（不取并集）；
/// 没有覆盖时按令牌 <c>role</c> 声明里能解析成本租户应用角色的角色求并集——任一 <see cref="DataScope.All"/> 即不受限，
/// 否则把「本部门 / 本部门及子部门 / 自定义部门」经归属与闭包表展开成部门集合，再展开成用户集合（总含自己）
/// 没有覆盖、也没有一个声明能解析成应用角色（只有框架级的角色字符串）时不受限：数据范围是应用角色的属性
/// 插件主体（<see cref="PluginPrincipal"/>）在租户侧缺省什么都看不到，平台批准了「全部」的插件不受限（方案 5.6）
/// 业务维度（两侧都有）：有用户级覆盖时取覆盖的取值，否则取生效角色的取值——一个维度只有每个角色都挑了取值才受限，键取并集；
/// 再与维度自己按主体给出的范围（<see cref="IDataScopeDimension.RestrictAsync"/>）取交集
/// </remarks>
/// <param name="roles">角色仓储</param>
/// <param name="scopes">角色数据范围服务</param>
/// <param name="userScopes">用户级数据范围覆盖服务</param>
/// <param name="memberships">归属仓储（租户库）</param>
/// <param name="hierarchy">部门闭包表仓储（租户库）</param>
/// <param name="options">安全配置（角色声明名）</param>
/// <param name="plugins">插件主体的数据范围（插件模块关掉时没有）</param>
/// <param name="values">角色与用户的维度取值</param>
/// <param name="dimensions">登记了的业务维度</param>
public sealed class DataScopeResolver(
    IRepository<SysRole, Guid> roles,
    RoleDataScopeService scopes,
    UserDataScopeService userScopes,
    IRepository<SysUserDepartment, Guid> memberships,
    IRepository<SysDepartmentHierarchy, Guid> hierarchy,
    SecurityOptions options,
    IEnumerable<IPluginDataScopes> plugins,
    DataScopeDimensionValueService values,
    IEnumerable<IDataScopeDimension> dimensions) : IDataScopeResolver
{
    private DataScopeDecision? _cached;

    /// <inheritdoc />
    public async ValueTask<DataScopeDecision> ResolveAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return _cached ??= await ComputeAsync(context).ConfigureAwait(false);
    }

    private async Task<DataScopeDecision> ComputeAsync(InvocationContext context)
    {
        var security = context.GetSecurity();
        var tenantId = security.Tenant?.Id;
        if (tenantId is not null && PluginPrincipal.Is(security.Principal))
        {
            return security.Principal.Id is { } manifestId && plugins.Any(p => p.IsUnrestricted(manifestId)) ? DataScopeDecision.Everything : DataScopeDecision.Nothing;
        }

        if (!Guid.TryParse(security.Principal.Id, out var userId))
        {
            return DataScopeDecision.Everything;
        }

        var cancellationToken = context.CancellationToken;
        var owner = tenantId ?? TenantIds.Platform;
        DataScopeDecision basis;
        Dictionary<string, HashSet<string>> restricted;
        if (tenantId is not null && (await userScopes.FindAsync(tenantId, userId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var overridden))
        {
            basis = await OverrideAsync(overridden, userId, cancellationToken).ConfigureAwait(false);
            restricted = Restricted(await values.ListManyAsync(owner, DataScopeSubjectKind.User, [userId], cancellationToken).ConfigureAwait(false), 1);
        }
        else
        {
            var roleIds = security.Principal.ClaimValues(options.RoleClaim).Select(static value => Guid.TryParse(value, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct().ToList();
            var found = roleIds.Count == 0
                ? []
                : (await roles.FindManyAsync(roleIds, cancellationToken).ConfigureAwait(false))
                    .Where(r => string.Equals(r.OwnerTenantId, owner, StringComparison.Ordinal) && r.Status == RoleStatus.Active)
                    .ToList();
            basis = tenantId is null ? DataScopeDecision.Everything : await RolesAsync(found, userId, cancellationToken).ConfigureAwait(false);
            restricted = found.Count == 0
                ? new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
                : Restricted(await values.ListManyAsync(owner, DataScopeSubjectKind.Role, found.Select(static r => r.Id).ToList(), cancellationToken).ConfigureAwait(false), found.Count);
        }

        foreach (var dimension in dimensions)
        {
            if (!(await dimension.RestrictAsync(context).ConfigureAwait(false)).TryGetValue(out var own))
            {
                continue;
            }

            restricted[dimension.Code] = restricted.TryGetValue(dimension.Code, out var assigned)
                ? assigned.Where(own.Contains).ToHashSet(StringComparer.Ordinal)
                : own.ToHashSet(StringComparer.Ordinal);
        }

        return restricted.Count == 0
            ? basis
            : basis with { Dimensions = restricted.ToDictionary(static kv => kv.Key, static kv => (IReadOnlySet<string>)kv.Value, StringComparer.Ordinal) };
    }

    /// <summary>
    /// 用户级覆盖的用户与部门
    /// </summary>
    private async Task<DataScopeDecision> OverrideAsync(UserDataScopeView overridden, Guid userId, CancellationToken cancellationToken)
    {
        if (overridden.Scope.DataScope == DataScope.All)
        {
            return DataScopeDecision.Everything;
        }

        var departments = new HashSet<Guid>();
        await AddAsync(departments, overridden.Scope.DataScope, () => Task.FromResult(overridden.Departments), new OwnDepartments(this, userId), cancellationToken).ConfigureAwait(false);
        return await DecideAsync(userId, departments, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 生效角色的用户与部门
    /// </summary>
    /// <remarks>
    /// 没有一个应用角色或任一角色为全部即不受限
    /// </remarks>
    private async Task<DataScopeDecision> RolesAsync(List<SysRole> found, Guid userId, CancellationToken cancellationToken)
    {
        if (found.Count == 0 || found.Any(static r => r.DataScope == DataScope.All))
        {
            return DataScopeDecision.Everything;
        }

        var union = new HashSet<Guid>();
        var own = new OwnDepartments(this, userId);
        foreach (var role in found)
        {
            await AddAsync(union, role.DataScope, async () => (await scopes.ListAsync(role.Id, cancellationToken).ConfigureAwait(false)).Select(static r => (r.DepartmentId, r.IncludeChildren)).ToList(), own, cancellationToken).ConfigureAwait(false);
        }

        return await DecideAsync(userId, union, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 受限的业务维度
    /// </summary>
    /// <remarks>
    /// 一个维度只有每个主体都挑了取值才受限，键取并集
    /// </remarks>
    /// <param name="rows">主体的取值行</param>
    /// <param name="subjects">主体个数</param>
    private static Dictionary<string, HashSet<string>> Restricted(IReadOnlyList<SysDataScopeDimensionValue> rows, int subjects)
        => rows.GroupBy(static r => r.Dimension, StringComparer.Ordinal)
            .Where(g => g.Select(static r => r.SubjectId).Distinct().Count() == subjects)
            .ToDictionary(static g => g.Key, static g => g.Select(static r => r.ValueKey).ToHashSet(StringComparer.Ordinal), StringComparer.Ordinal);

    /// <summary>
    /// 把一种数据范围展开成部门并进集合
    /// </summary>
    /// <remarks>
    /// 自定义部门按需读取
    /// </remarks>
    private async Task AddAsync(HashSet<Guid> departments, DataScope scope, Func<Task<IReadOnlyList<(Guid DepartmentId, bool IncludeChildren)>>> custom, OwnDepartments own, CancellationToken cancellationToken)
    {
        switch (scope)
        {
            case DataScope.DepartmentOnly:
                departments.UnionWith(await own.GetAsync(cancellationToken).ConfigureAwait(false));
                break;
            case DataScope.DepartmentAndChildren:
                var mine = await own.GetAsync(cancellationToken).ConfigureAwait(false);
                departments.UnionWith(mine);
                departments.UnionWith(await DescendantsAsync(mine, cancellationToken).ConfigureAwait(false));
                break;
            case DataScope.Custom:
                var rows = await custom().ConfigureAwait(false);
                departments.UnionWith(rows.Select(static r => r.DepartmentId));
                var withChildren = rows.Where(static r => r.IncludeChildren).Select(static r => r.DepartmentId).ToList();
                if (withChildren.Count > 0)
                {
                    departments.UnionWith(await DescendantsAsync(withChildren, cancellationToken).ConfigureAwait(false));
                }

                break;
            case DataScope.SelfOnly:
            case DataScope.All:
            default:
                break;
        }
    }

    private async Task<DataScopeDecision> DecideAsync(Guid userId, HashSet<Guid> departments, CancellationToken cancellationToken)
    {
        var users = new HashSet<Guid> { userId };
        if (departments.Count > 0)
        {
            // 部门里的人可能远超一次查询的上限：逐页读完，少读的人就看不到
            var list = departments.ToList();
            var members = await memberships.ListAllAsync(new Specification<SysUserDepartment>(m => list.Contains(m.DepartmentId)), cancellationToken).ConfigureAwait(false);
            users.UnionWith(members.Select(static m => m.UserId));
        }

        return new DataScopeDecision(false, users, departments);
    }

    private async Task<IReadOnlyList<Guid>> OwnDepartmentsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await memberships.ListAsync(EntityQuery.All<SysUserDepartment>().Where(new Specification<SysUserDepartment>(m => m.UserId == userId)), cancellationToken).ConfigureAwait(false);
        return rows.Select(static m => m.DepartmentId).Distinct().ToList();
    }

    private async Task<IReadOnlyList<Guid>> DescendantsAsync(IReadOnlyList<Guid> ancestors, CancellationToken cancellationToken)
    {
        if (ancestors.Count == 0)
        {
            return [];
        }

        var list = ancestors.ToList();
        var rows = await hierarchy.ListAllAsync(new Specification<SysDepartmentHierarchy>(h => list.Contains(h.AncestorId) && h.Depth > 0), cancellationToken).ConfigureAwait(false);
        return rows.Select(static h => h.DescendantId).Distinct().ToList();
    }

    /// <summary>
    /// 用户本人的部门：多个角色共用、只读一次
    /// </summary>
    private sealed class OwnDepartments(DataScopeResolver resolver, Guid userId)
    {
        private IReadOnlyList<Guid>? _departments;

        public async Task<IReadOnlyList<Guid>> GetAsync(CancellationToken cancellationToken)
            => _departments ??= await resolver.OwnDepartmentsAsync(userId, cancellationToken).ConfigureAwait(false);
    }
}
