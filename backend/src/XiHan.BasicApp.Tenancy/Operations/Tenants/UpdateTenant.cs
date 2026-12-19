// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.Tenants;

/// <summary>
/// 修改租户资料
/// </summary>
/// <remarks>
/// <c>PUT /api/tenants/{id}</c>；名称同步到租户目录的显示名
/// </remarks>
/// <param name="tenants">租户仓储</param>
/// <param name="service">租户域服务</param>
/// <param name="domains">自定义域名</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantsUpdate)]
public sealed class UpdateTenant(IRepository<SysTenant, Guid> tenants, TenantService service, TenantDomains domains) : IOperation<UpdateTenantRequest, TenantResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenants.update";

    /// <inheritdoc />
    public async ValueTask<Result<TenantResponse>> HandleAsync(UpdateTenantRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        if (TenantService.RequirePlatform(context) is { } denied)
        {
            return denied;
        }

        if (!(await service.FindAsync(request.Id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var tenant))
        {
            return Error.NotFound(TenancyErrors.TenantNotFound, TenancyMessages.TenantNotFound, MessageArguments.Of(("id", request.Id)));
        }

        // 域名先规范化再判重，自己占着的不算
        var domain = TenantDomains.Normalize(request.Domain);
        if (domain is not null && await domains.IsTakenAsync(domain, tenant.Id, context.CancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict(TenancyErrors.DomainTaken, TenancyMessages.DomainTaken, MessageArguments.Of(("domain", domain)));
        }

        // 资料整体覆盖；租户 ID、状态与套餐各有自己的操作，不在这里改
        tenant.Domain = domain;
        tenant.Name = request.Name.Trim();
        tenant.Description = string.IsNullOrWhiteSpace(request.Description) ? null : request.Description.Trim();
        tenant.ExpiresAt = request.ExpiresAt;
        tenant.Order = request.Order;
        tenant.UserLimit = request.UserLimit;
        tenant.StorageLimitMb = request.StorageLimitMb;
        var updated = await tenants.UpdateAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 显示名与到期时间也在租户目录里，一起同步
        var synced = await service.SyncDirectoryAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        return synced.IsFailure ? synced.Error! : TenantResponse.From(tenant);
    }
}
