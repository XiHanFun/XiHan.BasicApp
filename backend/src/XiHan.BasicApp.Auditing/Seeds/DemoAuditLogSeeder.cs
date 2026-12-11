// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Domain.Entities;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Http;
using XiHan.Framework.Security.Abstractions.Network;

namespace XiHan.BasicApp.Auditing.Seeds;

/// <summary>
/// 演示日志种子
/// </summary>
/// <remarks>
/// 号段 900 + 90，排在各包演示数据之后，<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 按名册与已写入的账号、租户、角色、部门、岗位排出最近两周的日志（<see cref="DemoAuditLogScenes"/>），按一侧在带该租户的工作单元里经仓储批量写入各月分表与操作审计表；
/// 只写启用中的租户与平台一侧，日期不早于保留期。只首写：一侧已有演示 trace-id 前缀（<see cref="DemoAuditLogBuilder.TracePrefix"/>）的访问或登录日志即跳过
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
/// <param name="logOptions">日志配置</param>
/// <param name="registry">操作登记</param>
/// <param name="http">HTTP 协议配置</param>
/// <param name="audited">记操作日志的操作</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed partial class DemoAuditLogSeeder(
    IServiceScopeFactory scopes,
    ITenantScopeRunner runner,
    SeedOptions options,
    AuditLogOptions logOptions,
    OperationRegistry registry,
    HttpProtocolOptions http,
    AuditedOperations audited,
    IIdGenerator<Guid> ids,
    TimeProvider clock,
    ILogger<DemoAuditLogSeeder> logger) : ISeeder
{
    /// <inheritdoc />
    public string Name => "auditing.demo-logs";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 90;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var watch = Stopwatch.StartNew();
        var retention = await RetentionDaysAsync(context).ConfigureAwait(false);
        if (!retention.TryGetValue(out var days))
        {
            return retention.Error!;
        }

        var directory = await DirectoryAsync(context).ConfigureAwait(false);
        if (!directory.TryGetValue(out var found))
        {
            return directory.Error!;
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var localizer = context.Services.GetRequiredService<IMessageLocalizer>();
        var builder = new DemoAuditLogBuilder(now, now.AddDays(-(days - 1)), registry, http, audited, logOptions, localizer, context.Services.GetService<IIpRegionResolver>(), ids, context.Services.GetService<IHostEnvironment>()?.EnvironmentName);
        new DemoAuditLogScenes(builder, found).Build();

        var written = 0;
        foreach (var side in builder.Sides.Where(static s => s.Count > 0).OrderBy(static s => s.TenantId, StringComparer.Ordinal))
        {
            var outcome = await WriteSideAsync(side, context.CancellationToken).ConfigureAwait(false);
            if (!outcome.TryGetValue(out var count))
            {
                return outcome.Error!;
            }

            written += count;
        }

        LogSeeded(logger, written, watch.ElapsedMilliseconds);
        return Result.Success();
    }

    // 保留天数：参数没建或不合法用缺省值
    private async ValueTask<Result<int>> RetentionDaysAsync(InvocationContext context)
    {
        if (context.Services.GetService<IConfigValueReader>() is not { } configs)
        {
            return logOptions.DefaultRetentionDays;
        }

        var configured = await configs.GetAsync(AuditLogOptions.RetentionDaysConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        return value.TryGetValue(out var text) && int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) && days is >= 1 and <= 3650
            ? days
            : logOptions.DefaultRetentionDays;
    }

    // 读取情节引用的账号、租户、角色、部门、岗位与开放接口凭证
    private async Task<Result<DemoAuditDirectory>> DirectoryAsync(InvocationContext context)
    {
        var directory = new DemoAuditDirectory();
        if (context.Services.GetService<ITenantDirectory>() is { } tenants)
        {
            foreach (var tenant in (await tenants.SelectAsync(context, TenantSelection.All, []).ConfigureAwait(false)).Tenants)
            {
                directory.Tenants[tenant.TenantId] = tenant;
            }
        }

        var users = await context.Services.GetRequiredService<IRepository<SysUser, Guid>>().ListAsync(EntityQuery.All<SysUser>(), context.CancellationToken).ConfigureAwait(false);
        foreach (var user in users.Where(u => u.HomeTenantId == TenantIds.Platform || directory.Tenants.ContainsKey(u.HomeTenantId)))
        {
            directory.Users[(user.HomeTenantId, user.UserName)] = user;
        }

        var platform = await CatalogAsync(context, TenantIds.Platform, directory).ConfigureAwait(false);
        if (platform.IsFailure)
        {
            return platform.Error!;
        }

        foreach (var tenantId in directory.Tenants.Keys.Order(StringComparer.Ordinal).ToList())
        {
            var loaded = await runner.RunAsync(tenantId, ctx => CatalogAsync(ctx, tenantId, directory), context.CancellationToken).ConfigureAwait(false);
            if (loaded.IsFailure)
            {
                return loaded.Error!;
            }
        }

        if (context.Services.GetService<IApiCredentialDirectory>() is { } credentials)
        {
            foreach (var appKey in new[] { DemoRoster.PortalAppKey, DemoRoster.ErpAppKey, DemoRoster.BiAppKey, DemoRoster.LegacyAppKey })
            {
                if (await credentials.FindAsync(appKey, context.CancellationToken).ConfigureAwait(false) is { } credential)
                {
                    directory.Credentials[appKey] = credential;
                }
            }
        }

        return directory;
    }

    private static async ValueTask<Result> CatalogAsync(InvocationContext context, string side, DemoAuditDirectory directory)
    {
        if (context.Services.GetService<IRoleMemberDirectory>() is { } roles)
        {
            foreach (var role in await roles.RolesAsync(context).ConfigureAwait(false))
            {
                directory.Roles[(side, role.Code)] = role;
            }
        }

        if (side != TenantIds.Platform && context.Services.GetService<IOrganizationDirectory>() is { } organization)
        {
            foreach (var department in await organization.DepartmentsAsync(context).ConfigureAwait(false))
            {
                directory.Departments[(side, department.Code)] = department;
            }

            foreach (var position in await organization.PositionsAsync(context).ConfigureAwait(false))
            {
                directory.Positions[(side, position.Code)] = position;
            }
        }

        return Result.Success();
    }

    // 与日志写入器同样的落库方式：独立库没就绪不写，绑定分片后在带该租户的工作单元里按类型批量写入
    private async Task<Result<int>> WriteSideAsync(DemoAuditSide side, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (side.TenantId != TenantIds.Platform)
        {
            var found = await services.GetRequiredService<ITenantStore>().FindAsync(side.TenantId, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var entry))
            {
                return found.Error!;
            }

            if (!entry.TryGetValue(out var tenant) || TenantSchemas.IsPending(tenant))
            {
                return 0;
            }
        }

        var bound = await services.GetRequiredService<TenantShardScope>().BindTenantAsync(side.TenantId, cancellationToken).ConfigureAwait(false);
        if (bound.IsFailure)
        {
            return bound.Error!;
        }

        var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
        await unitOfWork.BeginAsync(new UnitOfWorkOptions { TenantId = side.TenantId }, cancellationToken).ConfigureAwait(false);
        try
        {
            if (await WrittenAsync(unitOfWork, side.TenantId, cancellationToken).ConfigureAwait(false))
            {
                await unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                return 0;
            }

            Result[] steps =
            [
                .. await AddAsync(services, side.Accesses, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.Logins, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.Exceptions, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.Diffs, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.PermissionChanges, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.ConditionHits, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.OpenApiCalls, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.OutboundCalls, cancellationToken).ConfigureAwait(false),
                .. await AddAsync(services, side.Operations, cancellationToken).ConfigureAwait(false),
            ];
            foreach (var step in steps)
            {
                if (step.IsFailure)
                {
                    await unitOfWork.RollbackAsync(cancellationToken).ConfigureAwait(false);
                    return step.Error!;
                }
            }

            var committed = await unitOfWork.CommitAsync(cancellationToken).ConfigureAwait(false);
            return committed.IsSuccess ? side.Count : committed.Error!;
        }
        catch
        {
            if (unitOfWork.State == UnitOfWorkState.Active)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    // 这一侧已有演示 trace-id 的访问或登录日志即写过
    private static async Task<bool> WrittenAsync(SqlSugarUnitOfWork unitOfWork, string tenantId, CancellationToken cancellationToken)
    {
        const string Prefix = DemoAuditLogBuilder.TracePrefix;
        var accesses = await unitOfWork.ConnectionFor(typeof(SysAccessLog)).Queryable<SysAccessLog>()
            .Where(e => e.TenantId == tenantId && e.TraceId.StartsWith(Prefix)).SplitTable().AnyAsync(cancellationToken).ConfigureAwait(false);
        return accesses || await unitOfWork.ConnectionFor(typeof(SysLoginLog)).Queryable<SysLoginLog>()
            .Where(e => e.TenantId == tenantId && e.TraceId.StartsWith(Prefix)).SplitTable().AnyAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async ValueTask<IReadOnlyList<Result>> AddAsync<TEntity>(IServiceProvider services, List<TEntity> rows, CancellationToken cancellationToken)
        where TEntity : class, IEntity<Guid>
        => rows.Count == 0 ? [] : await services.GetRequiredService<IRepository<TEntity, Guid>>().AddRangeAsync(rows, cancellationToken).ConfigureAwait(false);

    [LoggerMessage(Level = LogLevel.Information, Message = "Demo audit logs seeded: {Count} rows in {ElapsedMs} ms.")]
    private static partial void LogSeeded(ILogger logger, int count, long elapsedMs);
}
