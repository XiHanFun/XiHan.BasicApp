// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Data.Common;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Runtime.Schema;

/// <summary>
/// 租户独立库的建库、建表与升级
/// </summary>
/// <remarks>
/// 方案 5.10、5.14：库隔离租户的独立库只建落租户库的实体（<see cref="EntityTypeCatalog.TenantScoped"/>），按当前实体建表即是最新结构，
/// 随即在该库自己的台账（<see cref="SysVersion"/>）登记当前结构版本；之后升级与平台库同一套（<see cref="SchemaMigration"/>）：先跑比台账新的、本库类型的
/// <c>Schema/&lt;版本&gt;/&lt;库类型&gt;/tenant/*.sql</c>，再按实体补缺的表与列。独立库的库类型可以与平台库不同，脚本按它自己的类型取
/// 都在该租户的分片连接上做：自建服务作用域、先经框架的 <see cref="TenantShardScope"/> 按租户目录绑定分片（不经管道，不看应用状态与租户是否启用），再取持久化客户端
/// </remarks>
/// <param name="scopes">服务作用域工厂</param>
/// <param name="entities">实体类型清单</param>
/// <param name="options">结构升级配置</param>
/// <param name="clock">时间源</param>
/// <param name="logger">日志</param>
public sealed partial class TenantSchemas(IServiceScopeFactory scopes, EntityTypeCatalog entities, SchemaOptions options, TimeProvider clock, ILogger<TenantSchemas> logger)
{
    /// <summary>
    /// 租户目录里标记独立库已就绪的属性
    /// </summary>
    /// <remarks>
    /// 值为 <c>true</c> 时启动升级才去升这个租户的库（配了连接还没初始化的库可能还不存在）
    /// </remarks>
    public const string ReadyProperty = "BasicApp.DatabaseReady";

    /// <summary>
    /// 独立库已标为就绪
    /// </summary>
    /// <param name="tenant">租户目录条目</param>
    /// <returns><see cref="ReadyProperty"/> 为 <c>true</c></returns>
    public static bool IsReady(TenantInfo tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        return tenant.Properties.TryGetValue(ReadyProperty, out var ready) && string.Equals(ready, "true", StringComparison.Ordinal);
    }

    /// <summary>
    /// 配了独立库、还没初始化就绪
    /// </summary>
    /// <remarks>
    /// 库可能还不存在或缺表：不接受这个租户的调用，后台也不往里读写
    /// </remarks>
    /// <param name="tenant">租户目录条目</param>
    /// <returns>有分片连接而没有标为就绪</returns>
    public static bool IsPending(TenantInfo tenant)
    {
        ArgumentNullException.ThrowIfNull(tenant);
        return tenant.Properties.ContainsKey(TenantShardKeys.ConnectionString) && !IsReady(tenant);
    }

    /// <summary>
    /// 在租户的分片上建库、建表并登记台账
    /// </summary>
    /// <remarks>
    /// 幂等：库与表已有即不动，台账已有即保留。建库不能在事务里执行，框架的事务在第一次写入时才开，这里先于任何写入
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>应用当前的结构版本；租户没有独立库、脚本目录读不了或建库建表出错即失败</returns>
    public async Task<Result<string>> InitializeAsync(string tenantId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        await using var scope = scopes.CreateAsyncScope();
        var bound = await BindAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
        if (!bound.TryGetValue(out var shard))
        {
            return bound.Error!;
        }

        // 脚本目录先读好：台账要登记的版本从它来，读不了就不去建库
        var discovered = SchemaScripts.Discover(options.Directory, DatabaseProviders.NameOf(shard.CurrentConnectionConfig.DbType));
        if (!discovered.TryGetValue(out var versions))
        {
            return discovered.Error!;
        }

        try
        {
            // Oracle 的库是 DBA 事先建好的用户，不建库
            if (shard.CurrentConnectionConfig.DbType != DbType.Oracle)
            {
                shard.DbMaintenance.CreateDatabase();
            }

            var snapshot = SnapshotReads.Ensure(shard, RuntimeErrors.TenantDatabaseFailed);
            if (snapshot.IsFailure)
            {
                return snapshot.Error!;
            }

            // 只建落租户库的实体，外加台账与升级记录两张表
            var types = entities.TenantScoped.Append(typeof(SysVersion)).Append(typeof(SysMigrationHistory)).ToArray();
            SchemaMigration.Sync(shard, types);
            var current = SchemaScripts.NameOf(SchemaScripts.Current(versions));
            // 按实体建出来就是最新结构，台账直接记当前版本；已有台账的不动，版本由升级去推进
            if (!await shard.Queryable<SysVersion>().AnyAsync(v => v.Id == SysVersion.RowId, cancellationToken).ConfigureAwait(false))
            {
                await shard.Insertable(new SysVersion { Id = SysVersion.RowId, AppVersion = AppInfo.Version, DbVersion = current, UpgradedAt = clock.GetUtcNow(), ConcurrencyStamp = Guid.NewGuid().ToString("N") })
                    .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
            }

            LogInitialized(logger, tenantId, current, types.Length);
            return current;
        }
        catch (Exception exception) when (exception is DbException or SqlSugarException or NotSupportedException or FrameworkException || exception.GetType() == typeof(Exception))
        {
            // SqlSugar 把建表失败按实体包成裸的 Exception
            return Error.Literal(RuntimeErrors.TenantDatabaseFailed, $"Initializing the database of tenant '{tenantId}' failed: {exception.Message}");
        }
    }

    /// <summary>
    /// 把租户的分片升到应用的结构版本
    /// </summary>
    /// <remarks>
    /// 只对已初始化的库调用；库比应用新即 <see cref="RuntimeErrors.SchemaNewerThanApp"/>。每一步成功与失败都记进该库的升级记录，失败即停
    /// 升级期间锁这个库自己的台账行（<see cref="SchemaLock"/>）：启动升级与手动重试不会同时升同一个库
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="run">这一次升级</param>
    /// <param name="wait">别的节点正在升级这个库时最多等多久</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这次升级执行了哪些步骤；抢不到锁、库比应用新或某一步出错即失败</returns>
    public async Task<Result<SchemaUpgradeReport>> UpgradeAsync(string tenantId, SchemaRun run, TimeSpan wait, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        await using var scope = scopes.CreateAsyncScope();
        var bound = await BindAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
        if (!bound.TryGetValue(out var shard))
        {
            return bound.Error!;
        }

        // 独立库的类型可以和平台库不同，脚本按这个库自己的类型取
        var discovered = SchemaScripts.Discover(options.Directory, DatabaseProviders.NameOf(shard.CurrentConnectionConfig.DbType));
        if (!discovered.TryGetValue(out var versions))
        {
            return discovered.Error!;
        }

        try
        {
            var snapshot = SnapshotReads.Ensure(shard, RuntimeErrors.TenantDatabaseFailed);
            if (snapshot.IsFailure)
            {
                return snapshot.Error!;
            }

            // 没有版本台账说明还没初始化过，升级不代做建库
            var row = await shard.Queryable<SysVersion>().FirstAsync(v => v.Id == SysVersion.RowId, cancellationToken).ConfigureAwait(false);
            if (row?.DbVersion is null)
            {
                return Error.Literal(RuntimeErrors.TenantDatabaseFailed, $"The database of tenant '{tenantId}' has no schema version; initialize it first.");
            }

            // 先锁住这个库自己的台账行，别的节点正在升就等它；等不到即失败，消息里补上是哪个租户
            var locked = await SchemaLock.AcquireAsync(shard, run.Node, options.LockExpiry, wait, clock, logger, cancellationToken).ConfigureAwait(false);
            if (locked.IsFailure)
            {
                return Error.Literal(locked.Error!.Code, $"Tenant '{tenantId}': {locked.Error.Message}");
            }

            try
            {
                // 先跑比台账新的脚本，再按实体补缺的表与列，每一步都记进这个库的升级记录
                var types = entities.TenantScoped.Append(typeof(SysVersion)).Append(typeof(SysMigrationHistory)).ToArray();
                var upgraded = await SchemaMigration.ApplyAsync(shard, () => SchemaMigration.Sync(shard, types), versions, tenant: true, run, clock, logger, cancellationToken).ConfigureAwait(false);
                return upgraded.IsFailure
                    ? Error.Literal(upgraded.Error!.Code, $"Tenant '{tenantId}': {upgraded.Error.Text ?? upgraded.Error.Code}")
                    : upgraded;
            }
            finally
            {
                // 成败都放锁，也不跟着调用取消，否则别的节点要等到锁过期
                await SchemaLock.ReleaseAsync(shard, run.Node, CancellationToken.None).ConfigureAwait(false);
            }
        }
        catch (Exception exception) when (exception is DbException or SqlSugarException)
        {
            return Error.Literal(RuntimeErrors.SchemaUpgradeFailed, $"Upgrading the database of tenant '{tenantId}' failed: {exception.Message}");
        }
    }

    /// <summary>
    /// 释放租户独立库的升级锁
    /// </summary>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="node">持锁的节点</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>锁确实在这个节点手里、已释放为 <see langword="true"/></returns>
    public Task<Result<bool>> ReleaseLockAsync(string tenantId, string node, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(node);
        return ReadAsync(tenantId, (shard, ct) => SchemaLock.ReleaseAsync(shard, node, ct), cancellationToken);
    }

    /// <summary>
    /// 预览租户独立库要做的结构变更
    /// </summary>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>要执行的脚本与要补的表、列、索引；连不上或读失败即 <see cref="RuntimeErrors.TenantDatabaseFailed"/></returns>
    public async Task<Result<SchemaPlan>> PlanAsync(string tenantId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        await using var scope = scopes.CreateAsyncScope();
        var bound = await BindAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
        if (!bound.TryGetValue(out var shard))
        {
            return bound.Error!;
        }

        // 脚本按这个库自己的类型取
        var discovered = SchemaScripts.Discover(options.Directory, DatabaseProviders.NameOf(shard.CurrentConnectionConfig.DbType));
        if (!discovered.TryGetValue(out var versions))
        {
            return discovered.Error!;
        }

        try
        {
            // 落租户库的实体都在这一个分片上，归成一组去比对
            var types = entities.TenantScoped.Append(typeof(SysVersion)).Append(typeof(SysMigrationHistory));
            return SchemaPlanning.Plan(tenantId, shard, types.GroupBy(_ => shard), versions, tenant: true);
        }
        catch (Exception exception) when (exception is DbException or SqlSugarException || exception.GetType() == typeof(Exception))
        {
            // SqlSugar 会把失败包成裸的 Exception 抛出，一并算作读库失败
            return Error.Literal(RuntimeErrors.TenantDatabaseFailed, $"Reading the database schema of tenant '{tenantId}' failed: {exception.Message}");
        }
    }

    /// <summary>
    /// 核对租户独立库是否在当前结构版本
    /// </summary>
    /// <remarks>
    /// 读不到、没有台账、上次升级失败或结构版本不是应用的版本，即给出原因
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>不可用的原因；在当前版本为无值</returns>
    public async Task<Maybe<SchemaUpgradeFailure>> CheckAsync(string tenantId, CancellationToken cancellationToken)
    {
        var checkedAt = clock.GetUtcNow();
        // 依次核对，哪条不符就给出哪条原因：脚本目录读不了、没有台账、上次升级失败、版本对不上
        var read = await ReadAsync(tenantId, async (shard, ct) =>
        {
            var discovered = SchemaScripts.Discover(options.Directory, DatabaseProviders.NameOf(shard.CurrentConnectionConfig.DbType));
            if (!discovered.TryGetValue(out var versions))
            {
                return Maybe.Some(new SchemaUpgradeFailure(tenantId, discovered.Error!.Code, discovered.Error.Message, checkedAt));
            }

            var target = SchemaScripts.NameOf(SchemaScripts.Current(versions));
            var row = await shard.Queryable<SysVersion>().FirstAsync(v => v.Id == SysVersion.RowId, ct).ConfigureAwait(false);
            if (row is null)
            {
                return Maybe.Some(new SchemaUpgradeFailure(tenantId, RuntimeErrors.TenantDatabaseFailed, $"The database of tenant '{tenantId}' has no schema version ledger.", checkedAt));
            }

            // 升级成功会清空 LastError，还留着就是上次没升成
            if (row.LastError is { } error)
            {
                return Maybe.Some(new SchemaUpgradeFailure(tenantId, RuntimeErrors.SchemaUpgradeFailed, error, row.LastFailedAt ?? checkedAt));
            }

            return string.Equals(row.DbVersion, target, StringComparison.Ordinal)
                ? Maybe.None<SchemaUpgradeFailure>()
                : Maybe.Some(new SchemaUpgradeFailure(tenantId, RuntimeErrors.SchemaUpgradeFailed, $"The database of tenant '{tenantId}' is at schema {row.DbVersion ?? "(none)"}; the application needs {target}.", checkedAt));
        }, cancellationToken).ConfigureAwait(false);
        // 连不上或读失败同样算不可用，原因就是读取的错误
        return read.TryGetValue(out var verdict) ? verdict : Maybe.Some(new SchemaUpgradeFailure(tenantId, read.Error!.Code, read.Error.Message, checkedAt));
    }

    /// <summary>
    /// 在租户独立库上读
    /// </summary>
    /// <remarks>
    /// 给维护页读独立库自己的台账与升级记录：在自建作用域里绑定分片，连不上或读失败即 <see cref="RuntimeErrors.TenantDatabaseFailed"/>
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="read">在分片连接上读</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>读到的结果</returns>
    public async Task<Result<T>> ReadAsync<T>(string tenantId, Func<ISqlSugarClient, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        ArgumentNullException.ThrowIfNull(read);
        // 另开作用域：分片要在作用域第一次取客户端之前绑好，不能借用调用方的
        await using var scope = scopes.CreateAsyncScope();
        var bound = await BindAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
        if (!bound.TryGetValue(out var shard))
        {
            return bound.Error!;
        }

        try
        {
            return await read(shard, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is DbException or SqlSugarException)
        {
            // 只把数据库的异常换成失败返回，别的异常照常抛出
            return Error.Literal(RuntimeErrors.TenantDatabaseFailed, $"Reading the database of tenant '{tenantId}' failed: {exception.Message}");
        }
    }

    /// <summary>
    /// 已就绪（建好库）的租户独立库
    /// </summary>
    /// <remarks>
    /// 租户目录里标了 <see cref="ReadyProperty"/> 的；没有租户目录即没有
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>租户 ID</returns>
    public async Task<Result<IReadOnlyList<string>>> ReadyTenantsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        // 没有登记租户目录，也就没有租户独立库
        if (scope.ServiceProvider.GetService<ITenantStore>() is not { } store)
        {
            return Array.Empty<string>();
        }

        var listed = await store.ListAllAsync(cancellationToken).ConfigureAwait(false);
        if (!listed.TryGetValue(out var tenants))
        {
            return listed.Error!;
        }

        // 配了连接还没初始化的不算：那样的库可能还不存在
        return tenants.Where(IsReady).Select(static t => t.Id).ToList();
    }

    /// <summary>
    /// 读租户独立库的版本台账
    /// </summary>
    /// <remarks>
    /// 没有台账行为无值；连不上或读失败即 <see cref="RuntimeErrors.TenantDatabaseFailed"/>
    /// </remarks>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>台账行</returns>
    public async Task<Result<Maybe<SysVersion>>> ReadVersionAsync(string tenantId, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(tenantId);
        await using var scope = scopes.CreateAsyncScope();
        var bound = await BindAsync(scope.ServiceProvider, tenantId, cancellationToken).ConfigureAwait(false);
        if (!bound.TryGetValue(out var shard))
        {
            return bound.Error!;
        }

        try
        {
            // 没有台账行不是失败，给无值；连不上或读失败才是失败
            var row = await shard.Queryable<SysVersion>().FirstAsync(v => v.Id == SysVersion.RowId, cancellationToken).ConfigureAwait(false);
            return row is null ? Maybe.None<SysVersion>() : Maybe.Some(row);
        }
        catch (Exception exception) when (exception is DbException or SqlSugarException)
        {
            return Error.Literal(RuntimeErrors.TenantDatabaseFailed, $"Reading the schema version of tenant '{tenantId}' failed: {exception.Message}");
        }
    }

    /// <summary>
    /// 在作用域里绑定租户的分片并取分片连接
    /// </summary>
    /// <remarks>
    /// 绑定要在作用域第一次取持久化客户端之前；租户目录里没有连接串（共库或未知租户）即 <see cref="RuntimeErrors.TenantShardMissing"/>
    /// </remarks>
    /// <param name="services">自建作用域的服务</param>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>分片连接；租户没有独立库或绑定出错即失败</returns>
    private static async Task<Result<ISqlSugarClient>> BindAsync(IServiceProvider services, string tenantId, CancellationToken cancellationToken)
    {
        // 先绑分片再取客户端，取出来的客户端才带着这个租户的分片连接
        var bound = await services.GetRequiredService<TenantShardScope>().BindTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        if (!bound.TryGetValue(out var shard))
        {
            return bound.Error!;
        }

        // 共库或未知的租户绑不到分片，按没有独立库报错，不落到平台库上
        return shard.HasValue && services.GetRequiredService<ISqlSugarClient>() is SqlSugarClient client && client.IsAnyConnection(SqlSugarConnections.Shard)
            ? client.GetConnection(SqlSugarConnections.Shard)
            : Error.Literal(RuntimeErrors.TenantShardMissing, $"Tenant '{tenantId}' has no database of its own.");
    }

    /// <summary>
    /// 记下租户独立库已初始化
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="tenantId">租户 ID</param>
    /// <param name="version">应用当前的结构版本</param>
    /// <param name="count">建出或核对过的表数</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Database of tenant '{TenantId}' initialized at schema {Version} ({Count} tables).")]
    private static partial void LogInitialized(ILogger logger, string tenantId, string version, int count);
}
