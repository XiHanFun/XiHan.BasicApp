// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.Editions;

/// <summary>
/// 修改套餐
/// </summary>
/// <remarks>
/// <c>PUT /api/editions/{id}</c>（平台侧）。改名称、说明、缺省标记、排序、状态、用户数与存储配额、价格、计费周期与免费标记，不动白名单（白名单走 <c>editions.set-permissions</c>）
/// 启停并入这里，整体覆盖。缺省套餐必须启用（<c>TENANCY_CONFLICT_017</c>）：要停用，先把别的启用套餐设为缺省
/// </remarks>
/// <param name="editions">套餐仓储</param>
/// <param name="service">套餐域服务</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.EditionsUpdate)]
public sealed class UpdateEdition(IRepository<SysEdition, Guid> editions, EditionService service) : IOperation<UpdateEditionRequest, EditionDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "editions.update";

    /// <inheritdoc />
    public async ValueTask<Result<EditionDetailResponse>> HandleAsync(UpdateEditionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (TenantService.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        if (!(await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var edition))
        {
            return Error.NotFound(TenancyErrors.EditionNotFound, TenancyMessages.EditionNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 免费的套餐不能标价；缺省套餐要分配给新租户，不能是停用的
        if (request.IsFree && request.Price is > 0)
        {
            return Error.Validation(TenancyErrors.FreeEditionPriced, TenancyMessages.FreeEditionPriced);
        }

        if (request.IsDefault && request.Status != EditionStatus.Active)
        {
            return Error.Conflict(TenancyErrors.EditionDefaultDisabled, TenancyMessages.EditionDefaultDisabled, MessageArguments.Of(("code", edition.Code)));
        }

        // 资料整体覆盖，编码不在请求里、改不了
        edition.Name = request.Name.Trim();
        edition.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        edition.IsDefault = request.IsDefault;
        edition.Status = request.Status;
        edition.Order = request.Order;
        edition.UserLimit = request.UserLimit;
        edition.StorageLimitMb = request.StorageLimitMb;
        edition.Price = request.Price is { } price ? decimal.Round(price, 2) : null;
        edition.BillingPeriodMonths = request.BillingPeriodMonths;
        edition.IsFree = request.IsFree;
        var updated = await editions.UpdateAsync(edition, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 缺省套餐至多一个，清掉别的缺省标记
        if (edition.IsDefault)
        {
            var cleared = await service.ClearOtherDefaultsAsync(edition.Id, context.CancellationToken).ConfigureAwait(false);
            if (cleared.IsFailure)
            {
                return cleared.Error!;
            }
        }

        return await EditionDetailResponse.LoadAsync(service, edition, context.CancellationToken).ConfigureAwait(false);
    }
}
