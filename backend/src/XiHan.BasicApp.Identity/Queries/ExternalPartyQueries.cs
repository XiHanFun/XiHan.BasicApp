// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Operations.ExternalParties;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Queries;

/// <summary>
/// 外部主体的分页查询
/// </summary>
/// <remarks>
/// 只看当前一侧；关键字匹配编码与名称；筛选 <c>status</c>、<c>category</c> 精确匹配；排序 <c>code</c>、<c>createdAt</c>（缺省创建时间倒序）
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
public sealed class ExternalPartyQueries(SqlSugarUnitOfWork unitOfWork)
{
    private const string FieldStatus = "status";

    private const string FieldCategory = "category";

    private const string FieldCode = "code";

    private const string FieldCreatedAt = "createdAt";

    /// <summary>
    /// 分页列出
    /// </summary>
    public async ValueTask<Result<PageResult<ExternalPartyResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = ExternalPartyService.OwnerOf(context);
        var query = (await TenantScopedQuery.ForAsync<SysExternalParty>(unitOfWork.ConnectionFor(typeof(SysExternalParty)), context).ConfigureAwait(false))
            .Where(p => p.OwnerTenantId == owner);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(p => p.Code.Contains(keyword) || p.Name.Contains(keyword));
        }

        foreach (var filter in request.Filters)
        {
            var value = filter.Value;
            switch (filter.Field, filter.Operator)
            {
                case (FieldStatus, "eq") when Enum.TryParse<ExternalPartyStatus>(value, out var status):
                    query = query.Where(p => p.Status == status);
                    break;
                case (FieldCategory, "eq") when !string.IsNullOrWhiteSpace(value):
                    query = query.Where(p => p.Category == value);
                    break;
                default:
                    return Error.Validation(IdentityErrors.QueryUnsupported, IdentityMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }
        }

        if (request.Sorts.Count == 0)
        {
            query = query.OrderBy(p => p.CreatedAt, OrderByType.Desc);
        }

        foreach (var sort in request.Sorts)
        {
            var direction = sort.Descending ? OrderByType.Desc : OrderByType.Asc;
            var sorted = sort.Field switch
            {
                FieldCode => query.OrderBy(p => p.Code, direction),
                FieldCreatedAt => query.OrderBy(p => p.CreatedAt, direction),
                _ => null,
            };
            if (sorted is null)
            {
                return Error.Validation(IdentityErrors.QueryUnsupported, IdentityMessages.SortUnsupported, MessageArguments.Of(("field", sort.Field)));
            }

            query = sorted;
        }

        var total = new RefAsync<int>();
        var rows = await query.ToPageListAsync(request.Page.Index, request.Page.Size, total, context.CancellationToken).ConfigureAwait(false);
        var partyIds = rows.Select(static p => p.Id).ToList();
        var accounts = partyIds.Count == 0
            ? []
            : await unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>()
                .Where(u => u.ExternalPartyId != null && partyIds.Contains(u.ExternalPartyId.Value) && !u.IsDeleted)
                .Select(u => new AccountRow { PartyId = u.ExternalPartyId!.Value, UserId = u.Id, UserName = u.UserName })
                .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var byParty = accounts.GroupBy(static a => a.PartyId).ToDictionary(static g => g.Key, static g => g.ToList());
        return new PageResult<ExternalPartyResponse>([.. rows.Select(p =>
        {
            var members = byParty.GetValueOrDefault(p.Id) ?? [];
            return ExternalPartyResponse.From(p, members.FirstOrDefault(a => a.UserId == p.MasterUserId)?.UserName, members.Count);
        })], total.Value, request.Page);
    }

    /// <summary>
    /// 编码在本侧是否已被占用（软删除的不算）
    /// </summary>
    public async Task<bool> CodeTakenAsync(string owner, string code, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return await (await TenantScopedQuery.ForAsync<SysExternalParty>(unitOfWork.ConnectionFor(typeof(SysExternalParty)), context).ConfigureAwait(false))
            .Where(p => p.OwnerTenantId == owner && p.Code == code)
            .AnyAsync(context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 账号投影
    /// </summary>
    private sealed class AccountRow
    {
        public Guid PartyId { get; set; }

        public Guid UserId { get; set; }

        public string UserName { get; set; } = string.Empty;
    }
}
