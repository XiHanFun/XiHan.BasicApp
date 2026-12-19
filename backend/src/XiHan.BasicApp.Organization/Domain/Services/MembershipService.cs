// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Organization.Operations.Memberships;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Organization.Domain.Services;

/// <summary>
/// 归属域服务（作用域）
/// </summary>
/// <remarks>
/// 核对用户在这个租户（注册在这里或外部成员）、主部门唯一、把归属行配上用户 / 部门 / 岗位名称（用户在平台库、部门与岗位在租户库，分库时不能联表，按主键批量取）
/// </remarks>
/// <param name="users">用户仓储（平台库）</param>
/// <param name="sideUsers">这一侧的用户（含外部成员）</param>
/// <param name="departments">部门仓储</param>
/// <param name="positions">岗位仓储</param>
/// <param name="memberships">归属仓储</param>
public sealed class MembershipService(
    IRepository<SysUser, Guid> users,
    SideUsers sideUsers,
    IRepository<SysDepartment, Guid> departments,
    IRepository<SysPosition, Guid> positions,
    IRepository<SysUserDepartment, Guid> memberships)
{
    /// <summary>
    /// 查找 <paramref name="tenantId"/> 这个租户的用户
    /// </summary>
    /// <remarks>
    /// 注册在这个租户，或这个租户的外部成员；别的租户或平台的用户视为不存在
    /// </remarks>
    /// <param name="userId">用户 ID</param>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>用户；不存在或不在这个租户为空</returns>
    public Task<Maybe<SysUser>> FindUserInTenantAsync(Guid userId, string tenantId, CancellationToken cancellationToken)
        => sideUsers.FindAsync(userId, tenantId, cancellationToken);

    /// <summary>
    /// 用户在某部门的归属行
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <param name="departmentId">部门主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>归属行；不在这个部门为空</returns>
    public async Task<Maybe<SysUserDepartment>> FindAsync(Guid userId, Guid departmentId, CancellationToken cancellationToken)
    {
        var rows = await memberships.ListAsync(EntityQuery.All<SysUserDepartment>().Where(new Specification<SysUserDepartment>(m => m.UserId == userId && m.DepartmentId == departmentId)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? Maybe.None<SysUserDepartment>() : Maybe.Some(rows[0]);
    }

    /// <summary>
    /// 用户的全部归属行
    /// </summary>
    /// <param name="userId">用户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>归属行，不排序；没有归属为空列表</returns>
    public ValueTask<IReadOnlyList<SysUserDepartment>> OfUserAsync(Guid userId, CancellationToken cancellationToken)
        => memberships.ListAsync(EntityQuery.All<SysUserDepartment>().Where(new Specification<SysUserDepartment>(m => m.UserId == userId)), cancellationToken);

    /// <summary>
    /// 把 <paramref name="primary"/> 设为该用户唯一的主部门：其他归属行的主标记清掉
    /// </summary>
    /// <param name="primary">要设为主部门的归属行；只改它的标记，由调用方写库</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>其他归属行写入失败就返回那个失败</returns>
    public async Task<Result> MakePrimaryAsync(SysUserDepartment primary, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(primary);
        // 一个用户只有一个主部门：先把别的主标记取消并写库
        var others = (await OfUserAsync(primary.UserId, cancellationToken).ConfigureAwait(false)).Where(m => m.Id != primary.Id && m.IsPrimary).ToList();
        foreach (var other in others)
        {
            other.IsPrimary = false;
        }

        if (others.Count > 0)
        {
            foreach (var outcome in await memberships.UpdateRangeAsync(others, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }
        }

        // 这一行可能是还没写入的新行，只改标记，新增还是更新由调用方决定
        primary.IsPrimary = true;
        return Result.Success();
    }

    /// <summary>
    /// 把归属行配上名称
    /// </summary>
    /// <remarks>
    /// 用户、部门或岗位已不存在时名称为空串，不丢行
    /// </remarks>
    /// <param name="rows">归属行</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>与归属行一一对应，顺序不变</returns>
    public async Task<IReadOnlyList<MembershipResponse>> ComposeAsync(IReadOnlyList<SysUserDepartment> rows, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return [];
        }

        // 用户在平台库、部门与岗位在租户库，不能联表：各按主键一批取回，在内存里对上
        var userMap = (await users.FindManyAsync(rows.Select(static m => m.UserId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(static u => u.Id);
        var departmentMap = (await departments.FindManyAsync(rows.Select(static m => m.DepartmentId).Distinct().ToList(), cancellationToken).ConfigureAwait(false)).ToDictionary(static d => d.Id);
        var positionIds = rows.Where(static m => m.PositionId.HasValue).Select(static m => m.PositionId!.Value).Distinct().ToList();
        var positionMap = positionIds.Count == 0
            ? new Dictionary<Guid, SysPosition>()
            : (await positions.FindManyAsync(positionIds, cancellationToken).ConfigureAwait(false)).ToDictionary(static p => p.Id);
        return rows.Select(m =>
        {
            var user = userMap.GetValueOrDefault(m.UserId);
            var position = m.PositionId is { } positionId ? positionMap.GetValueOrDefault(positionId) : null;
            return new MembershipResponse(
                m.Id,
                m.UserId,
                user?.UserName ?? string.Empty,
                user?.DisplayName ?? string.Empty,
                m.DepartmentId,
                departmentMap.GetValueOrDefault(m.DepartmentId)?.Name ?? string.Empty,
                m.PositionId,
                position?.Name,
                m.IsPrimary,
                m.EmployeeNumber,
                m.JobGrade,
                m.HiredAt,
                m.Order,
                m.CreatedAt,
                m.Remark);
        }).ToList();
    }
}
