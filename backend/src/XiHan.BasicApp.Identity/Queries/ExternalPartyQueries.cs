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
    /// <param name="request">分页、关键字、筛选与排序</param>
    /// <param name="context">调用上下文</param>
    /// <returns>一页主体，带主账号与外部账号数；筛选、排序的字段或取值不支持时为失败</returns>
    public async ValueTask<Result<PageResult<ExternalPartyResponse>>> ListAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只看当前一侧的主体，关键字与筛选都只在这里面收窄
        var owner = ExternalPartyService.OwnerOf(context);
        var query = (await TenantScopedQuery.ForAsync<SysExternalParty>(unitOfWork.ConnectionFor(typeof(SysExternalParty)), context).ConfigureAwait(false))
            .Where(p => p.OwnerTenantId == owner);
        if (!string.IsNullOrWhiteSpace(request.Keyword))
        {
            var keyword = request.Keyword.Trim();
            query = query.Where(p => p.Code.Contains(keyword) || p.Name.Contains(keyword));
        }

        // 认不出的字段、运算符或取值直接报错，不悄悄忽略
        foreach (var filter in request.Filters)
        {
            var value = filter.Value;
            switch (filter.Field, filter.Operator)
            {
                case (FieldStatus, "eq") when Enum.TryParse<ExternalPartyStatus>(value, out var status) && Enum.IsDefined(status):
                    query = query.Where(p => p.Status == status);
                    break;
                case (FieldCategory, "eq") when !string.IsNullOrWhiteSpace(value):
                    query = query.Where(p => p.Category == value);
                    break;
                default:
                    return Error.Validation(IdentityErrors.QueryUnsupported, IdentityMessages.FilterUnsupported, MessageArguments.Of(("field", filter.Field), ("operator", filter.Operator)));
            }
        }

        // 没指定排序按创建时间倒序，指定了多个就依次生效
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
        // 按这一页的主体批量取它们的外部账号（已删除的不算），不逐行查
        var partyIds = rows.Select(static p => p.Id).ToList();
        var accounts = partyIds.Count == 0
            ? []
            : await unitOfWork.ConnectionFor(typeof(SysUser)).Queryable<SysUser>()
                .Where(u => u.ExternalPartyId != null && partyIds.Contains(u.ExternalPartyId.Value) && !u.IsDeleted)
                .Select(u => new AccountRow { PartyId = u.ExternalPartyId!.Value, UserId = u.Id, UserName = u.UserName })
                .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        // 按主体分组，数出账号数、找出主账号的登录名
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
    /// <param name="owner">所属侧：平台为 <c>platform</c>，否则是租户 ID</param>
    /// <param name="code">编码</param>
    /// <param name="context">调用上下文</param>
    /// <returns>已被占用为真</returns>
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
        /// <summary>
        /// 所属的外部主体
        /// </summary>
        public Guid PartyId { get; set; }

        /// <summary>
        /// 用户 ID
        /// </summary>
        public Guid UserId { get; set; }

        /// <summary>
        /// 登录名
        /// </summary>
        public string UserName { get; set; } = string.Empty;
    }
}
