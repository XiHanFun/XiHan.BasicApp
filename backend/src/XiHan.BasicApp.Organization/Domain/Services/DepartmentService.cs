// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Organization.Domain.Services;

/// <summary>
/// 部门域服务（作用域）
/// </summary>
/// <remarks>
/// 编码唯一、闭包表维护（挂载、移动、摘除）、子孙与使用情况查询。仓储按当前租户严格过滤，所以这里不再带租户条件
/// </remarks>
/// <param name="departments">部门仓储</param>
/// <param name="hierarchy">闭包表仓储</param>
/// <param name="memberships">归属仓储</param>
/// <param name="ids">标识生成器</param>
public sealed class DepartmentService(
    IRepository<SysDepartment, Guid> departments,
    IRepository<SysDepartmentHierarchy, Guid> hierarchy,
    IRepository<SysUserDepartment, Guid> memberships,
    IIdGenerator<Guid> ids)
{
    /// <summary>
    /// 按主键找部门（当前租户）
    /// </summary>
    /// <param name="id">部门主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>部门；不存在或不在当前租户为空</returns>
    public ValueTask<Maybe<SysDepartment>> FindAsync(Guid id, CancellationToken cancellationToken) => departments.FindAsync(id, cancellationToken);

    /// <summary>
    /// 编码在当前租户内是否已被占用
    /// </summary>
    /// <param name="code">部门编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已被占用为真</returns>
    public async Task<bool> IsCodeTakenAsync(string code, CancellationToken cancellationToken)
        => await departments.CountAsync(EntityQuery.All<SysDepartment>().Where(new Specification<SysDepartment>(d => d.Code == code)), cancellationToken).ConfigureAwait(false) > 0;

    /// <summary>
    /// 挂载到树：写自身（深度 0）与上级的全部祖先（深度 +1）的闭包行
    /// </summary>
    /// <param name="department">刚写入的部门，按它的上级挂载</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一行写入失败就返回那个失败</returns>
    public async Task<Result> AttachAsync(SysDepartment department, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(department);
        // 到自己的一行（深度 0）：按祖先取下级时部门自身也算在内
        var rows = new List<SysDepartmentHierarchy> { new() { Id = ids.NewId(), AncestorId = department.Id, DescendantId = department.Id, Depth = 0 } };
        // 有上级：上级与上级的每个祖先都是它的祖先，各远一层
        if (department.ParentId is { } parentId)
        {
            foreach (var ancestor in await AncestorRowsAsync(parentId, cancellationToken).ConfigureAwait(false))
            {
                rows.Add(new SysDepartmentHierarchy { Id = ids.NewId(), AncestorId = ancestor.AncestorId, DescendantId = department.Id, Depth = ancestor.Depth + 1 });
            }
        }

        return Collect(await hierarchy.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 把部门移动到新上级
    /// </summary>
    /// <remarks>
    /// 拒绝移到自己或子孙之下；摘掉子树与树外祖先的闭包行，再按新上级的祖先重算整棵子树
    /// </remarks>
    /// <param name="department">要移动的部门，成功后上级已改成新的</param>
    /// <param name="newParentId">新上级；为空即移到顶层</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>移到自己或子孙之下是 <c>ORGANIZATION_VALIDATION_002</c>，哪一步写入失败就返回那个失败</returns>
    public async Task<Result> MoveAsync(SysDepartment department, Guid? newParentId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(department);
        // 以它为祖先的闭包行就是整棵子树，含它自己
        var departmentId = department.Id;
        var subtree = await hierarchy.ListAsync(EntityQuery.All<SysDepartmentHierarchy>().Where(new Specification<SysDepartmentHierarchy>(h => h.AncestorId == departmentId)), cancellationToken).ConfigureAwait(false);
        var subtreeIds = subtree.Select(static h => h.DescendantId).ToHashSet();
        // 新上级在子树里，移过去就成环了
        if (newParentId is { } target && subtreeIds.Contains(target))
        {
            return Error.Validation(OrganizationErrors.CyclicMove, OrganizationMessages.CyclicMove, MessageArguments.Of(("id", departmentId), ("name", department.Name)));
        }

        // 子树里的部门通向树外祖先的闭包行作废；子树内部的上下级没变，留着
        var subtreeList = subtreeIds.ToList();
        var stale = (await hierarchy.ListAsync(EntityQuery.All<SysDepartmentHierarchy>().Where(new Specification<SysDepartmentHierarchy>(h => subtreeList.Contains(h.DescendantId))), cancellationToken).ConfigureAwait(false))
            .Where(h => !subtreeIds.Contains(h.AncestorId))
            .ToList();
        if (stale.Count > 0)
        {
            var removed = Collect(await hierarchy.RemoveRangeAsync(stale, cancellationToken).ConfigureAwait(false));
            if (removed.IsFailure)
            {
                return removed;
            }
        }

        // 子树的每个部门都接到新上级的祖先链上；移到顶层就没有祖先要接
        if (newParentId is { } parentId)
        {
            var ancestors = await AncestorRowsAsync(parentId, cancellationToken).ConfigureAwait(false);
            var rows = new List<SysDepartmentHierarchy>();
            foreach (var node in subtree)
            {
                foreach (var ancestor in ancestors)
                {
                    rows.Add(new SysDepartmentHierarchy { Id = ids.NewId(), AncestorId = ancestor.AncestorId, DescendantId = node.DescendantId, Depth = ancestor.Depth + 1 + node.Depth });
                }
            }

            if (rows.Count > 0)
            {
                var added = Collect(await hierarchy.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false));
                if (added.IsFailure)
                {
                    return added;
                }
            }
        }

        // 闭包行改完再改上级，两者要保持一致
        department.ParentId = newParentId;
        return await departments.UpdateAsync(department, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 摘除部门
    /// </summary>
    /// <remarks>
    /// 软删部门并硬删它作为祖先或子孙的全部闭包行（调用前已确认没有子部门与成员）
    /// </remarks>
    /// <param name="department">要摘除的部门</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一步写入失败就返回那个失败</returns>
    public async Task<Result> DetachAsync(SysDepartment department, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(department);
        var departmentId = department.Id;
        // 先摘掉它的全部闭包行，再删部门本身
        var rows = await hierarchy.ListAsync(EntityQuery.All<SysDepartmentHierarchy>().Where(new Specification<SysDepartmentHierarchy>(h => h.AncestorId == departmentId || h.DescendantId == departmentId)), cancellationToken).ConfigureAwait(false);
        if (rows.Count > 0)
        {
            var removed = Collect(await hierarchy.RemoveRangeAsync(rows, cancellationToken).ConfigureAwait(false));
            if (removed.IsFailure)
            {
                return removed;
            }
        }

        return await departments.RemoveAsync(department, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 直接子部门数
    /// </summary>
    /// <param name="departmentId">部门主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>直接子部门的个数，不含更下级的</returns>
    public ValueTask<long> ChildCountAsync(Guid departmentId, CancellationToken cancellationToken)
        => hierarchy.CountAsync(EntityQuery.All<SysDepartmentHierarchy>().Where(new Specification<SysDepartmentHierarchy>(h => h.AncestorId == departmentId && h.Depth == 1)), cancellationToken);

    /// <summary>
    /// 成员数
    /// </summary>
    /// <param name="departmentId">部门主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>归属行数，不含下级部门的</returns>
    public ValueTask<long> MemberCountAsync(Guid departmentId, CancellationToken cancellationToken)
        => memberships.CountAsync(EntityQuery.All<SysUserDepartment>().Where(new Specification<SysUserDepartment>(m => m.DepartmentId == departmentId)), cancellationToken);

    /// <summary>
    /// 祖先链（不含自己），由近到远
    /// </summary>
    /// <param name="departmentId">部门主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>从直接上级到顶层；顶层部门为空列表</returns>
    public async Task<IReadOnlyList<SysDepartment>> AncestorsAsync(Guid departmentId, CancellationToken cancellationToken)
    {
        // 深度就是远近：去掉自己（深度 0），从直接上级排起
        var rows = (await AncestorRowsAsync(departmentId, cancellationToken).ConfigureAwait(false)).Where(static h => h.Depth > 0).OrderBy(static h => h.Depth).ToList();
        if (rows.Count == 0)
        {
            return [];
        }

        // 部门一批取回，再按远近对回去，取不到的跳过
        var found = (await departments.FindManyAsync(rows.Select(static h => h.AncestorId).ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(static d => d.Id);
        return rows.Select(h => found.GetValueOrDefault(h.AncestorId)).Where(static d => d is not null).Select(static d => d!).ToList();
    }

    /// <summary>
    /// 部门到它每个祖先的闭包行
    /// </summary>
    /// <remarks>
    /// 含到自己的一行（深度 0）
    /// </remarks>
    /// <param name="departmentId">部门主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>闭包行，不排序</returns>
    private ValueTask<IReadOnlyList<SysDepartmentHierarchy>> AncestorRowsAsync(Guid departmentId, CancellationToken cancellationToken)
        => hierarchy.ListAsync(EntityQuery.All<SysDepartmentHierarchy>().Where(new Specification<SysDepartmentHierarchy>(h => h.DescendantId == departmentId)), cancellationToken);

    /// <summary>
    /// 把逐行的写入结果并成一个
    /// </summary>
    /// <param name="outcomes">逐行的写入结果</param>
    /// <returns>第一个失败；都成功即成功</returns>
    private static Result Collect(IReadOnlyList<Result> outcomes)
    {
        foreach (var outcome in outcomes)
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return Result.Success();
    }
}
