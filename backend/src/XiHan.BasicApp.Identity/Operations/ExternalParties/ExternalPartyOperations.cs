// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Identity.Operations.ExternalParties;

/// <summary>
/// 分页列出外部主体
/// </summary>
/// <remarks>
/// <c>POST /api/external-parties:list</c>。只看当前一侧的主体，带主账号与账号数
/// </remarks>
/// <param name="queries">外部主体查询</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesRead)]
public sealed class ListExternalParties(ExternalPartyQueries queries) : IOperation<PageRequest, PageResult<ExternalPartyResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<ExternalPartyResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 取一个外部主体与它的账号
/// </summary>
/// <remarks>
/// <c>GET /api/external-parties/{id}</c>
/// </remarks>
/// <param name="service">外部主体服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesRead)]
public sealed class GetExternalParty(ExternalPartyService service) : IOperation<GetExternalPartyRequest, ExternalPartyDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.get";

    /// <inheritdoc />
    public async ValueTask<Result<ExternalPartyDetailResponse>> HandleAsync(GetExternalPartyRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 别的一侧的主体当作不存在，下面各个操作都一样
        if (!(await service.FindAsync(request.Id, ExternalPartyService.OwnerOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var party))
        {
            return ExternalPartyService.NotFound(request.Id);
        }

        return await ExternalPartyDetails.BuildAsync(service, party, context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 列出外部主体的类别
/// </summary>
/// <remarks>
/// <c>GET /api/external-parties:categories</c>。平台字典「外部主体类别」的项，按字典里的次序；停用的也列出，主体列表要显示它们的名称，新建与修改时不能再选
/// </remarks>
/// <param name="categories">外部主体的类别</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesRead)]
public sealed class ListExternalCategories(ExternalCategories categories) : IOperation<ListExternalCategoriesRequest, ExternalCategoriesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.categories";

    /// <inheritdoc />
    public async ValueTask<Result<ExternalCategoriesResponse>> HandleAsync(ListExternalCategoriesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var items = (await categories.ListAsync(context.CancellationToken).ConfigureAwait(false))
            .Select(static c => new ExternalCategoryResponse(c.Code, c.Name, ExternalCategories.HomePathOf(c), c.Disabled))
            .ToList();
        return new ExternalCategoriesResponse(items);
    }
}

/// <summary>
/// 新建外部主体
/// </summary>
/// <remarks>
/// <c>POST /api/external-parties</c>。建在当前一侧，编码本侧唯一，类别要在类别字典里且没停用；建好是启用的、还没有账号
/// </remarks>
/// <param name="service">外部主体服务</param>
/// <param name="parties">主体仓储</param>
/// <param name="queries">外部主体查询</param>
/// <param name="ids">主键生成器</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesCreate)]
public sealed class CreateExternalParty(ExternalPartyService service, IRepository<SysExternalParty, Guid> parties, ExternalPartyQueries queries, IIdGenerator<Guid> ids) : IOperation<CreateExternalPartyRequest, ExternalPartyResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.create";

    /// <inheritdoc />
    public async ValueTask<Result<ExternalPartyResponse>> HandleAsync(CreateExternalPartyRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 类别要在字典里且没停用，编码在本侧不能重复（已删除的不算）
        var category = await service.CheckCategoryAsync(request.Category.Trim(), null, context.CancellationToken).ConfigureAwait(false);
        if (category.IsFailure)
        {
            return category.Error!;
        }

        var owner = ExternalPartyService.OwnerOf(context);
        var code = request.Code.Trim();
        if (await queries.CodeTakenAsync(owner, code, context).ConfigureAwait(false))
        {
            return Error.Conflict(IdentityErrors.ExternalPartyCodeTaken, IdentityMessages.ExternalPartyCodeTaken, MessageArguments.Of(("code", code)));
        }

        // 建好即启用、还没有账号；主账号由第一个挂入的账号担任
        var party = new SysExternalParty
        {
            Id = ids.NewId(),
            OwnerTenantId = owner,
            Code = code,
            Name = request.Name.Trim(),
            Category = request.Category.Trim(),
            Status = ExternalPartyStatus.Active,
            Remark = string.IsNullOrWhiteSpace(request.Remark) ? null : request.Remark.Trim(),
        };
        var added = await parties.AddAsync(party, context.CancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : ExternalPartyResponse.From(party, null, 0);
    }
}

/// <summary>
/// 修改外部主体
/// </summary>
/// <remarks>
/// <c>PUT /api/external-parties/{id}</c>。改名称、类别与备注；编码不能改，换类别时新类别要在类别字典里且没停用
/// </remarks>
/// <param name="service">外部主体服务</param>
/// <param name="parties">主体仓储</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesUpdate)]
public sealed class UpdateExternalParty(ExternalPartyService service, IRepository<SysExternalParty, Guid> parties) : IOperation<UpdateExternalPartyRequest, ExternalPartyDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.update";

    /// <inheritdoc />
    public async ValueTask<Result<ExternalPartyDetailResponse>> HandleAsync(UpdateExternalPartyRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (!(await service.FindAsync(request.Id, ExternalPartyService.OwnerOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var party))
        {
            return ExternalPartyService.NotFound(request.Id);
        }

        // 没换类别就不核对：类别后来停用了，主体照常能改别的字段
        var category = await service.CheckCategoryAsync(request.Category.Trim(), party.Category, context.CancellationToken).ConfigureAwait(false);
        if (category.IsFailure)
        {
            return category.Error!;
        }

        party.Name = request.Name.Trim();
        party.Category = request.Category.Trim();
        party.Remark = string.IsNullOrWhiteSpace(request.Remark) ? null : request.Remark.Trim();
        var updated = await parties.UpdateAsync(party, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : await ExternalPartyDetails.BuildAsync(service, party, context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 批量启停外部主体
/// </summary>
/// <remarks>
/// <c>POST /api/external-parties:set-status</c>。停用后它的账号不能登录、续期，已有会话最迟在会话门禁的缓存（<c>SessionCacheSeconds</c>）过期后失效；不在这一侧的逐项不存在
/// </remarks>
/// <param name="service">外部主体服务</param>
/// <param name="parties">主体仓储</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesUpdate)]
public sealed class SetExternalPartyStatus(ExternalPartyService service, IRepository<SysExternalParty, Guid> parties) : IOperation<SetExternalPartyStatusRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(SetExternalPartyStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = ExternalPartyService.OwnerOf(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐个处理、各记各的结果，一个改不了不影响其余
        foreach (var id in request.Ids.Distinct())
        {
            if (!(await service.FindAsync(id, owner, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var party))
            {
                failed.Add(new BatchFailure(id, IdentityErrors.ExternalPartyNotFound, IdentityMessages.ExternalPartyNotFound.L(("id", id))));
                continue;
            }

            // 只改状态，不吊销会话：停用后它的账号由登录守卫与会话门禁拦下，重新启用后还没过期的会话照常能用
            party.Status = request.Status;
            var updated = await parties.UpdateAsync(party, context.CancellationToken).ConfigureAwait(false);
            if (updated.IsFailure)
            {
                failed.Add(BatchFailure.From(id, updated.Error!));
            }
            else
            {
                succeeded.Add(id);
            }
        }

        return new BatchResult(succeeded, failed);
    }
}

/// <summary>
/// 批量删除外部主体
/// </summary>
/// <remarks>
/// <c>DELETE /api/external-parties?ids=</c>。还挂着账号的不能删（先移出账号）；软删除
/// </remarks>
/// <param name="service">外部主体服务</param>
/// <param name="parties">主体仓储</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesDelete)]
public sealed class DeleteExternalParties(ExternalPartyService service, IRepository<SysExternalParty, Guid> parties) : IOperation<DeleteExternalPartiesRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(DeleteExternalPartiesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var owner = ExternalPartyService.OwnerOf(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐个处理、各记各的结果，一个删不了不影响其余
        foreach (var id in request.Ids.Distinct())
        {
            if (!(await service.FindAsync(id, owner, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var party))
            {
                failed.Add(new BatchFailure(id, IdentityErrors.ExternalPartyNotFound, IdentityMessages.ExternalPartyNotFound.L(("id", id))));
                continue;
            }

            // 还挂着账号就不能删，先把账号移出去
            if ((await service.AccountsAsync(party.Id, context.CancellationToken).ConfigureAwait(false)).Count > 0)
            {
                failed.Add(new BatchFailure(id, IdentityErrors.ExternalPartyHasAccounts, IdentityMessages.ExternalPartyHasAccounts.L(("name", party.Name))));
                continue;
            }

            var removed = await parties.RemoveAsync(party, context.CancellationToken).ConfigureAwait(false);
            if (removed.IsFailure)
            {
                failed.Add(BatchFailure.From(id, removed.Error!));
            }
            else
            {
                succeeded.Add(id);
            }
        }

        return new BatchResult(succeeded, failed);
    }
}

/// <summary>
/// 往外部主体挂入账号
/// </summary>
/// <remarks>
/// <c>POST /api/external-parties/{id}:attach-accounts</c>。只能挂本侧注册的、不是系统账号、也没挂在别的主体下的用户（账号先在用户管理里建好）；
/// 主体还没有主账号时第一个挂入的成为主账号。挂入的账号会话被吊销，重新登录后即外部账号
/// </remarks>
/// <param name="service">外部主体服务</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesUpdate)]
public sealed class AttachExternalPartyAccounts(ExternalPartyService service) : IOperation<ExternalPartyAccountsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.attach-accounts";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ExternalPartyAccountsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return (await service.FindAsync(request.Id, ExternalPartyService.OwnerOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var party)
            ? await service.AttachAsync(party, request.UserIds, context.CancellationToken).ConfigureAwait(false)
            : ExternalPartyService.NotFound(request.Id);
    }
}

/// <summary>
/// 从外部主体移出账号
/// </summary>
/// <remarks>
/// <c>POST /api/external-parties/{id}:detach-accounts</c>。移出的账号回到员工，会话被吊销；移出主账号即主体暂时没有主账号
/// </remarks>
/// <param name="service">外部主体服务</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesUpdate)]
public sealed class DetachExternalPartyAccounts(ExternalPartyService service) : IOperation<ExternalPartyAccountsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.detach-accounts";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(ExternalPartyAccountsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return (await service.FindAsync(request.Id, ExternalPartyService.OwnerOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var party)
            ? await service.DetachAsync(party, request.UserIds, context.CancellationToken).ConfigureAwait(false)
            : ExternalPartyService.NotFound(request.Id);
    }
}

/// <summary>
/// 指定外部主体的主账号
/// </summary>
/// <remarks>
/// <c>POST /api/external-parties/{id}:set-master</c>。主账号必须是这个主体下的账号；子账号的权限以主账号此刻持有的为上限
/// </remarks>
/// <param name="service">外部主体服务</param>
/// <param name="parties">主体仓储</param>
[Operation(Id, Expose = Expose.Http, Permission = IdentityPermissions.ExternalPartiesUpdate)]
public sealed class SetExternalPartyMaster(ExternalPartyService service, IRepository<SysExternalParty, Guid> parties) : IOperation<SetExternalPartyMasterRequest, ExternalPartyDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "external-parties.set-master";

    /// <inheritdoc />
    public async ValueTask<Result<ExternalPartyDetailResponse>> HandleAsync(SetExternalPartyMasterRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (!(await service.FindAsync(request.Id, ExternalPartyService.OwnerOf(context), context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var party))
        {
            return ExternalPartyService.NotFound(request.Id);
        }

        // 主账号必须是这个主体下的账号
        if (!(await service.AccountsAsync(party.Id, context.CancellationToken).ConfigureAwait(false)).Any(u => u.Id == request.UserId))
        {
            return Error.Validation(IdentityErrors.ExternalMasterNotMember, IdentityMessages.ExternalMasterNotMember);
        }

        party.MasterUserId = request.UserId;
        var updated = await parties.UpdateAsync(party, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : await ExternalPartyDetails.BuildAsync(service, party, context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 组装主体详情
/// </summary>
internal static class ExternalPartyDetails
{
    /// <summary>
    /// 主体与它的账号，主账号在前
    /// </summary>
    /// <param name="service">外部主体服务</param>
    /// <param name="party">外部主体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>主体详情；账号里主账号排最前，其余按用户名</returns>
    public static async Task<ExternalPartyDetailResponse> BuildAsync(ExternalPartyService service, SysExternalParty party, CancellationToken cancellationToken)
    {
        var accounts = (await service.AccountsAsync(party.Id, cancellationToken).ConfigureAwait(false))
            .OrderByDescending(u => u.Id == party.MasterUserId)
            .ThenBy(static u => u.UserName, StringComparer.Ordinal)
            .Select(u => new ExternalPartyAccountResponse(u.Id, u.UserName, u.DisplayName, u.Status, u.Id == party.MasterUserId))
            .ToList();
        var master = accounts.FirstOrDefault(static a => a.IsMaster);
        return new ExternalPartyDetailResponse(ExternalPartyResponse.From(party, master?.UserName, accounts.Count), accounts);
    }
}
