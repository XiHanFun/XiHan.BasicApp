// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Data.Common;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests.Smoke;

/// <summary>
/// 验证一次租户调用同时写平台库与租户库时一起提交或回滚
/// </summary>
/// <remarks>
/// 方案 9.1 第三项
/// 一次租户调用同时写默认连接（平台库 <c>sys_user</c>）与 <c>shard</c> 连接（租户库 <c>sys_department</c>），失败时一起回滚
/// 框架用例是 SQLite 双文件，这里用真实 PostgreSQL 两个库再跑一遍；需要环境变量 <c>XIHAN_TEST_POSTGRES</c>（服务器连接串，不含 Database），没有即跳过
/// 结论：两边同一调用一起提交或一起回滚；顺序提交、非两阶段
/// </remarks>
public sealed class MultiDatabaseSmokeTests
{
    private const string Variable = "XIHAN_TEST_POSTGRES";

    [Fact]
    public async Task TenantCall_WritesPlatformAndShardDatabases_AndRollsBackBoth()
    {
        var serverConnection = Environment.GetEnvironmentVariable(Variable);
        Assert.SkipWhen(string.IsNullOrWhiteSpace(serverConnection), $"{Variable} is not set; the two-database PostgreSQL smoke test only runs against a real server.");

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var platformDb = $"xihan_basicapp_test_platform_{suffix}";
        var tenantDb = $"xihan_basicapp_test_tenant_{suffix}";
        await using var databases = await PostgresDatabases.CreateAsync(serverConnection, platformDb, tenantDb);

        await using var server = await BasicAppTestServer.StartAsync(databases.Platform, DatabaseProviders.PostgreSql);
        var shard = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [TenantShardKeys.ConnectionString] = databases.Tenant,
            [TenantShardKeys.DatabaseProvider] = DatabaseProviders.PostgreSql,
        };
        await server.SeedDefaultsAsync(shard);

        // 分片库的表结构由应用管理：建好库再标为就绪（与租户管理的初始化同一顺序）
        (await server.Services.GetRequiredService<TenantSchemas>().InitializeAsync("acme", TestContext.Current.CancellationToken)).ValueOrThrow();
        await server.SeedAsync([new TenantInfo { Id = "acme", DisplayName = "Acme", Properties = new Dictionary<string, string>(shard, StringComparer.Ordinal) { [TenantSchemas.ReadyProperty] = "true" } }], []);
        var acme = TestTokens.Issue("alice", "acme", "admin");

        // 带分片的调用里：用户落默认连接，部门落 shard 连接
        string? userConnection = null;
        string? departmentConnection = null;
        (await server.InvokeAsync(ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            userConnection = unitOfWork.ConnectionFor(typeof(SysUser)).CurrentConnectionConfig.ConnectionString;
            departmentConnection = unitOfWork.ConnectionFor(typeof(SysDepartment)).CurrentConnectionConfig.ConnectionString;
            return Task.FromResult(Result.Success());
        }, acme)).ThrowIfFailure();
        // 比库名：框架给 PostgreSQL 连接串追加启动参数（standard_conforming_strings，ADR-0100），连接串不再逐字相同
        Assert.Equal(DatabaseOf(databases.Platform), DatabaseOf(userConnection));
        Assert.Equal(DatabaseOf(databases.Tenant), DatabaseOf(departmentConnection));

        // 失败的调用：先写平台库再写租户库，以失败结束，两边都不能留下行
        var userId = Guid.CreateVersion7();
        var departmentId = Guid.CreateVersion7();
        var failed = await server.InvokeAsync(async ctx =>
        {
            (await ctx.Services.GetRequiredService<IRepository<SysUser, Guid>>().AddAsync(new SysUser { Id = userId, UserName = "rollback", DisplayName = "Rollback", HomeTenantId = "acme" }, ctx.CancellationToken)).ThrowIfFailure();
            (await ctx.Services.GetRequiredService<IRepository<SysDepartment, Guid>>().AddAsync(new SysDepartment { Id = departmentId, Code = "rollback", Name = "Rollback" }, ctx.CancellationToken)).ThrowIfFailure();
            return Error.Conflict("IDENTITY_CONFLICT_001", "identity.user.name_taken");
        }, acme);
        Assert.True(failed.IsFailure);
        Assert.Equal(0, Count<SysUser>(databases.Platform, u => u.Id == userId));
        Assert.Equal(0, Count<SysDepartment>(databases.Tenant, d => d.Id == departmentId));

        // 成功的调用：平台行在平台库，部门行在租户库，平台库的部门表保持空
        var keptUserId = Guid.CreateVersion7();
        var keptDepartmentId = Guid.CreateVersion7();
        (await server.InvokeAsync(async ctx =>
        {
            (await ctx.Services.GetRequiredService<IRepository<SysUser, Guid>>().AddAsync(new SysUser { Id = keptUserId, UserName = "kept", DisplayName = "Kept", HomeTenantId = "acme" }, ctx.CancellationToken)).ThrowIfFailure();
            return await ctx.Services.GetRequiredService<IRepository<SysDepartment, Guid>>().AddAsync(new SysDepartment { Id = keptDepartmentId, Code = "kept", Name = "Kept" }, ctx.CancellationToken);
        }, acme)).ThrowIfFailure();
        Assert.Equal(1, Count<SysUser>(databases.Platform, u => u.Id == keptUserId));
        Assert.Equal(1, Count<SysDepartment>(databases.Tenant, d => d.Id == keptDepartmentId));
        Assert.Equal(0, Count<SysDepartment>(databases.Platform, d => d.Id == keptDepartmentId));

        // 经 HTTP 的示例操作在 PostgreSQL 上往返
        var (created, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"sharded","displayName":"Sharded"}""", acme));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var createdId = Guid.Parse(body.GetProperty("id").GetString()!);
        // 时间列在 PostgreSQL 上按 UTC 往返（框架 ADR-0037：Npgsql legacy 模式交出的本地时间要先还原 UTC）：新增后读回等于时钟，更新一次后创建时间不变
        Assert.InRange((DateTimeOffset.UtcNow - body.GetProperty("createdAt").GetDateTimeOffset()).Duration(), TimeSpan.Zero, TimeSpan.FromMinutes(1));
        // 创建响应里是内存值（100ns 刻度），库里是微秒；比较"更新前后不变"用两次读回的值
        var (stored, storedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/users/{createdId}", token: acme));
        Assert.Equal(HttpStatusCode.OK, stored.StatusCode);
        var createdAt = storedBody.GetProperty("createdAt").GetDateTimeOffset();
        Assert.InRange((DateTimeOffset.UtcNow - createdAt).Duration(), TimeSpan.Zero, TimeSpan.FromMinutes(1));
        (await server.InvokeAsync(async ctx =>
        {
            var repository = ctx.Services.GetRequiredService<IRepository<SysUser, Guid>>();
            Assert.True((await repository.FindAsync(createdId, ctx.CancellationToken)).TryGetValue(out var user));
            user!.DisplayName = "Sharded Again";
            return await repository.UpdateAsync(user, ctx.CancellationToken);
        }, acme)).ThrowIfFailure();
        var (fetched, fetchedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/users/{createdId}", token: acme));
        Assert.Equal(HttpStatusCode.OK, fetched.StatusCode);
        Assert.Equal("Sharded Again", fetchedBody.GetProperty("displayName").GetString());
        Assert.Equal(createdAt, fetchedBody.GetProperty("createdAt").GetDateTimeOffset());
        Assert.Equal(1, Count<SysUser>(databases.Platform, u => u.Id == createdId));

        // 同一租户的后续调用能从两个库读回自己的行；部门行经仓储受租户过滤
        var seen = (false, false);
        (await server.InvokeAsync(async ctx =>
        {
            var user = await ctx.Services.GetRequiredService<IRepository<SysUser, Guid>>().FindAsync(createdId, ctx.CancellationToken);
            var departments = await ctx.Services.GetRequiredService<IRepository<SysDepartment, Guid>>().CountAsync(XiHan.Framework.Persistence.Abstractions.Queries.EntityQuery.All<SysDepartment>(), ctx.CancellationToken);
            seen = (user.HasValue, departments == 1);
            return Result.Success();
        }, acme)).ThrowIfFailure();
        Assert.Equal((true, true), seen);
    }

    private static int Count<TEntity>(string connectionString, System.Linq.Expressions.Expression<Func<TEntity, bool>> predicate)
        where TEntity : class, new()
    {
        using var client = new SqlSugarClient(SqlSugarConventions.Apply(Configure(connectionString)));
        return client.Queryable<TEntity>().Where(predicate).Count();
    }

    private static object? DatabaseOf(string? connectionString)
        => new DbConnectionStringBuilder { ConnectionString = connectionString }["Database"];

    private static ConnectionConfig Configure(string connectionString)
    {
        var config = new ConnectionConfig();
        SqlSugarRuntime.Configure(Maybe.Some(new BindingValue { Name = "db", Type = "connection:relational", Value = connectionString, Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["provider"] = DatabaseProviders.PostgreSql } }), config);
        return config;
    }

    private sealed class PostgresDatabases(string server, string platformName, string tenantName) : IAsyncDisposable
    {
        public string Platform { get; } = $"{server.TrimEnd(';')};Database={platformName}";

        public string Tenant { get; } = $"{server.TrimEnd(';')};Database={tenantName}";

        public static async Task<PostgresDatabases> CreateAsync(string server, string platformName, string tenantName)
        {
            using var client = Maintenance(server);
            await client.Ado.ExecuteCommandAsync($"CREATE DATABASE \"{platformName}\"");
            await client.Ado.ExecuteCommandAsync($"CREATE DATABASE \"{tenantName}\"");
            return new PostgresDatabases(server, platformName, tenantName);
        }

        public async ValueTask DisposeAsync()
        {
            using var client = Maintenance(server);
            await client.Ado.ExecuteCommandAsync($"DROP DATABASE IF EXISTS \"{platformName}\" WITH (FORCE)");
            await client.Ado.ExecuteCommandAsync($"DROP DATABASE IF EXISTS \"{tenantName}\" WITH (FORCE)");
            TestFileStorage.Delete(Platform);
        }

        private static SqlSugarClient Maintenance(string server)
            => new(new ConnectionConfig { DbType = DbType.PostgreSQL, ConnectionString = $"{server.TrimEnd(';')};Database=postgres", IsAutoCloseConnection = true });
    }
}
