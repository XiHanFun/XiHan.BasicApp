// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.MultiTenancy.Database.Tenants;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Tenancy.Domain.Services;

/// <summary>
/// 租户域服务（作用域）
/// </summary>
/// <remarks>
/// 平台侧校验、按 ID / 租户 ID 找租户、与框架租户目录（<c>TenantRecord</c>）同步
/// </remarks>
/// <param name="tenants">租户仓储</param>
/// <param name="directory">框架租户目录存储</param>
public sealed class TenantService(IRepository<SysTenant, Guid> tenants, TenantRecordStore directory)
{
    /// <summary>
    /// 租户管理只对平台主体开放：带租户声明的调用一律拒绝（权限码本身也只在平台侧）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>平台主体为空；租户主体为拒绝的错误</returns>
    public static Error? RequirePlatform(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetSecurity().Tenant is null ? null : Error.Denied(TenancyErrors.PlatformOnly, TenancyMessages.PlatformOnly);
    }

    /// <summary>
    /// 按主键找租户
    /// </summary>
    /// <param name="id">租户主键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>租户；没有即空</returns>
    public ValueTask<Maybe<SysTenant>> FindAsync(Guid id, CancellationToken cancellationToken) => tenants.FindAsync(id, cancellationToken);

    /// <summary>
    /// 按租户 ID（目录键）找租户
    /// </summary>
    /// <param name="tenantId">租户 ID（目录键）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>租户；没有即空</returns>
    public async Task<Maybe<SysTenant>> FindByTenantIdAsync(string tenantId, CancellationToken cancellationToken)
    {
        var rows = await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(t => t.TenantId == tenantId)).Page(0, 1), cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? Maybe.None<SysTenant>() : Maybe.Some(rows[0]);
    }

    /// <summary>
    /// 把租户的目录字段（ID、显示名、是否启用、到期时间）写进框架租户目录
    /// </summary>
    /// <remarks>
    /// 目录缓存随之失效
    /// </remarks>
    /// <param name="tenant">改动之后的租户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>目录写入失败即返回那个失败</returns>
    public async Task<Result> SyncDirectoryAsync(SysTenant tenant, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        // 独立库的连接串原样（密文）写进目录，由 Runtime 的分片解析器解密；每次同步都带上，免得改名、启停时冲掉
        var properties = new Dictionary<string, string>(StringComparer.Ordinal);
        if (tenant.IsolationMode == TenantIsolationMode.Database && !string.IsNullOrEmpty(tenant.ConnectionString))
        {
            properties[TenantShardKeys.ConnectionString] = tenant.ConnectionString;
            if (!string.IsNullOrEmpty(tenant.DatabaseProvider))
            {
                properties[TenantShardKeys.DatabaseProvider] = tenant.DatabaseProvider;
            }

            properties[TenantSchemas.ReadyProperty] = tenant.DatabaseStatus == TenantDatabaseStatus.Ready ? "true" : "false";
        }

        // 到期时间供 Identity 登录、刷新、切换时核对（Identity 不引用 Tenancy）
        if (tenant.ExpiresAt is { } expiresAt)
        {
            properties[TenantDirectoryProperties.ExpiresAt] = TenantDirectoryProperties.FormatExpiresAt(expiresAt);
        }

        var info = new TenantInfo { Id = tenant.TenantId, DisplayName = tenant.Name, IsEnabled = tenant.Status == TenantStatus.Active, Properties = properties };
        foreach (var outcome in await directory.UpsertAsync([info], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 从框架租户目录移除（删除租户时）
    /// </summary>
    /// <remarks>
    /// 目录里本来没有也算成功
    /// </remarks>
    /// <param name="tenantId">租户 ID（目录键）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>目录删除失败即返回那个失败</returns>
    public async Task<Result> RemoveFromDirectoryAsync(string tenantId, CancellationToken cancellationToken)
    {
        foreach (var outcome in await directory.RemoveAsync([tenantId], cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure && !string.Equals(outcome.Error!.Kind, "NOTFOUND", StringComparison.Ordinal))
            {
                return outcome;
            }
        }

        return Result.Success();
    }
}
