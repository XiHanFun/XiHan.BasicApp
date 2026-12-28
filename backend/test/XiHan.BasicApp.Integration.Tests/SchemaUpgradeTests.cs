// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using SqlSugar;
using XiHan.BasicApp.Host;
using XiHan.BasicApp.Host.Commands;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Hosting.CommandLine;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证结构升级：按实体建表、版本脚本与升级锁
/// </summary>
/// <remarks>
/// 新库由升级执行器按实体建出全部表，与框架 InitTables 建出的结构一致（PostgreSQL 上逐表比对），登记为当前结构版本；同一应用版本重跑不再建表；
/// 比台账新的、本库类型的脚本先于建表补列执行，成功与失败都记进升级记录，失败即停；台账显示别的节点正在升级时进入维护模式
/// </remarks>
public sealed class SchemaUpgradeTests
{
    private const string Baseline = "6.0.0";

    [Fact]
    public async Task UpgradeCommand_BuildsAnEmptyDatabase_WithoutStartingTheApp()
    {
        await using var database = await PostgresDatabase.CreateAsync(PostgresDatabase.RequireServer(), "xihan_basicapp_test_schema_command");
        IEnumerable<KeyValuePair<string, string?>> settings = [new("XiHan:Persistence:SqlSugar:InitTables", "false"), new(SchemaOptions.ConfigurationSection + ":Directory", NoScripts())];
        await using var app = Create(database.ConnectionString, DatabaseProviders.PostgreSql, settings, commands: true);

        // 空库上启动应用会失败（Feature 启动就要读写自己的表），所以这条命令不启动
        Assert.True(SchemaCommand.IsUpgrade(["schema", "upgrade"]));
        Assert.False(SchemaCommand.IsUpgrade(["schema"]));
        Assert.False(SchemaCommand.IsUpgrade(["seed", "upgrade"]));
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await SchemaCommand.UpgradeBeforeStartAsync(app.Services, output, error, TestContext.Current.CancellationToken);
        Assert.True(exitCode == CommandLineExitCodes.Success, error.ToString());
        var report = JsonElement.Parse(output.ToString());
        Assert.Equal(JsonValueKind.Null, report.GetProperty("from").ValueKind);
        Assert.Equal(Baseline, report.GetProperty("to").GetString());
        Assert.Equal($"{Baseline}/{SysMigrationHistory.OrmSync}", Assert.Single(report.GetProperty("applied").EnumerateArray()).GetString());
        Assert.Equal(0, report.GetProperty("failures").GetArrayLength());

        // schema plan：升完之后平台库没有要做的
        Assert.True(SchemaCommand.IsBeforeStart(["schema", "plan"]));
        using var planOutput = new StringWriter();
        Assert.Equal(CommandLineExitCodes.Success, await SchemaCommand.RunBeforeStartAsync(["schema", "plan"], app.Services, planOutput, error, TestContext.Current.CancellationToken));
        var plan = Assert.Single(JsonElement.Parse(planOutput.ToString()).GetProperty("plans").EnumerateArray());
        Assert.Equal(SchemaUpgrader.PlatformDatabase, plan.GetProperty("database").GetString());
        Assert.Equal(Baseline, plan.GetProperty("from").GetString());
        Assert.Equal(0, plan.GetProperty("scripts").GetArrayLength());
        Assert.Equal(0, plan.GetProperty("tables").GetArrayLength());

        // 升级之后同一个库能正常启动，表都在（还没执行种子，登录是账号不存在）
        await using var server = await BasicAppTestServer.StartAsync(database.ConnectionString, DatabaseProviders.PostgreSql, settings);
        var (login, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", """{"userName":"superadmin","password":"SuperAdmin@123"}"""));
        Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
    }

    [Fact]
    public async Task UpgradeCommand_ReportsAMissingDatabase_AsACommandFailure()
    {
        var missing = new NpgsqlConnectionStringBuilder(PostgresDatabase.RequireServer()) { Database = $"xihan_basicapp_test_missing_{Guid.NewGuid():N}" }.ConnectionString;
        await using var app = Create(missing, DatabaseProviders.PostgreSql, [new("XiHan:Persistence:SqlSugar:InitTables", "false")], commands: true);

        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await SchemaCommand.UpgradeBeforeStartAsync(app.Services, output, error, TestContext.Current.CancellationToken);

        Assert.NotEqual(CommandLineExitCodes.Success, exitCode);
        Assert.Empty(output.ToString());
        Assert.Equal("RUNTIME_UNAVAILABLE_001", JsonElement.Parse(error.ToString()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task UpgradeCommand_CreatesAMissingDatabase_WhenCreateDatabaseIsOn()
    {
        await using var database = PostgresDatabase.Reserve(PostgresDatabase.RequireServer(), "xihan_basicapp_test_schema_create");
        IEnumerable<KeyValuePair<string, string?>> settings =
        [
            new("XiHan:Persistence:SqlSugar:InitTables", "false"),
            new(SchemaOptions.ConfigurationSection + ":Directory", NoScripts()),
            new(SchemaOptions.ConfigurationSection + ":CreateDatabase", "true"),
        ];
        await using var app = Create(database.ConnectionString, DatabaseProviders.PostgreSql, settings, commands: true);

        // 库不存在：先建库，再按实体建表
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await SchemaCommand.UpgradeBeforeStartAsync(app.Services, output, error, TestContext.Current.CancellationToken);
        Assert.True(exitCode == CommandLineExitCodes.Success, error.ToString());
        Assert.Equal($"{Baseline}/{SysMigrationHistory.OrmSync}", Assert.Single(JsonElement.Parse(output.ToString()).GetProperty("applied").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task MissingMySqlDatabase_IsCreatedWithUtf8mb4_WhateverTheConnectionStringSays()
    {
        // 连接串里没写 CharSet：建出来的库照样要存得下表情
        await using var database = ExternalDatabase.Reserve("MySql");
        Assert.DoesNotContain("utf8mb4", database.ConnectionString, StringComparison.OrdinalIgnoreCase);
        IEnumerable<KeyValuePair<string, string?>> settings =
        [
            new("XiHan:Persistence:SqlSugar:InitTables", "false"),
            new(SchemaOptions.ConfigurationSection + ":Directory", NoScripts()),
            new(SchemaOptions.ConfigurationSection + ":CreateDatabase", "true"),
        ];
        await using var app = Create(database.ConnectionString, DatabaseProviders.MySql, settings, commands: true);
        using var output = new StringWriter();
        using var error = new StringWriter();
        var exitCode = await SchemaCommand.UpgradeBeforeStartAsync(app.Services, output, error, TestContext.Current.CancellationToken);
        Assert.True(exitCode == CommandLineExitCodes.Success, error.ToString());

        using var client = new SqlSugarClient(new ConnectionConfig { DbType = DbType.MySql, ConnectionString = database.ConnectionString, IsAutoCloseConnection = true });
        Assert.Equal("utf8mb4", await client.Ado.GetStringAsync("SELECT default_character_set_name FROM information_schema.schemata WHERE schema_name = DATABASE()"));
        Assert.Equal(["utf8mb4"], await client.Ado.SqlQueryAsync<string>("SELECT DISTINCT character_set_name FROM information_schema.columns WHERE table_schema = DATABASE() AND character_set_name IS NOT NULL"));
    }

    [Fact]
    public async Task Upgrader_BuildsTheSameTablesAsInitTables_AndSyncsOncePerAppVersion()
    {
        var server = PostgresDatabase.RequireServer();

        // 框架 InitTables 建的库（启动即建表）；写明开关，不用模板库的克隆
        await using var initTables = await PostgresDatabase.CreateAsync(server, "xihan_basicapp_test_inittables");
        await using (await BasicAppTestServer.StartAsync(initTables.ConnectionString, DatabaseProviders.PostgreSql, [new("XiHan:Persistence:SqlSugar:InitTables", "true")]))
        {
        }

        var expected = await PostgresSchemaSnapshot.ReadAsync(initTables.ConnectionString);

        // 升级执行器建的库：开始监听之前执行升级，与宿主的启动顺序一致
        await using var upgraded = await PostgresDatabase.CreateAsync(server, "xihan_basicapp_test_upgraded");
        await using var app = Create(upgraded.ConnectionString, DatabaseProviders.PostgreSql, [new("XiHan:Persistence:SqlSugar:InitTables", "false"), new(SchemaOptions.ConfigurationSection + ":Directory", NoScripts())]);
        var upgrader = app.Services.GetRequiredService<SchemaUpgrader>();
        var first = (await upgrader.UpgradeAsync(TestContext.Current.CancellationToken)).ValueOrThrow();
        Assert.Null(first.From);
        Assert.Equal(Baseline, first.To);
        Assert.Equal([$"{Baseline}/{SysMigrationHistory.OrmSync}"], first.Applied);

        // 同一应用版本再升一次：不再逐表核对
        var again = (await upgrader.UpgradeAsync(TestContext.Current.CancellationToken)).ValueOrThrow();
        Assert.Equal(Baseline, again.From);
        Assert.Empty(again.Applied);

        var actual = await PostgresSchemaSnapshot.ReadAsync(upgraded.ConnectionString);
        var differences = expected.Differences(actual);
        Assert.True(differences.Count == 0, "Upgrader differs from InitTables:" + Environment.NewLine + string.Join(Environment.NewLine, differences));

        using var client = new SqlSugarClient(new ConnectionConfig { DbType = DbType.PostgreSQL, ConnectionString = upgraded.ConnectionString, IsAutoCloseConnection = true });
        Assert.Equal([SysMigrationHistory.OrmSync], await client.Ado.SqlQueryAsync<string>("SELECT script_name FROM sys_migration_history WHERE success ORDER BY executed_at"));
        Assert.Equal(Baseline, await client.Ado.SqlQuerySingleAsync<string>("SELECT db_version FROM sys_version"));

        // 建好的库能正常启动（调度、发件箱等 Provider 的表都在）；台账显示别的节点正在升级时进入维护模式：接口 503、健康检查照常
        await client.Ado.ExecuteCommandAsync("UPDATE sys_version SET is_upgrading = TRUE, upgrade_node = 'other-node', upgrade_started_at = now()");
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var http = app.GetTestServer().CreateClient();
        var status = HttpStatusCode.OK;
        for (var attempt = 0; attempt < 50 && status != HttpStatusCode.ServiceUnavailable; attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
            status = (await http.GetAsync(new Uri(BasicAppTestServer.ApiPrefix + "/auth:login-config", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.ServiceUnavailable, status);
        Assert.NotEqual(HttpStatusCode.ServiceUnavailable, (await http.GetAsync(new Uri("/health/live", UriKind.Relative), TestContext.Current.CancellationToken)).StatusCode);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Upgrader_OnlyAddsTablesAndColumns_LeavingExistingColumnsAlone()
    {
        await using var database = await PostgresDatabase.CreateAsync(PostgresDatabase.RequireServer(), "xihan_basicapp_test_schema_additive");
        var directory = EmptyDirectory();
        try
        {
            await using (var created = Create(database.ConnectionString, DatabaseProviders.PostgreSql, [new("XiHan:Persistence:SqlSugar:InitTables", "false"), new(SchemaOptions.ConfigurationSection + ":Directory", directory)]))
            {
                (await created.Services.GetRequiredService<SchemaUpgrader>().UpgradeAsync(TestContext.Current.CancellationToken)).ValueOrThrow();
            }

            // 实体里没有的列、长度与可空跟实体不一致的列，补表补列之后原样保留（SqlSugar 缺省会删列、改列）
            using var client = new SqlSugarClient(new ConnectionConfig { DbType = DbType.PostgreSQL, ConnectionString = database.ConnectionString, IsAutoCloseConnection = true });
            await client.Ado.ExecuteCommandAsync("ALTER TABLE sys_config ADD COLUMN legacy_note varchar(10); ALTER TABLE sys_config ALTER COLUMN name TYPE varchar(600); ALTER TABLE sys_config ALTER COLUMN name DROP NOT NULL; DROP TABLE sys_dict_item");
            Script(directory, "6.0.1/postgresql/0001-noop.sql", "SELECT 1;");
            await using var app = Create(database.ConnectionString, DatabaseProviders.PostgreSql, [new("XiHan:Persistence:SqlSugar:InitTables", "false"), new(SchemaOptions.ConfigurationSection + ":Directory", directory)]);
            var upgraded = (await app.Services.GetRequiredService<SchemaUpgrader>().UpgradeAsync(TestContext.Current.CancellationToken)).ValueOrThrow();
            Assert.Equal(["6.0.1/postgresql/0001-noop.sql", $"6.0.1/{SysMigrationHistory.OrmSync}"], upgraded.Applied);

            const string Columns = "SELECT column_name || ' ' || COALESCE(character_maximum_length::text, '') || ' ' || is_nullable FROM information_schema.columns WHERE table_schema = current_schema() AND table_name = 'sys_config' AND column_name IN ('legacy_note', 'name') ORDER BY column_name";
            Assert.Equal(["legacy_note 10 YES", "name 600 YES"], await client.Ado.SqlQueryAsync<string>(Columns));
            Assert.Equal(1, await client.Ado.GetIntAsync("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = current_schema() AND table_name = 'sys_dict_item'"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Upgrader_OnSqlServer_TurnsOnSnapshotReadsForAnEmptyDatabase_AndRejectsATabledOneWithout()
    {
        Assert.SkipWhen(string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("XIHAN_TEST_SQLSERVER")), "XIHAN_TEST_SQLSERVER is not set.");
        IEnumerable<KeyValuePair<string, string?>> settings = [new("XiHan:Persistence:SqlSugar:InitTables", "false"), new(SchemaOptions.ConfigurationSection + ":Directory", NoScripts())];
        const string Snapshot = "SELECT CAST(is_read_committed_snapshot_on AS int) FROM sys.databases WHERE name = DB_NAME()";

        // 还没有表的库：升级先打开快照读再建表
        await using var empty = ExternalDatabase.CreateRequired(DatabaseProviders.SqlServer);
        empty.Execute("ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT OFF WITH ROLLBACK IMMEDIATE");
        await using (var app = Create(empty.ConnectionString, DatabaseProviders.SqlServer, settings))
        {
            (await app.Services.GetRequiredService<SchemaUpgrader>().UpgradeAsync(TestContext.Current.CancellationToken)).ValueOrThrow();
        }

        using (var client = new SqlSugarClient(new ConnectionConfig { DbType = DbType.SqlServer, ConnectionString = empty.ConnectionString, IsAutoCloseConnection = true }))
        {
            Assert.Equal(1, await client.Ado.GetIntAsync(Snapshot));
        }

        // 已有表的库不替它改：升级失败，消息里带要执行的语句
        await using var tabled = ExternalDatabase.CreateRequired(DatabaseProviders.SqlServer);
        tabled.Execute("ALTER DATABASE CURRENT SET READ_COMMITTED_SNAPSHOT OFF WITH ROLLBACK IMMEDIATE", "CREATE TABLE legacy_note (id int PRIMARY KEY)");
        await using var rejected = Create(tabled.ConnectionString, DatabaseProviders.SqlServer, settings);
        var failed = await rejected.Services.GetRequiredService<SchemaUpgrader>().UpgradeAsync(TestContext.Current.CancellationToken);
        Assert.Equal(RuntimeErrors.SchemaUpgradeFailed, failed.Error?.Code);
        Assert.Contains("SET READ_COMMITTED_SNAPSHOT ON", failed.Error!.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upgrader_RunsPendingScriptsOfItsDatabaseType_BeforeSyncing_AndStopsAtAFailure()
    {
        using var database = new SqliteDatabase();
        var directory = EmptyDirectory();
        try
        {
            // 新库：按实体建表，登记为最早的结构版本
            var created = await UpgradeAsync(database, directory);
            Assert.Equal([$"{Baseline}/{SysMigrationHistory.OrmSync}"], created.ValueOrThrow().Applied);

            // 6.0.1 带 SQLite 与 PostgreSQL 的脚本：只执行本库类型的平台脚本（租户脚本留给独立库），再补表补列
            Script(directory, "6.0.1/sqlite/0001-marker.sql", "CREATE TABLE IF NOT EXISTS demo_marker (id INTEGER PRIMARY KEY);");
            Script(directory, "6.0.1/sqlite/tenant/0001-tenant.sql", "THIS IS NOT SQL;");
            Script(directory, "6.0.1/postgresql/0001-marker.sql", "THIS IS NOT SQL EITHER;");
            var upgraded = (await UpgradeAsync(database, directory)).ValueOrThrow();
            Assert.Equal(Baseline, upgraded.From);
            Assert.Equal("6.0.1", upgraded.To);
            Assert.Equal(["6.0.1/sqlite/0001-marker.sql", $"6.0.1/{SysMigrationHistory.OrmSync}"], upgraded.Applied);
            Assert.Empty((await UpgradeAsync(database, directory)).ValueOrThrow().Applied);

            // 失败的脚本：升级失败、记下失败与原因，台账停在上一个版本
            Script(directory, "6.0.2/sqlite/0001-broken.sql", "THIS IS NOT SQL;");
            var failed = await UpgradeAsync(database, directory);
            Assert.Equal(RuntimeErrors.SchemaUpgradeFailed, failed.Error?.Code);

            using var client = new SqlSugarClient(new ConnectionConfig { DbType = DbType.Sqlite, ConnectionString = database.ConnectionString, IsAutoCloseConnection = true });
            Assert.Equal(1, await client.Ado.GetIntAsync("SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'demo_marker'"));
            Assert.Equal("6.0.1", await client.Ado.SqlQuerySingleAsync<string>("SELECT db_version FROM sys_version"));
            var history = (await client.Ado.GetDataTableAsync("SELECT version, script_name, success, error_message FROM sys_migration_history ORDER BY rowid")).Rows.Cast<System.Data.DataRow>().ToList();
            Assert.Equal([SysMigrationHistory.OrmSync, "sqlite/0001-marker.sql", SysMigrationHistory.OrmSync, "sqlite/0001-broken.sql"], history.Select(static r => (string)r["script_name"]));
            var broken = history[^1];
            Assert.Equal(0L, Convert.ToInt64(broken["success"], System.Globalization.CultureInfo.InvariantCulture));
            Assert.Equal("6.0.2", broken["version"]);
            Assert.False(string.IsNullOrEmpty(broken["error_message"] as string));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData("PostgreSql", "postgresql")]
    [InlineData("MySql", "mysql")]
    [InlineData("SqlServer", "sqlserver")]
    public async Task MessageTemplateLanguageScript_BackfillsTheLanguage_AndCanRunAgain(string databaseType, string provider)
    {
        await using var database = ExternalDatabase.Create(databaseType);
        // 加语言之前的样子：同一侧、同一渠道内编码唯一
        const string OldIndex = "ux_sys_message_template_owner_tenant_id_channel_code";
        database.Execute(
            "CREATE TABLE sys_message_template (id int PRIMARY KEY, owner_tenant_id varchar(64) NOT NULL, channel int NOT NULL, code varchar(64) NOT NULL)",
            $"CREATE UNIQUE INDEX {OldIndex} ON sys_message_template (owner_tenant_id, channel, code)",
            "INSERT INTO sys_message_template (id, owner_tenant_id, channel, code) VALUES (1, 'platform', 1, 'welcome')",
            "INSERT INTO sys_message_template (id, owner_tenant_id, channel, code) VALUES (2, 'platform', 8, 'notice')");

        // 前一个脚本成功、后一个失败时整个版本会重跑，所以要能连跑两遍
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Schema", "6.8.0", provider, "0001-message-template-language.sql"), TestContext.Current.CancellationToken);
        database.Execute(script, script);

        using var client = new SqlSugarClient(new ConnectionConfig { DbType = DatabaseProviders.Parse(provider), ConnectionString = database.ConnectionString, IsAutoCloseConnection = true });
        Assert.Equal(["", "zh-CN"], (await client.Ado.SqlQueryAsync<string>("SELECT language FROM sys_message_template ORDER BY id")).Select(static l => l ?? "null"));
        Assert.False(client.DbMaintenance.GetColumnInfosByTableName("sys_message_template", false).Single(static c => c.DbColumnName == "language").IsNullable);
        Assert.False(client.DbMaintenance.IsAnyIndex(OldIndex));
        // 旧索引没了，同一个编码能再加一种语言
        database.Execute("INSERT INTO sys_message_template (id, owner_tenant_id, channel, code, language) VALUES (3, 'platform', 8, 'notice', 'en-US')");
    }

    [Theory]
    [InlineData("PostgreSql", "postgresql", "boolean")]
    [InlineData("MySql", "mysql", "tinyint(1)")]
    [InlineData("SqlServer", "sqlserver", "bit")]
    public async Task MessageTemplateContentFormatScript_KeepsWhatWasHtml_AndCanRunAgain(string databaseType, string provider, string flag)
    {
        await using var database = ExternalDatabase.Create(databaseType);
        // 换字段之前的样子：是否 HTML 一列；SQL Server 上加过缺省值约束的列要先去约束才删得掉
        const string Old = "地址：{{ip}}";
        var text = provider == "sqlserver" ? "nvarchar(400)" : "varchar(400)";
        var n = provider == "sqlserver" ? "N" : "";
        string Row(int id, string owner, int channel, string code, string html, string modified) => $"INSERT INTO sys_message_template (id, owner_tenant_id, channel, code, content, is_html, modified_at) VALUES ({id}, '{owner}', {channel}, '{code}', {n}'{Old}', {html}, {modified})";
        var (yes, no) = provider == "postgresql" ? ("TRUE", "FALSE") : ("1", "0");
        database.Execute(
            $"CREATE TABLE sys_message_template (id int PRIMARY KEY, owner_tenant_id varchar(64) NOT NULL, channel int NOT NULL, code varchar(64) NOT NULL, content {text} NOT NULL, is_html {flag} DEFAULT {no} NOT NULL, modified_at date NULL)",
            Row(1, "platform", 1, "welcome", no, "NULL"),
            Row(2, "platform", 2, "welcome", yes, "NULL"),
            Row(3, "contoso", 2, "welcome", no, "NULL"),
            Row(4, "platform", 4, "welcome", no, "NULL"),
            Row(5, "platform", 8, "auth-login-ban", no, "NULL"),
            Row(6, "platform", 8, "auth-login-ban", no, "'2026-12-01'"));

        // 前一个脚本成功、后一个失败时整个版本会重跑，所以要能连跑两遍
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Schema", "6.10.0", provider, "0001-message-template-content-format.sql"), TestContext.Current.CancellationToken);
        database.Execute(script, script);

        using var client = new SqlSugarClient(new ConnectionConfig { DbType = DatabaseProviders.Parse(provider), ConnectionString = database.ConnectionString, IsAutoCloseConnection = true });
        Assert.Equal([1, 3, 1, 1, 2, 2], await client.Ado.SqlQueryAsync<int>("SELECT content_format FROM sys_message_template ORDER BY id"));
        // 内置的封禁告警没改过的才换成等宽字，运营改过的不动
        Assert.Equal([Old, Old, Old, Old, "地址：`{{ip}}`", Old], await client.Ado.SqlQueryAsync<string>("SELECT content FROM sys_message_template ORDER BY id"));
        var columns = client.DbMaintenance.GetColumnInfosByTableName("sys_message_template", false);
        Assert.False(columns.Single(static c => c.DbColumnName == "content_format").IsNullable);
        Assert.DoesNotContain(columns, static c => c.DbColumnName == "is_html");

        // 先按实体补过列的库：旧列已没了、值是 0，按渠道的缺省补上；已选好的不动
        database.Execute("UPDATE sys_message_template SET content_format = CASE id WHEN 4 THEN 3 ELSE 0 END", script);
        Assert.Equal([1, 3, 3, 3, 2, 2], await client.Ado.SqlQueryAsync<int>("SELECT content_format FROM sys_message_template ORDER BY id"));
    }

    [Theory]
    [InlineData("PostgreSql", "postgresql")]
    [InlineData("MySql", "mysql")]
    [InlineData("SqlServer", "sqlserver")]
    public async Task MessageTemplateCodesScript_DeletesTheOldTemplates_AndCanRunAgain(string databaseType, string provider)
    {
        await using var database = ExternalDatabase.Create(databaseType);
        static string Row(int id, string owner, string code, int channel, string language) => $"INSERT INTO sys_message_template (id, owner_tenant_id, code, channel, language) VALUES ({id}, '{owner}', '{code}', {channel}, '{language}')";
        database.Execute(
            "CREATE TABLE sys_message_template (id int PRIMARY KEY, owner_tenant_id varchar(64) NOT NULL, code varchar(64) NOT NULL, channel int NOT NULL, language varchar(16) NOT NULL)",
            Row(1, "platform", "notification-bot", 8, "zh-CN"),
            Row(2, "platform", "auth-email-login-code", 2, string.Empty),
            Row(3, "contoso", "notification-sms", 4, string.Empty),
            Row(4, "platform", "email-login-code", 2, "en-US"),
            Row(5, "contoso", "order-shipped", 2, string.Empty),
            Row(6, "contoso", "order-shipped", 4, string.Empty),
            Row(7, "contoso", "order-shipped", 1, string.Empty));

        // 整个版本会重跑，所以要能连跑两遍
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Schema", "6.10.1", provider, "0001-message-template-codes.sql"), TestContext.Current.CancellationToken);
        database.Execute(script, script);

        // 旧编码的不分平台与租户都删掉；新编码的与自己另起编码的留着，邮件与短信没有语言的算作简体中文，站内通知仍不分语言
        using var client = new SqlSugarClient(new ConnectionConfig { DbType = DatabaseProviders.Parse(provider), ConnectionString = database.ConnectionString, IsAutoCloseConnection = true });
        Assert.Equal([4, 5, 6, 7], await client.Ado.SqlQueryAsync<int>("SELECT id FROM sys_message_template ORDER BY id"));
        Assert.Equal(["en-US", "zh-CN", "zh-CN", string.Empty], await client.Ado.SqlQueryAsync<string>("SELECT language FROM sys_message_template ORDER BY id"));
    }

    [Fact]
    public void Scripts_AreDiscoveredByVersionAndDatabaseType_AndBadDirectoriesFail()
    {
        var root = EmptyDirectory();
        try
        {
            Assert.Empty(SchemaScripts.Discover(Path.Combine(root, "missing"), DatabaseProviders.PostgreSql).ValueOrThrow());
            Assert.Equal(new Version(6, 0, 0), SchemaScripts.Current([]));

            Script(root, "6.0.10/postgresql/0001-c.sql", "SELECT 1;");
            Script(root, "6.0.2/postgresql/0002-b.sql", "SELECT 1;");
            Script(root, "6.0.2/postgresql/0001-a.sql", "SELECT 1;");
            Script(root, "6.0.2/postgresql/tenant/0001-t.sql", "SELECT 1;");
            Script(root, "6.0.2/mysql/0001-m.sql", "SELECT 1;");
            var versions = SchemaScripts.Discover(root, DatabaseProviders.PostgreSql).ValueOrThrow();
            Assert.Equal(["6.0.2", "6.0.10"], versions.Select(static v => v.Name));
            Assert.Equal(["0001-a.sql", "0002-b.sql"], versions[0].Files.Select(Path.GetFileName));
            Assert.Equal(["0001-t.sql"], versions[0].TenantFiles.Select(Path.GetFileName));
            Assert.Equal(new Version(6, 0, 10), SchemaScripts.Current(versions));
            Assert.All(SchemaScripts.Discover(root, DatabaseProviders.Oracle).ValueOrThrow(), static v => Assert.Empty(v.Files));

            // 脚本没放进库类型目录、库类型写错、目录名不是版本：都报错，不跳过
            Script(root, "6.0.3/0001-loose.sql", "SELECT 1;");
            Assert.Equal(RuntimeErrors.SchemaScriptsInvalid, SchemaScripts.Discover(root, DatabaseProviders.PostgreSql).Error!.Code);
            File.Delete(Path.Combine(root, "6.0.3", "0001-loose.sql"));
            Script(root, "6.0.3/postgres/0001-typo.sql", "SELECT 1;");
            Assert.Equal(RuntimeErrors.SchemaScriptsInvalid, SchemaScripts.Discover(root, DatabaseProviders.PostgreSql).Error!.Code);
            Directory.Delete(Path.Combine(root, "6.0.3"), recursive: true);
            Directory.CreateDirectory(Path.Combine(root, "next"));
            Assert.Equal(RuntimeErrors.SchemaScriptsInvalid, SchemaScripts.Discover(root, DatabaseProviders.PostgreSql).Error!.Code);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Theory]
    [InlineData("99.0.0")]
    [InlineData("unknown")]
    public async Task PlanAndUpgrade_BothRefuseALedgerThisAppCannotUpgrade(string ledger)
    {
        using var database = new SqliteDatabase();
        Assert.True((await UpgradeAsync(database, NoScripts())).IsSuccess);
        using (var client = new SqlSugarClient(new ConnectionConfig { DbType = DbType.Sqlite, ConnectionString = database.ConnectionString, IsAutoCloseConnection = true }))
        {
            await client.Ado.ExecuteCommandAsync("UPDATE sys_version SET db_version = @ledger", new { ledger });
        }

        // 预览不能看着没有要做的：照着它启动，升级会拒绝这个库
        await using var app = Create(database.ConnectionString, DatabaseProviders.Sqlite, [new("XiHan:Persistence:SqlSugar:InitTables", "false"), new(SchemaOptions.ConfigurationSection + ":Directory", NoScripts())]);
        var upgrader = app.Services.GetRequiredService<SchemaUpgrader>();
        Assert.Equal(RuntimeErrors.SchemaNewerThanApp, (await upgrader.PlanAsync(SchemaUpgrader.PlatformDatabase, TestContext.Current.CancellationToken)).Error?.Code);
        Assert.Equal(RuntimeErrors.SchemaNewerThanApp, (await upgrader.UpgradeAsync(TestContext.Current.CancellationToken)).Error?.Code);
    }

    private static async Task<XiHan.Framework.Primitives.Result<SchemaUpgradeReport>> UpgradeAsync(SqliteDatabase database, string directory)
    {
        await using var app = Create(database.ConnectionString, DatabaseProviders.Sqlite, [new("XiHan:Persistence:SqlSugar:InitTables", "false"), new(SchemaOptions.ConfigurationSection + ":Directory", directory)]);
        return await app.Services.GetRequiredService<SchemaUpgrader>().UpgradeAsync(TestContext.Current.CancellationToken);
    }

    private static WebApplication Create(string connectionString, string provider, IEnumerable<KeyValuePair<string, string?>> settings, bool commands = false)
        => BasicAppHost.Create([], builder =>
        {
            builder.WebHost.UseTestServer();
            if (commands)
            {
                builder.Services.AddBasicAppCommands();
            }

            LocalHostSettings.Exclude(builder.Configuration);
            builder.Configuration.AddInMemoryCollection(BasicAppTestServer.Settings(connectionString, provider));
            builder.Configuration.AddInMemoryCollection(settings);
        });

    /// <summary>
    /// 不存在的脚本目录：没有脚本
    /// </summary>
    private static string NoScripts() => Path.Combine(Path.GetTempPath(), "xihan-schema-none-" + Guid.NewGuid().ToString("N"));

    private static string EmptyDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "xihan-schema-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }

    private static void Script(string root, string relative, string sql)
    {
        var path = Path.Combine(root, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, sql);
    }
}
