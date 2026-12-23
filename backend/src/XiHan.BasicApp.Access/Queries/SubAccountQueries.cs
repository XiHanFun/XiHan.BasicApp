// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Access.Operations.SubAccounts;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Access.Queries;

/// <summary>
/// 子账号的分页查询
/// </summary>
/// <remarks>
/// 只看一个外部主体下除主账号以外的账号；关键字匹配登录名与姓名；筛选 <c>status</c> 的 <c>eq / in</c>；排序 <c>userName / lastLoginAt / createdAt</c>，缺省创建时间倒序
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="permissions">给子账号勾权限（数出此刻能用几个）</param>
public sealed class SubAccountQueries(SqlSugarUnitOfWork unitOfWork, SubAccountPermissionService permissions)
{
    private const string FieldStatus = "status";
    private const string FieldUserName = "userName";
    private const string FieldLastLoginAt = "lastLoginAt";
    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出一个外部主体的子账号
    /// </summary>
    /// <param name="party">外部主体</param>
    /// <param name="grantable">主账号能勾的权限，子账号的权限以它为上限</param>
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页子账号；筛选、排序的字段或取值不支持时为失败</returns>
    public async ValueTask<Result<PageResult<SubAccountListItemResponse>>> ListAsync(ExternalPartyInfo party, IReadOnlyList<PermissionDescriptor> grantable, PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(party);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var partyId = party.Id;
        var masterId = party.MasterUserId;
        var query = (await TenantScopedQuery.ForAsync<SysUser>(unitOfWork.ConnectionFor(typeof(SysUser)), context).ConfigureAwait(false))
            .Where(u => u.ExternalPartyId == partyId && u.Id != masterId);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(u => u.UserName.Contains(keyword) || u.DisplayName.Contains(keyword));
        }

        // 只支持按状态筛，其余报错而不是悄悄忽略
        foreach (var filter in request.Filters)
        {
            if (filter.Field != FieldStatus || filter.Operator is not ("eq" or "in") || FilterEnums.Of<UserStatus>(filter.Value ?? string.Empty) is not { } statuses)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }

            query = query.Where(u => statuses.Contains(u.Status));
        }

        // 没指定排序按创建时间倒序，指定了多个就依次生效
        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(u => u.CreatedAt, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldUserName => query.OrderBy(u => u.UserName, direction),
                FieldLastLoginAt => query.OrderBy(u => u.LastLoginAt, direction),
                FieldCreatedAt => query.OrderBy(u => u.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(AccessErrors.QueryUnsupported, AccessMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToStablePageAsync(request.Page, total, context.CancellationToken).ConfigureAwait(false);
        // 这一页的双因素与白名单一次取齐，不逐行查
        var ids = rows.Select(static u => u.Id).ToList();
        var securities = ids.Count == 0
            ? []
            : (await (await TenantScopedQuery.ForAsync<SysUserSecurity>(unitOfWork.ConnectionFor(typeof(SysUserSecurity)), context).ConfigureAwait(false))
                .Where(s => ids.Contains(s.UserId))
                .Select(s => new SysUserSecurity { UserId = s.UserId, TwoFactorEnabled = s.TwoFactorEnabled, LoginIpAllowList = s.LoginIpAllowList })
                .ToListAsync(context.CancellationToken).ConfigureAwait(false))
                .ToDictionary(static s => s.UserId);
        var items = new List<SubAccountListItemResponse>(rows.Count);
        // 权限数逐个判定：一个主体的子账号不多，授予、规则与指派又都有缓存
        foreach (var user in rows)
        {
            var counted = await permissions.CountAsync(user.Id, party.OwnerTenantId, grantable, context.CancellationToken).ConfigureAwait(false);
            if (!counted.TryGetValue(out var count))
            {
                return counted.Error!;
            }

            items.Add(SubAccountListItemResponse.From(SubAccountResponse.From(user, securities.GetValueOrDefault(user.Id)), count));
        }

        return new PageResult<SubAccountListItemResponse>(items, total.Value, request.Page);
    }
}
