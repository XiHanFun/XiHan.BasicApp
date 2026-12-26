// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Infrastructure;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Auditing.Database.Trail;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Security.Abstractions.Authentication;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证租户独立库的配置与初始化
/// </summary>
/// <remarks>
/// 配好连接即待初始化（连接串加密存放、不进响应），初始化建库建表并登记台账，之后不能再改；独立库的租户要先初始化数据库才能初始化管理员
/// 就绪之后落租户库的实体（部门）与该租户的审计日志都写进它自己的库，平台库里没有；它的导入导出任务失败或中断，也记在它自己的库里
/// 共库里已经有业务数据的租户不能改成独立库，登录留下的审计日志与系统通知不算
/// </remarks>
public sealed class TenantDatabaseTests : IDisposable
{
    // 用例直接以 SQLite 语句查主库，固定在 SQLite 上跑
    private readonly SqliteDatabase _database = new();
    private readonly SqliteDatabase _tenantDatabase = new();

    public void Dispose()
    {
        _database.Dispose();
        _tenantDatabase.Dispose();
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, token));
        return (response.StatusCode, json);
    }

    private static long Count(string connectionString, string sql)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    private static void Execute(string connectionString, string sql)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static List<string> Tables(string connectionString, string prefix)
    {
        using var connection = new SqliteConnection(connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table' AND name LIKE $prefix";
        command.Parameters.AddWithValue("$prefix", prefix + "%");
        using var reader = command.ExecuteReader();
        var names = new List<string>();
        while (reader.Read())
        {
            names.Add(reader.GetString(0));
        }

        return names;
    }

    [Fact]
    public async Task DedicatedDatabase_IsConfiguredInitialized_AndHoldsTheTenantData()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        var enterpriseId = await EditionsTests.EditionIdAsync(server, superadmin, "enterprise");
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"iso","name":"Isolated","editionId":"{{enterpriseId}}"}""", superadmin);
        Assert.Equal(HttpStatusCode.Created, created);
        var isoId = createdBody.GetProperty("id").GetString()!;
        Assert.Equal(("Field", "NotRequired"), (createdBody.GetProperty("isolationMode").GetString(), createdBody.GetProperty("databaseStatus").GetString()));

        // 共库的租户没有独立库可初始化；独立库要给连接串
        var (shared, sharedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:initialize-database", "{}", superadmin);
        Assert.Equal((HttpStatusCode.BadRequest, "TENANCY_VALIDATION_009"), (shared, sharedBody.GetProperty("code").GetString()));
        var (noConnection, noConnectionBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:configure-database", """{"isolationMode":"Database"}""", superadmin);
        Assert.Equal((HttpStatusCode.BadRequest, "TENANCY_VALIDATION_008"), (noConnection, noConnectionBody.GetProperty("code").GetString()));

        // 配好连接即待初始化；响应里没有连接串，平台库里存的是密文
        var connection = JsonSerializer.Serialize(_tenantDatabase.ConnectionString);
        var (configured, configuredBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:configure-database", $$"""{"isolationMode":"Database","connectionString":{{connection}},"databaseProvider":"sqlite"}""", superadmin);
        Assert.Equal(HttpStatusCode.OK, configured);
        Assert.Equal(("Database", "sqlite", "Pending"), (configuredBody.GetProperty("isolationMode").GetString(), configuredBody.GetProperty("databaseProvider").GetString(), configuredBody.GetProperty("databaseStatus").GetString()));
        Assert.False(configuredBody.TryGetProperty("connectionString", out _));
        Assert.Equal(0, Count(_database.ConnectionString, $"SELECT COUNT(*) FROM sys_tenant WHERE connection_string LIKE '%{_tenantDatabase.Path.Replace("'", "''", StringComparison.Ordinal)}%'"));

        // 独立库没就绪不能初始化管理员
        var (adminTooEarly, adminTooEarlyBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin);
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_014"), (adminTooEarly, adminTooEarlyBody.GetProperty("code").GetString()));

        // 独立库没就绪：这个租户的调用 503，这次调用的访问日志也不往这个库里写
        var writer = server.Services.GetRequiredService<AuditLogWriter>();
        var failedBefore = writer.FailedCount;
        var (pending, pendingBody) = await SendAsync(server, HttpMethod.Post, "/api/users:list", "{}", TestTokens.Issue("root", "iso", "admin"));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, RuntimeErrors.TenantDatabaseNotReady), (pending, pendingBody.GetProperty("code").GetString()));
        await writer.FlushAsync(CancellationToken.None);
        Assert.True(writer.FailedCount > failedBefore);
        Assert.Empty(Tables(_tenantDatabase.ConnectionString, "sys_access_log"));

        // 初始化：建库、只建租户库的表、登记台账；之后不能再改、也不用再初始化
        var (initialized, initializedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:initialize-database", "{}", superadmin);
        Assert.Equal(HttpStatusCode.OK, initialized);
        Assert.Equal("Ready", initializedBody.GetProperty("databaseStatus").GetString());
        Assert.Contains("sys_department", Tables(_tenantDatabase.ConnectionString, "sys_department"));
        Assert.Empty(Tables(_tenantDatabase.ConnectionString, "sys_user_session"));
        Assert.Equal(1, Count(_tenantDatabase.ConnectionString, "SELECT COUNT(*) FROM sys_version WHERE db_version IS NOT NULL"));
        // 版本管理列出独立库：按租户 ID 一行，台账取自它自己的库（SQLite 的平台库不跑升级执行器、没有台账行）
        var (_, versionsBody) = await SendAsync(server, HttpMethod.Post, "/api/versions:list", "{}", superadmin);
        Assert.Equal(["iso"], versionsBody.GetProperty("items").EnumerateArray().Select(static v => v.GetProperty("database").GetString()).ToList());
        var (isoVersion, isoVersionBody) = await SendAsync(server, HttpMethod.Get, "/api/versions/iso", null, superadmin);
        Assert.Equal(HttpStatusCode.OK, isoVersion);
        Assert.Equal((JsonValueKind.String, JsonValueKind.Null), (isoVersionBody.GetProperty("dbVersion").ValueKind, isoVersionBody.GetProperty("error").ValueKind));
        var (reconfigure, reconfigureBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:configure-database", """{"isolationMode":"Field"}""", superadmin);
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_013"), (reconfigure, reconfigureBody.GetProperty("code").GetString()));
        var (again, againBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:initialize-database", "{}", superadmin);
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_013"), (again, againBody.GetProperty("code").GetString()));

        // 初始化管理员、登录、建部门：部门落进租户自己的库，平台库里没有
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin)).Status);
        var admin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "iso")).GetProperty("accessToken").GetString()!;
        var (department, _) = await SendAsync(server, HttpMethod.Post, "/api/departments", """{"code":"ops","name":"Operations"}""", admin);
        Assert.Equal(HttpStatusCode.Created, department);
        var (tree, treeBody) = await SendAsync(server, HttpMethod.Get, "/api/departments:tree", null, admin);
        Assert.Equal(HttpStatusCode.OK, tree);
        Assert.Equal(["ops"], treeBody.GetProperty("items").EnumerateArray().Select(static d => d.GetProperty("department").GetProperty("code").GetString()).ToList());
        Assert.Equal(1, Count(_tenantDatabase.ConnectionString, "SELECT COUNT(*) FROM sys_department WHERE tenant_id = 'iso'"));
        Assert.Equal(0, Count(_database.ConnectionString, "SELECT COUNT(*) FROM sys_department WHERE tenant_id = 'iso'"));

        // 该租户的登录日志写进它自己的库
        await server.Services.GetRequiredService<DatabaseAuditTrail>().FlushAsync(CancellationToken.None);
        await writer.FlushAsync(CancellationToken.None);
        var tenantLogs = Tables(_tenantDatabase.ConnectionString, "sys_login_log").Sum(table => Count(_tenantDatabase.ConnectionString, $"SELECT COUNT(*) FROM \"{table}\" WHERE tenant_id = 'iso'"));
        var platformLogs = Tables(_database.ConnectionString, "sys_login_log").Sum(table => Count(_database.ConnectionString, $"SELECT COUNT(*) FROM \"{table}\" WHERE tenant_id = 'iso'"));
        Assert.True(tenantLogs > 0);
        Assert.Equal(0, platformLogs);

        // 停用之后，该租户的日志照样写进它自己的库（后台写入按租户目录绑定分片，不看租户是否启用）
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/tenants:suspend", $$"""{"ids":["{{isoId}}"]}""", superadmin)).Status);
        Assert.True(writer.Enqueue(new SysLoginLog { Id = Guid.CreateVersion7(), TenantId = "iso", OccurredAt = DateTime.UtcNow, TraceId = "suspended", Event = LoginEvent.Login }));
        await writer.FlushAsync(CancellationToken.None);
        var afterSuspend = Tables(_tenantDatabase.ConnectionString, "sys_login_log").Sum(table => Count(_tenantDatabase.ConnectionString, $"SELECT COUNT(*) FROM \"{table}\" WHERE tenant_id = 'iso'"));
        Assert.True(afterSuspend > tenantLogs);
    }

    [Fact]
    public async Task SharedTenant_WithData_CannotMoveToADedicatedDatabase()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterpriseId = await EditionsTests.EditionIdAsync(server, superadmin, "enterprise");
        async Task<string> CreateTenantAsync(string code)
        {
            var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"{{code}}","name":"{{code}}","editionId":"{{enterpriseId}}"}""", superadmin);
            Assert.True(created == HttpStatusCode.Created, createdBody.ToString());
            var id = createdBody.GetProperty("id").GetString()!;
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tenants/{id}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin)).Status);
            return id;
        }

        var connection = JsonSerializer.Serialize(_tenantDatabase.ConnectionString);
        Task<(HttpStatusCode Status, JsonElement Body)> ConfigureAsync(string id, string body) => SendAsync(server, HttpMethod.Post, $"/api/tenants/{id}:configure-database", body, superadmin);
        var dedicated = $$"""{"isolationMode":"Database","connectionString":{{connection}},"databaseProvider":"sqlite"}""";

        // 两家都初始化过管理员、登录过，共库里已有登录日志与系统通知；另一家（other）还建了部门
        var isoId = await CreateTenantAsync("iso");
        await CreateTenantAsync("other");
        var iso = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "iso")).GetProperty("accessToken").GetString()!;
        var other = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "other")).GetProperty("accessToken").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, "/api/departments", """{"code":"ops","name":"Operations"}""", other)).Status);
        await server.Services.GetRequiredService<AuditLogWriter>().FlushAsync(CancellationToken.None);
        Assert.True(Tables(_database.ConnectionString, "sys_login_log").Sum(table => Count(_database.ConnectionString, $"SELECT COUNT(*) FROM \"{table}\" WHERE tenant_id = 'iso'")) > 0);
        Assert.True(Count(_database.ConnectionString, "SELECT COUNT(*) FROM sys_notification WHERE tenant_id = 'iso'") > 0);

        // 自己没有业务数据：别家的数据与自己的日志、系统通知都不拦，能改过去也能改回来
        var (empty, emptyBody) = await ConfigureAsync(isoId, dedicated);
        Assert.True(empty == HttpStatusCode.OK, emptyBody.ToString());
        Assert.Equal(HttpStatusCode.OK, (await ConfigureAsync(isoId, """{"isolationMode":"Field"}""")).Status);

        // 建了部门就不能再改，写明是哪张表；租户仍是共库，部门照常看得到
        var (department, departmentBody) = await SendAsync(server, HttpMethod.Post, "/api/departments", """{"code":"ops","name":"Operations"}""", iso);
        Assert.Equal(HttpStatusCode.Created, department);
        var (refused, refusedBody) = await ConfigureAsync(isoId, dedicated);
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_019"), (refused, refusedBody.GetProperty("code").GetString()));
        Assert.Contains("sys_department", refusedBody.ToString(), StringComparison.Ordinal);
        Assert.Equal("Field", (await SendAsync(server, HttpMethod.Get, $"/api/tenants/{isoId}", null, superadmin)).Body.GetProperty("tenant").GetProperty("isolationMode").GetString());
        Assert.Single((await SendAsync(server, HttpMethod.Get, "/api/departments:tree", null, iso)).Body.GetProperty("items").EnumerateArray());

        // 删掉之后又可以改了：删除的行不算数据
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Delete, $"/api/departments?ids={departmentBody.GetProperty("id").GetString()}", null, iso)).Status);
        var (cleared, clearedBody) = await ConfigureAsync(isoId, dedicated);
        Assert.True(cleared == HttpStatusCode.OK, clearedBody.ToString());
    }

    [Fact]
    public async Task DedicatedDatabase_WhoseTableCannotBeCreated_IsMarkedFailed_AndCanBeRetried()
    {
        // 独立库里已有与租户表同名的索引（SQLite 的表与索引同一命名空间），建这张表必然失败，SqlSugar 把它按实体包成普通的 Exception
        Execute(_tenantDatabase.ConnectionString, "CREATE TABLE blocker (x INTEGER); CREATE INDEX sys_department ON blocker (x)");

        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterpriseId = await EditionsTests.EditionIdAsync(server, superadmin, "enterprise");
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"broken","name":"Broken","editionId":"{{enterpriseId}}"}""", superadmin);
        Assert.Equal(HttpStatusCode.Created, created);
        var brokenId = createdBody.GetProperty("id").GetString()!;
        var connection = JsonSerializer.Serialize(_tenantDatabase.ConnectionString);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tenants/{brokenId}:configure-database", $$"""{"isolationMode":"Database","connectionString":{{connection}},"databaseProvider":"sqlite"}""", superadmin)).Status);

        // 建表失败是 RUNTIME_UNAVAILABLE_005；经操作初始化照常返回，状态为失败、原因记在租户上
        var initialized = await server.Services.GetRequiredService<TenantSchemas>().InitializeAsync("broken", TestContext.Current.CancellationToken);
        Assert.Equal(RuntimeErrors.TenantDatabaseFailed, initialized.Error?.Code);
        var (failed, failedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{brokenId}:initialize-database", "{}", superadmin);
        Assert.Equal((HttpStatusCode.OK, "Failed"), (failed, failedBody.GetProperty("databaseStatus").GetString()));
        Assert.Contains("sys_department", failedBody.GetProperty("databaseError").GetString(), StringComparison.Ordinal);

        // 去掉同名索引后重试即就绪
        Execute(_tenantDatabase.ConnectionString, "DROP INDEX sys_department");
        var (retried, retriedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{brokenId}:initialize-database", "{}", superadmin);
        Assert.Equal((HttpStatusCode.OK, "Ready", JsonValueKind.Null), (retried, retriedBody.GetProperty("databaseStatus").GetString(), retriedBody.GetProperty("databaseError").ValueKind));
        Assert.Contains("sys_department", Tables(_tenantDatabase.ConnectionString, "sys_department"));
    }

    [Fact]
    public async Task ExportTasksOfADedicatedDatabase_AreMarkedFailedAndInterrupted_InThatDatabase()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterpriseId = await EditionsTests.EditionIdAsync(server, superadmin, "enterprise");
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"iso","name":"Isolated","editionId":"{{enterpriseId}}"}""", superadmin);
        Assert.Equal(HttpStatusCode.Created, created);
        var isoId = createdBody.GetProperty("id").GetString()!;
        var connection = JsonSerializer.Serialize(_tenantDatabase.ConnectionString);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:configure-database", $$"""{"isolationMode":"Database","connectionString":{{connection}},"databaseProvider":"sqlite"}""", superadmin)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tenants/{isoId}:initialize-database", "{}", superadmin)).Status);

        // 一个在排队，凭据已经用不了；一个执行到一半，跑它的进程早就不在了
        var scopes = server.Services.GetRequiredService<IServiceScopeFactory>();
        SysExportTask Row(ExportTaskStatus status, DateTimeOffset heartbeat) => new() { Id = Guid.NewGuid(), TenantId = "iso", BusinessType = "users.list", TaskName = "e", RequesterId = Guid.NewGuid(), Status = status, HeartbeatAt = heartbeat };
        SysExportTask[] tasks = [Row(ExportTaskStatus.Pending, DateTimeOffset.UtcNow), Row(ExportTaskStatus.Processing, DateTimeOffset.UtcNow - FileTaskHeartbeat.Expiry - TimeSpan.FromMinutes(1))];
        await StoreScope.InSideAsync(scopes, "iso", (services, ct) => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysExportTask)).Insertable(tasks).ExecuteCommandAsync(ct), TestContext.Current.CancellationToken);
        Assert.Equal(0, Count(_database.ConnectionString, "SELECT COUNT(*) FROM sys_export_task"));

        // 执行失败的记进它自己的库，不停在排队或执行中
        Assert.True(server.Services.GetRequiredService<FileTaskJobs<ExportJob>>().Enqueue(new ExportJob(tasks[0].Id, "iso", "e", tasks[0].RequesterId, null, new AuthenticationCredential("Bearer", "expired"))));
        var failed = await ReadAsync(tasks[0].Id);
        for (var attempt = 0; attempt < 100 && failed.Status != ExportTaskStatus.Failed; attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            failed = await ReadAsync(tasks[0].Id);
        }

        Assert.Equal(ExportTaskStatus.Failed, failed.Status);
        Assert.False(string.IsNullOrEmpty(failed.ErrorMessage));

        // 收拾中断的任务时，独立库也收拾到
        await server.Services.GetRequiredService<ExportRunner>().InterruptLeftoversAsync(TestContext.Current.CancellationToken);
        var interrupted = await ReadAsync(tasks[1].Id);
        Assert.Equal((ExportTaskStatus.Failed, "interrupted"), (interrupted.Status, interrupted.ErrorMessage));

        Task<SysExportTask> ReadAsync(Guid id)
            => StoreScope.InSideAsync(scopes, "iso", (services, ct) => services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysExportTask)).Queryable<SysExportTask>().ClearFilter().Where(t => t.Id == id).FirstAsync(ct), TestContext.Current.CancellationToken);
    }
}
