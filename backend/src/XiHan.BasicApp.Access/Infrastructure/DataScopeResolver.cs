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

    /// <summary>
    /// 算出当前主体的数据范围
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>能看到的用户与部门，连同受限的业务维度</returns>
    private async Task<DataScopeDecision> ComputeAsync(InvocationContext context)
    {
        var security = context.GetSecurity();
        var tenantId = security.Tenant?.Id;
        // 插件主体在租户里缺省什么都看不到，平台批准了「全部」才不受限
        if (tenantId is not null && PluginPrincipal.Is(security.Principal))
        {
            return security.Principal.Id is { } manifestId && plugins.Any(p => p.IsUnrestricted(manifestId)) ? DataScopeDecision.Everything : DataScopeDecision.Nothing;
        }

        // 不是本应用用户的主体没有应用角色与覆盖，不受限
        if (!Guid.TryParse(security.Principal.Id, out var userId))
        {
            return DataScopeDecision.Everything;
        }

        var cancellationToken = context.CancellationToken;
        var owner = tenantId ?? TenantIds.Platform;
        DataScopeDecision basis;
        Dictionary<string, HashSet<string>> restricted;
        // 有用户级覆盖：范围与维度取值都只看覆盖，不看角色
        if (tenantId is not null && (await userScopes.FindAsync(tenantId, userId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var overridden))
        {
            basis = await OverrideAsync(overridden, userId, cancellationToken).ConfigureAwait(false);
            restricted = Restricted(await values.ListManyAsync(owner, DataScopeSubjectKind.User, [userId], cancellationToken).ConfigureAwait(false), 1);
        }
        else
        {
            // 没有覆盖：按令牌里的角色算，只认属于这一侧且启用的
            var roleIds = security.Principal.ClaimValues(options.RoleClaim).Select(static value => Guid.TryParse(value, out var id) ? id : (Guid?)null).OfType<Guid>().Distinct().ToList();
            var found = roleIds.Count == 0
                ? []
                : (await roles.FindManyAsync(roleIds, cancellationToken).ConfigureAwait(false))
                    .Where(r => string.Equals(r.OwnerTenantId, owner, StringComparison.Ordinal) && r.Status == RoleStatus.Active)
                    .ToList();
            // 平台侧的用户与部门不受限，角色只用来算业务维度
            basis = tenantId is null ? DataScopeDecision.Everything : await RolesAsync(found, userId, cancellationToken).ConfigureAwait(false);
            restricted = found.Count == 0
                ? new Dictionary<string, HashSet<string>>(StringComparer.Ordinal)
                : Restricted(await values.ListManyAsync(owner, DataScopeSubjectKind.Role, found.Select(static r => r.Id).ToList(), cancellationToken).ConfigureAwait(false), found.Count);
        }

        // 维度自己按主体再收窄一次：没给范围就跳过，已有取值的取交集，还没受限的直接用它给的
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
    /// <param name="overridden">用户级覆盖</param>
    /// <param name="userId">用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>覆盖换成的用户与部门</returns>
    private async Task<DataScopeDecision> OverrideAsync(UserDataScopeView overridden, Guid userId, CancellationToken cancellationToken)
    {
        if (overridden.Scope.DataScope == DataScope.All)
        {
            return DataScopeDecision.Everything;
        }

        // 自定义部门已随覆盖一起读出来，不用再查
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
    /// <param name="found">生效的应用角色</param>
    /// <param name="userId">用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>各角色的范围并起来的用户与部门</returns>
    private async Task<DataScopeDecision> RolesAsync(List<SysRole> found, Guid userId, CancellationToken cancellationToken)
    {
        if (found.Count == 0 || found.Any(static r => r.DataScope == DataScope.All))
        {
            return DataScopeDecision.Everything;
        }

        // 各角色的部门取并集；本人的部门几个角色共用，只查一次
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
    /// <returns>维度编码 → 允许的键，没受限的维度不在里面</returns>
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
    /// <param name="departments">部门集合，展开出的部门并进来</param>
    /// <param name="scope">数据范围</param>
    /// <param name="custom">读取自定义部门；范围不是自定义部门时不调用</param>
    /// <param name="own">用户本人的部门</param>
    /// <param name="cancellationToken">取消令牌</param>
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
                // 勾了「含子部门」的再展开它们的下级
                var withChildren = rows.Where(static r => r.IncludeChildren).Select(static r => r.DepartmentId).ToList();
                if (withChildren.Count > 0)
                {
                    departments.UnionWith(await DescendantsAsync(withChildren, cancellationToken).ConfigureAwait(false));
                }

                break;
            // 仅本人不带部门（本人总在用户集合里）；全部由调用方先处理，不会走到这里
            case DataScope.SelfOnly:
            case DataScope.All:
            default:
                break;
        }
    }

    /// <summary>
    /// 把部门集合换成能看到的用户
    /// </summary>
    /// <param name="userId">用户，总在结果里</param>
    /// <param name="departments">能看到的部门；为空即只看得到本人</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>受限的数据范围</returns>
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

    /// <summary>
    /// 用户加入的部门
    /// </summary>
    /// <param name="userId">用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>部门 ID</returns>
    private async Task<IReadOnlyList<Guid>> OwnDepartmentsAsync(Guid userId, CancellationToken cancellationToken)
    {
        var rows = await memberships.ListAsync(EntityQuery.All<SysUserDepartment>().Where(new Specification<SysUserDepartment>(m => m.UserId == userId)), cancellationToken).ConfigureAwait(false);
        return rows.Select(static m => m.DepartmentId).Distinct().ToList();
    }

    /// <summary>
    /// 一批部门的全部下级
    /// </summary>
    /// <remarks>
    /// 查部门闭包表，深度大于 0 的才是下级，不含这些部门自己
    /// </remarks>
    /// <param name="ancestors">上级部门</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>下级部门 ID，去重</returns>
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
    /// <param name="resolver">解析器（借它读归属）</param>
    /// <param name="userId">用户</param>
    private sealed class OwnDepartments(DataScopeResolver resolver, Guid userId)
    {
        private IReadOnlyList<Guid>? _departments;

        /// <summary>
        /// 取本人的部门，第一次用到才查库
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>部门 ID</returns>
        public async Task<IReadOnlyList<Guid>> GetAsync(CancellationToken cancellationToken)
            => _departments ??= await resolver.OwnDepartmentsAsync(userId, cancellationToken).ConfigureAwait(false);
    }
}
