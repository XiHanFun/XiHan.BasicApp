// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.BasicApp.Tenancy.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Operations.Tenants;

/// <summary>
/// 设租户的隔离方式与独立库连接
/// </summary>
/// <remarks>
/// <c>POST /api/tenants/{id}:configure-database</c>（平台侧），在初始化独立库之前。独立库就绪之后不能再改（数据已在那个库里，<c>TENANCY_CONFLICT_013</c>）
/// 改成独立库即待初始化，连接串经 <see cref="ISecretProtector"/> 加密后存放并同步进租户目录；改回共库即清掉连接
/// 共库里已有业务数据的租户不能改成独立库（<c>TENANCY_CONFLICT_019</c>）：旧数据不会搬过去，改了就像丢了
/// </remarks>
/// <param name="tenants">租户仓储</param>
/// <param name="service">租户域服务</param>
/// <param name="protector">机密保护器</param>
/// <param name="shared">查共库里有没有这个租户的数据</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantsConfigureDatabase)]
public sealed class ConfigureTenantDatabase(IRepository<SysTenant, Guid> tenants, TenantService service, ISecretProtector protector, SharedTenantData shared) : IOperation<ConfigureTenantDatabaseRequest, TenantResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenants.configure-database";

    /// <inheritdoc />
    public async ValueTask<Result<TenantResponse>> HandleAsync(ConfigureTenantDatabaseRequest request, InvocationContext context)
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

        // 独立库就绪之后数据已经在里面，不能再改隔离方式与连接
        if (tenant.DatabaseStatus == TenantDatabaseStatus.Ready)
        {
            return Error.Conflict(TenancyErrors.DatabaseInitialized, TenancyMessages.DatabaseInitialized, MessageArguments.Of(("tenantId", tenant.TenantId)));
        }

        // 改回共库：清掉连接，不再需要独立库；改成独立库：记下连接，状态回到待初始化
        if (request.IsolationMode == TenantIsolationMode.Field)
        {
            tenant.IsolationMode = TenantIsolationMode.Field;
            tenant.DatabaseProvider = null;
            tenant.ConnectionString = null;
            tenant.DatabaseStatus = TenantDatabaseStatus.NotRequired;
            tenant.DatabaseError = null;
        }
        else
        {
            // 这次没填连接串就沿用存着的，两边都没有则要求填写
            var connection = request.ConnectionString?.Trim();
            if (string.IsNullOrEmpty(connection) && string.IsNullOrEmpty(tenant.ConnectionString))
            {
                return Error.Validation(TenancyErrors.ConnectionRequired, TenancyMessages.ConnectionRequired);
            }

            // 共库里有业务数据就不让改，写明是哪张表；还没初始化、只是换连接的也查，这时改回共库数据还在
            if ((await shared.FindAsync(tenant.TenantId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var table))
            {
                return Error.Conflict(TenancyErrors.SharedDataExists, TenancyMessages.SharedDataExists, MessageArguments.Of(("tenantId", tenant.TenantId), ("table", table)));
            }

            tenant.IsolationMode = TenantIsolationMode.Database;
            tenant.DatabaseProvider = string.IsNullOrWhiteSpace(request.DatabaseProvider) ? null : request.DatabaseProvider;
            // 新填的加密后存放，库里不落明文
            if (!string.IsNullOrEmpty(connection))
            {
                tenant.ConnectionString = protector.Protect(ProtectedTenantShardResolver.Purpose, connection);
            }

            tenant.DatabaseStatus = TenantDatabaseStatus.Pending;
            tenant.DatabaseError = null;
        }

        var updated = await tenants.UpdateAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 连接与是否就绪都带在租户目录里，一起同步过去
        var synced = await service.SyncDirectoryAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        return synced.IsFailure ? synced.Error! : TenantResponse.From(tenant);
    }
}

/// <summary>
/// 初始化租户的独立库
/// </summary>
/// <remarks>
/// <c>POST /api/tenants/{id}:initialize-database</c>（平台侧）：按租户目录绑定该租户的分片（框架 <c>TenantShardScope</c>，停用的租户也行），
/// 建库、只建落租户库的实体的表、在该库登记当前结构版本（<see cref="TenantSchemas"/>，幂等）
/// 结果写回租户：成功即就绪，失败记原因（响应照常返回、状态为失败），可改连接后再试
/// </remarks>
/// <param name="tenants">租户仓储</param>
/// <param name="service">租户域服务</param>
/// <param name="schemas">租户库的建库与建表</param>
/// <param name="clock">时间源</param>
[Operation(Id, Expose = Expose.Http, Permission = TenancyPermissions.TenantsInitializeDatabase)]
public sealed class InitializeTenantDatabase(IRepository<SysTenant, Guid> tenants, TenantService service, TenantSchemas schemas, TimeProvider clock) : IOperation<InitializeTenantDatabaseRequest, TenantResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "tenants.initialize-database";

    /// <inheritdoc />
    public async ValueTask<Result<TenantResponse>> HandleAsync(InitializeTenantDatabaseRequest request, InvocationContext context)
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

        // 共库的租户没有独立库可初始化，已就绪的不重复做
        if (tenant.IsolationMode != TenantIsolationMode.Database)
        {
            return Error.Validation(TenancyErrors.NotIsolated, TenancyMessages.NotIsolated, MessageArguments.Of(("tenantId", tenant.TenantId)));
        }

        if (tenant.DatabaseStatus == TenantDatabaseStatus.Ready)
        {
            return Error.Conflict(TenancyErrors.DatabaseInitialized, TenancyMessages.DatabaseInitialized, MessageArguments.Of(("tenantId", tenant.TenantId)));
        }

        // 建库建表失败不算这次调用失败：状态转为失败并记下原因，改好连接可以再试；成功转为就绪
        var initialized = await schemas.InitializeAsync(tenant.TenantId, context.CancellationToken).ConfigureAwait(false);
        var failure = initialized.IsFailure ? initialized.Error!.Message : null;
        tenant.DatabaseStatus = failure is null ? TenantDatabaseStatus.Ready : TenantDatabaseStatus.Failed;
        tenant.DatabaseError = failure is null ? null : failure[..Math.Min(failure.Length, 1024)];
        tenant.DatabaseInitializedAt = failure is null ? clock.GetUtcNow() : tenant.DatabaseInitializedAt;
        var updated = await tenants.UpdateAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error!;
        }

        // 就绪标记同步到租户目录，在这之前不接受这个租户的调用
        var synced = await service.SyncDirectoryAsync(tenant, context.CancellationToken).ConfigureAwait(false);
        return synced.IsFailure ? synced.Error! : TenantResponse.From(tenant);
    }
}
