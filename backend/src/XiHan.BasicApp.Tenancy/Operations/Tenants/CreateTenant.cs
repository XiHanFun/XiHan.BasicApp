// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.Tenants;

/// <summary>
/// 开通租户
/// </summary>
/// <remarks>
/// <c>POST /api/tenants</c>。写 <see cref="SysTenant"/> 并在同一工作单元里登记框架租户目录（启用）。<c>platform</c> 是保留 ID
/// 套餐不指定即用缺省套餐（没有缺省即 <c>TENANCY_VALIDATION_003</c>），指定的不存在即 <c>TENANCY_NOTFOUND_004</c>，已停用即 <c>TENANCY_CONFLICT_016</c>；自定义域名已被别的租户绑定即 <c>TENANCY_CONFLICT_018</c>
/// </remarks>
/// <param name="tenants">租户仓储</param>
/// <param name="service">租户域服务</param>
/// <param name="editions">套餐域服务</param>
/// <param name="domains">自定义域名</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时间源（事件的发生时间）</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantsCreate)]
public sealed class CreateTenant(IRepository<SysTenant, Guid> tenants, TenantService service, EditionService editions, TenantDomains domains, IIdGenerator<Guid> ids, TimeProvider clock) : IOperation<CreateTenantRequest, TenantResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenants.create";

    /// <inheritdoc />
    public async ValueTask<Result<TenantResponse>> HandleAsync(CreateTenantRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (TenantService.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        var tenantId = request.TenantId.Trim();
        // platform 留给平台一侧，别的租户正在用的 ID 也不能重复
        if (string.Equals(tenantId, TenantIds.Platform, StringComparison.OrdinalIgnoreCase) || (await service.FindByTenantIdAsync(tenantId, context.CancellationToken).ConfigureAwait(false)).HasValue)
        {
            return Error.Conflict(TenancyErrors.TenantIdTaken, TenancyMessages.TenantIdTaken, MessageArguments.Of(("tenantId", tenantId)));
        }

        // 域名先规范化再判重，一个域名只能绑一个租户
        var domain = TenantDomains.Normalize(request.Domain);
        if (domain is not null && await domains.IsTakenAsync(domain, null, context.CancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict(TenancyErrors.DomainTaken, TenancyMessages.DomainTaken, MessageArguments.Of(("domain", domain)));
        }

        // 定套餐：指定的要存在且启用；没指定用缺省套餐，连缺省都没有就要求调用方指定
        Guid editionId;
        if (request.EditionId is { } requested)
        {
            if (!(await editions.FindAsync(requested, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var edition))
            {
                return Error.NotFound(TenancyErrors.EditionNotFound, TenancyMessages.EditionNotFound, MessageArguments.Of(("id", requested)));
            }

            if (edition.Status != EditionStatus.Active)
            {
                return Error.Conflict(TenancyErrors.EditionDisabled, TenancyMessages.EditionDisabled, MessageArguments.Of(("code", edition.Code)));
            }

            editionId = requested;
        }
        else if ((await editions.FindDefaultAsync(context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var fallback))
        {
            editionId = fallback.Id;
        }
        else
        {
            return Error.Validation(TenancyErrors.NoDefaultEdition, TenancyMessages.NoDefaultEdition);
        }

        var tenant = new SysTenant
        {
            Id = ids.NewId(),
            TenantId = tenantId,
            Name = request.Name.Trim(),
            Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim(),
            Domain = domain,
            ExpiresAt = request.ExpiresAt,
            Order = request.Order,
            EditionId = editionId,
            UserLimit = request.UserLimit,
            StorageLimitMb = request.StorageLimitMb,
        };
        // 记下「开通了租户」的领域事件，随这次保存一起走
        tenant.RecordCreated(clock.GetUtcNow());
        var added = await tenants.AddAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error!;
        }

        // 再登记到框架租户目录，登录与租户解析都认它
        var synced = await service.SyncDirectoryAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        return synced.IsFailure ? synced.Error! : TenantResponse.From(tenant);
    }
}
