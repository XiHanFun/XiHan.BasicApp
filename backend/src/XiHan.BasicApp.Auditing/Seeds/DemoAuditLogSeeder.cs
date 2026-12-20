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
        // 日志最早能写到哪天由保留期决定，更早的会被清理作业删掉
        var retention = await RetentionDaysAsync(context).ConfigureAwait(false);
        if (!retention.TryGetValue(out var days))
        {
            return retention.Error!;
        }

        // 情节里的人、租户与角色都取已写入的演示数据，缺了谁就跳过谁的情节
        var directory = await DirectoryAsync(context).ConfigureAwait(false);
        if (!directory.TryGetValue(out var found))
        {
            return directory.Error!;
        }

        // 先在内存里排好全部日志，不碰日志表
        var now = clock.GetUtcNow().UtcDateTime;
        var localizer = context.Services.GetRequiredService<IMessageLocalizer>();
        var builder = new DemoAuditLogBuilder(now, now.AddDays(-(days - 1)), registry, http, audited, logOptions, localizer, context.Services.GetService<IIpRegionResolver>(), ids, context.Services.GetService<IHostEnvironment>()?.EnvironmentName);
        new DemoAuditLogScenes(builder, found).Build();

        // 再按一侧一个工作单元落库，哪一侧失败就停下并返回那个失败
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

    /// <summary>
    /// 日志保留的天数
    /// </summary>
    /// <remarks>
    /// 参数没建或不合法用缺省值；合法范围与保留清理作业一致（1 到 3650 天）
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <returns>保留天数；参数读不出来返回那个失败</returns>
    private async ValueTask<Result<int>> RetentionDaysAsync(InvocationContext context)
    {
        // 没装 Settings 就没有参数可读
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

    /// <summary>
    /// 读取情节引用的现有数据
    /// </summary>
    /// <remarks>
    /// 账号、租户、角色、部门、岗位与开放接口凭证；没装的模块对应的部分留空
    /// </remarks>
    /// <param name="context">平台一侧的调用上下文</param>
    /// <returns>读到的数据；哪一侧读取失败就返回那个失败</returns>
    private async Task<Result<DemoAuditDirectory>> DirectoryAsync(InvocationContext context)
    {
        var directory = new DemoAuditDirectory();
        // 只取生效的租户，停用与到期的不写日志
        if (context.Services.GetService<ITenantDirectory>() is { } tenants)
        {
            foreach (var tenant in (await tenants.SelectAsync(context, TenantSelection.All, []).ConfigureAwait(false)).Tenants)
            {
                directory.Tenants[tenant.TenantId] = tenant;
            }
        }

        // 账号都在平台库，一次读完，只留平台与生效租户的
        var users = await context.Services.GetRequiredService<IRepository<SysUser, Guid>>().ListAsync(EntityQuery.All<SysUser>(), context.CancellationToken).ConfigureAwait(false);
        foreach (var user in users.Where(u => u.HomeTenantId == TenantIds.Platform || directory.Tenants.ContainsKey(u.HomeTenantId)))
        {
            directory.Users[(user.HomeTenantId, user.UserName)] = user;
        }

        // 角色、部门与岗位只能读到调用所在一侧的：平台用当前调用，每个租户另开一次带该租户的调用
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

        // 开放接口凭证按固定的演示 AppKey 找，没登记的由情节自己补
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

    /// <summary>
    /// 读一侧的角色、部门与岗位
    /// </summary>
    /// <param name="context">这一侧的调用上下文</param>
    /// <param name="side">哪一侧</param>
    /// <param name="directory">读到的填进这里</param>
    /// <returns>总是成功；返回结果是为了能交给按租户调用的运行器</returns>
    private static async ValueTask<Result> CatalogAsync(InvocationContext context, string side, DemoAuditDirectory directory)
    {
        if (context.Services.GetService<IRoleMemberDirectory>() is { } roles)
        {
            foreach (var role in await roles.RolesAsync(context).ConfigureAwait(false))
            {
                directory.Roles[(side, role.Code)] = role;
            }
        }

        // 平台一侧没有组织数据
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

    /// <summary>
    /// 把一侧的日志落库
    /// </summary>
    /// <remarks>
    /// 与日志写入器同样的方式：独立库没就绪不写，绑定分片后在带该租户的工作单元里按类型批量写入
    /// </remarks>
    /// <param name="side">一侧的全部日志</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入的条数；没就绪或已写过为 0，有一条写失败就返回那个失败</returns>
    private async Task<Result<int>> WriteSideAsync(DemoAuditSide side, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        // 租户不在目录里，或独立库还没初始化就绪（库可能还不存在或缺表）：这一侧不写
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

        // 有独立库的租户先绑到自己的库；共库的租户与平台一侧不受影响
        var bound = await services.GetRequiredService<TenantShardScope>().BindTenantAsync(side.TenantId, cancellationToken).ConfigureAwait(false);
        if (bound.IsFailure)
        {
            return bound.Error!;
        }

        var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
        await unitOfWork.BeginAsync(new UnitOfWorkOptions { TenantId = side.TenantId }, cancellationToken).ConfigureAwait(false);
        try
        {
            // 只首写：写过就整侧跳过，重复跑种子不会多出一份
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
            // 有一条失败就整侧回滚，不留半份；下次跑种子再整侧重写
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
            // 提交途中抛出的可能已经结束，还开着才回滚；不带取消令牌，调用被取消也要回滚完
            if (unitOfWork.State == UnitOfWorkState.Active)
            {
                await unitOfWork.RollbackAsync(CancellationToken.None).ConfigureAwait(false);
            }

            throw;
        }
    }

    /// <summary>
    /// 这一侧是否已写过演示日志
    /// </summary>
    /// <remarks>
    /// 访问日志可以在配置里关掉，所以访问与登录两张表都看，有一张带演示 trace-id 前缀的即写过
    /// </remarks>
    /// <param name="unitOfWork">已开始的工作单元</param>
    /// <param name="tenantId">租户；平台一侧为 <see cref="TenantIds.Platform"/></param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写过为真</returns>
    private static async Task<bool> WrittenAsync(SqlSugarUnitOfWork unitOfWork, string tenantId, CancellationToken cancellationToken)
    {
        const string Prefix = DemoAuditLogBuilder.TracePrefix;
        var accesses = await unitOfWork.ConnectionFor(typeof(SysAccessLog)).Queryable<SysAccessLog>()
            .Where(e => e.TenantId == tenantId && e.TraceId.StartsWith(Prefix)).SplitTable().AnyAsync(cancellationToken).ConfigureAwait(false);
        return accesses || await unitOfWork.ConnectionFor(typeof(SysLoginLog)).Queryable<SysLoginLog>()
            .Where(e => e.TenantId == tenantId && e.TraceId.StartsWith(Prefix)).SplitTable().AnyAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 批量写入一类日志
    /// </summary>
    /// <param name="services">这一侧的作用域服务</param>
    /// <param name="rows">要写的日志</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐条的写入结果；没有要写的为空列表</returns>
    private static async ValueTask<IReadOnlyList<Result>> AddAsync<TEntity>(IServiceProvider services, List<TEntity> rows, CancellationToken cancellationToken)
        where TEntity : class, IEntity<Guid>
        => rows.Count == 0 ? [] : await services.GetRequiredService<IRepository<TEntity, Guid>>().AddRangeAsync(rows, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// 记下写入的条数与耗时
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="count">各侧合计条数</param>
    /// <param name="elapsedMs">耗时（毫秒）</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Demo audit logs seeded: {Count} rows in {ElapsedMs} ms.")]
    private static partial void LogSeeded(ILogger logger, int count, long elapsedMs);
}
