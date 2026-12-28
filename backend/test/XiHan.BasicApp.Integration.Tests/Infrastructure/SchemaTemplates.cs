// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Data.Common;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.SqlSugar;

[assembly: AssemblyFixture(typeof(SchemaTemplates))]

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 建好全部表的模板库
/// </summary>
/// <remarks>
/// 每个用例都在新库上起宿主，逐个按实体建两百来张表占了用例的大半时间（SQL Server 上二十多秒）。这里每种库、每个测试进程只建一次，之后的空库都从它克隆：
/// SQLite 复制文件，PostgreSQL 用 <c>CREATE DATABASE … TEMPLATE</c>，SQL Server 还原备份，MySQL 逐表 <c>CREATE TABLE … LIKE</c>
/// 模板由宿主的真实装配按同一份实体清单、同一个建表入口建出，表结构与宿主自己建的一样；用例另外登记的实体由 <see cref="CreateMissingAsync"/> 补建
/// 只克隆测试自己起了临时名字的空库；已有表的库、Oracle 与自己写了 <c>InitTables</c> 的用例照旧由宿主逐表建。建表与升级本身由 <c>SchemaUpgradeTests</c> 等在真正的空库上验证
/// 作为程序集夹具登记，只为在全部用例跑完后删掉模板
/// </remarks>
public sealed partial class SchemaTemplates : IAsyncDisposable
{
    private static readonly ConcurrentDictionary<DbType, Lazy<Task<Template>>> _templates = new();

    // 一个库只在第一次起宿主时克隆，同库再起宿主（重启、多实例）沿用当时的结论
    private static readonly ConcurrentDictionary<string, Lazy<Task<bool>>> _clones = new(StringComparer.Ordinal);

    /// <summary>
    /// 把一个空的临时库换成模板的克隆
    /// </summary>
    /// <param name="connectionString">要起宿主的库</param>
    /// <param name="provider">库类型名</param>
    /// <returns>表已经齐了为 <see langword="true"/>；不能克隆、要宿主自己建表为 <see langword="false"/></returns>
    public static Task<bool> TryCloneAsync(string connectionString, string provider)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(provider);
        var type = DatabaseProviders.Parse(provider);
        var name = NameOf(type, connectionString);
        // 名字不是测试起的临时名就不碰它：克隆会先删掉原来的库
        return type is DbType.Oracle || !TemporaryName().IsMatch(name)
            ? Task.FromResult(false)
            : _clones.GetOrAdd($"{type}:{name}", _ => new Lazy<Task<bool>>(() => CloneAsync(type, provider, connectionString, name))).Value;
    }

    /// <summary>
    /// 给克隆出来的库补建模板里没有的表
    /// </summary>
    /// <remarks>
    /// 用例可以另外登记实体（示例实体、一致性套件的实体），在宿主启动之前建好
    /// </remarks>
    /// <param name="app">装配好、还没启动的宿主</param>
    /// <param name="provider">库类型名</param>
    public static async Task CreateMissingAsync(WebApplication app, string provider)
    {
        ArgumentNullException.ThrowIfNull(app);
        var template = await _templates[DatabaseProviders.Parse(provider)].Value;
        var missing = app.Services.GetRequiredService<EntityTypeCatalog>().All.Where(type => !template.Entities.Contains(type)).ToList();
        if (missing.Count > 0)
        {
            await CreateTablesAsync(app, missing);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        foreach (var building in _templates.Values.Where(static t => t.IsValueCreated))
        {
            // 模板没建成的，用例已经报过原因
            if (building.Value.IsCompletedSuccessfully)
            {
                await (await building.Value).DeleteAsync();
            }
        }
    }

    /// <summary>
    /// 核对库是空的，再用模板的克隆换掉它
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="provider">库类型名</param>
    /// <param name="connectionString">要换的库</param>
    /// <param name="name">库名，SQLite 是文件路径</param>
    /// <returns>换了为 <see langword="true"/>；用例已经建过表为 <see langword="false"/></returns>
    private static async Task<bool> CloneAsync(DbType type, string provider, string connectionString, string name)
    {
        if (await CountTablesAsync(type, connectionString) > 0)
        {
            return false;
        }

        // 第一个用到的用例建模板，同时到的用例等它建好
        var template = await _templates.GetOrAdd(type, _ => new Lazy<Task<Template>>(() => BuildAsync(type, provider, connectionString))).Value;
        await template.CloneToAsync(name);
        return true;
    }

    /// <summary>
    /// 建出一种库的模板
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="provider">库类型名</param>
    /// <param name="sibling">同一台服务器上的一个库，模板建在它旁边</param>
    /// <returns>可以克隆的模板</returns>
    private static async Task<Template> BuildAsync(DbType type, string provider, string sibling)
    {
        var name = type == DbType.Sqlite
            ? Path.Combine(Path.GetTempPath(), $"xihan-basicapp-template-{Guid.NewGuid():N}.db")
            : $"tpl_{Guid.NewGuid():N}";
        var connectionString = WithDatabase(type, sibling, name);
        if (type == DbType.Sqlite)
        {
            SqliteDatabase.CreateFiles(name);
        }
        else
        {
            using var maintenance = Client(type, MaintenanceOf(type, sibling));
            foreach (var statement in ExternalDatabase.CreateStatements(type, name))
            {
                await maintenance.Ado.ExecuteCommandAsync(statement);
            }
        }

        IReadOnlySet<Type> entities;
        await using (var app = BasicAppTestServer.Build(connectionString, provider, initTables: false))
        {
            var all = app.Services.GetRequiredService<EntityTypeCatalog>().All;
            await CreateTablesAsync(app, all);
            entities = all.ToHashSet();
        }

        TestFileStorage.Delete(connectionString);
        var template = new Template(type, sibling, name, entities);
        await template.SealAsync(connectionString);
        return template;
    }

    /// <summary>
    /// 按实体的落点分组建表，与宿主启动时同一个入口
    /// </summary>
    /// <param name="app">装配好、还没启动的宿主</param>
    /// <param name="entities">要建表的实体</param>
    private static async Task CreateTablesAsync(WebApplication app, IReadOnlyList<Type> entities)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<SqlSugarUnitOfWork>();
        foreach (var group in entities.GroupBy(unitOfWork.ConnectionFor))
        {
            SqlSugarConventions.InitTables(group.Key, [.. group]);
        }
    }

    /// <summary>
    /// 库里已有几张表
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="connectionString">库的连接串</param>
    private static async Task<int> CountTablesAsync(DbType type, string connectionString)
    {
        // 不用连接池：留着的空闲连接会挡住随后的删库与还原
        using var client = Client(type, Unpooled(connectionString));
        return await client.Ado.GetIntAsync(type switch
        {
            DbType.Sqlite => "SELECT COUNT(*) FROM sqlite_master",
            DbType.SqlServer => "SELECT COUNT(*) FROM sys.tables",
            DbType.MySql => "SELECT COUNT(*) FROM information_schema.tables WHERE table_schema = DATABASE()",
            _ => "SELECT COUNT(*) FROM pg_tables WHERE schemaname NOT IN ('pg_catalog', 'information_schema')",
        });
    }

    /// <summary>
    /// 连接串指向的库名，SQLite 是文件路径
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="connectionString">连接串</param>
    private static string NameOf(DbType type, string connectionString)
    {
        var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
        return builder.TryGetValue(type == DbType.Sqlite ? "Data Source" : "Database", out var name) ? name.ToString()! : string.Empty;
    }

    /// <summary>
    /// 同一台服务器上另一个库的连接串
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="connectionString">原连接串</param>
    /// <param name="name">库名，SQLite 是文件路径</param>
    private static string WithDatabase(DbType type, string connectionString, string name)
        => type == DbType.Sqlite
            ? $"Data Source={name}"
            : new DbConnectionStringBuilder { ConnectionString = connectionString, ["Database"] = name }.ConnectionString;

    /// <summary>
    /// 建库与删库用的维护库连接串
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="connectionString">同一台服务器上的一个库</param>
    private static string MaintenanceOf(DbType type, string connectionString) => WithDatabase(type, connectionString, type switch
    {
        DbType.MySql => "mysql",
        DbType.SqlServer => "master",
        _ => "postgres",
    });

    /// <summary>
    /// 关掉连接池的连接串
    /// </summary>
    /// <param name="connectionString">原连接串</param>
    private static string Unpooled(string connectionString)
        => new DbConnectionStringBuilder { ConnectionString = connectionString, ["Pooling"] = "False" }.ConnectionString;

    /// <summary>
    /// 执行维护语句的客户端
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="connectionString">连接串</param>
    private static SqlSugarClient Client(DbType type, string connectionString)
    {
        var client = new SqlSugarClient(new ConnectionConfig { DbType = type, ConnectionString = connectionString, IsAutoCloseConnection = true });
        // 机器忙时还原与建库会超过缺省的 30 秒
        client.Ado.CommandTimeOut = 300;
        return client;
    }

    /// <summary>
    /// 测试起的临时库名：以 32 位十六进制的 GUID 结尾，SQLite 另带扩展名
    /// </summary>
    [GeneratedRegex(@"[_-][0-9a-f]{32}(\.db)?$")]
    private static partial Regex TemporaryName();

    /// <summary>
    /// 一种库的模板
    /// </summary>
    /// <param name="type">库类型</param>
    /// <param name="sibling">同一台服务器上的一个库</param>
    /// <param name="name">模板的库名，SQLite 是文件路径</param>
    /// <param name="entities">模板里建了表的实体</param>
    private sealed class Template(DbType type, string sibling, string name, IReadOnlySet<Type> entities)
    {
        private readonly string _maintenance = type == DbType.Sqlite ? string.Empty : MaintenanceOf(type, sibling);

        // SQL Server 是数据、日志与备份文件的目录；MySQL 是要克隆的表名
        private List<string> _details = [];

        /// <summary>
        /// 模板里建了表的实体
        /// </summary>
        public IReadOnlySet<Type> Entities { get; } = entities;

        /// <summary>
        /// 建完表之后收尾，成为可以克隆的样子
        /// </summary>
        /// <param name="connectionString">模板库的连接串</param>
        public async Task SealAsync(string connectionString)
        {
            switch (type)
            {
                case DbType.Sqlite:
                    // 把预写日志并回库文件，之后只复制库文件
                    SqliteDatabase.Checkpoint(name);
                    break;
                case DbType.SqlServer:
                    using (var client = Client(type, _maintenance))
                    {
                        var directories = new List<string>();
                        foreach (var property in new[] { "InstanceDefaultDataPath", "InstanceDefaultLogPath", "InstanceDefaultBackupPath" })
                        {
                            directories.Add((await client.Ado.GetStringAsync($"SELECT CAST(SERVERPROPERTY('{property}') AS nvarchar(1000))")).TrimEnd('/', '\\'));
                        }

                        _details = directories;
                        await client.Ado.ExecuteCommandAsync($"BACKUP DATABASE [{name}] TO DISK = N'{BackupFile}' WITH INIT");
                        // 只留备份，还原不需要原库
                        await client.Ado.ExecuteCommandAsync($"ALTER DATABASE [{name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{name}]");
                    }

                    break;
                case DbType.MySql:
                    using (var client = Client(type, connectionString))
                    {
                        _details = await client.Ado.SqlQueryAsync<string>("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE()");
                    }

                    break;
                default:
                    // 模板库上还有连接时 PostgreSQL 拒绝克隆：断开宿主留在池里的连接
                    using (var client = Client(type, _maintenance))
                    {
                        await client.Ado.ExecuteCommandAsync($"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{name}'");
                    }

                    break;
            }
        }

        /// <summary>
        /// 用模板的克隆换掉一个空库
        /// </summary>
        /// <param name="target">空库的库名，SQLite 是文件路径</param>
        public async Task CloneToAsync(string target)
        {
            if (type == DbType.Sqlite)
            {
                SqliteDatabase.CopyFiles(name, target);
                return;
            }

            using var client = Client(type, _maintenance);
            switch (type)
            {
                case DbType.SqlServer:
                    // 备份里带着快照读与强制参数化两个选项，还原后不用再设
                    await client.Ado.ExecuteCommandAsync($"RESTORE DATABASE [{target}] FROM DISK = N'{BackupFile}' WITH REPLACE, MOVE N'{name}' TO N'{FileOf(0, target + ".mdf")}', MOVE N'{name}_log' TO N'{FileOf(1, target + "_log.ldf")}'");
                    break;
                case DbType.MySql:
                    await client.Ado.ExecuteCommandAsync(string.Concat(_details.Select(table => $"CREATE TABLE `{target}`.`{table}` LIKE `{name}`.`{table}`;")));
                    break;
                default:
                    await client.Ado.ExecuteCommandAsync($"DROP DATABASE \"{target}\"");
                    await client.Ado.ExecuteCommandAsync($"CREATE DATABASE \"{target}\" TEMPLATE \"{name}\"");
                    break;
            }
        }

        /// <summary>
        /// 删掉模板
        /// </summary>
        public async Task DeleteAsync()
        {
            if (type == DbType.Sqlite)
            {
                SqliteDatabase.DeleteFiles(name);
                return;
            }

            using var client = Client(type, _maintenance);
            await client.Ado.ExecuteCommandAsync(type switch
            {
                DbType.SqlServer => $"EXEC master.sys.xp_delete_files N'{BackupFile}'",
                DbType.MySql => $"DROP DATABASE IF EXISTS `{name}`",
                _ => $"DROP DATABASE IF EXISTS \"{name}\" WITH (FORCE)",
            });
        }

        /// <summary>
        /// SQL Server 上模板的备份文件
        /// </summary>
        private string BackupFile => FileOf(2, name + ".bak");

        /// <summary>
        /// SQL Server 服务器上一个文件的完整路径
        /// </summary>
        /// <param name="directory">目录的序号：数据、日志、备份</param>
        /// <param name="file">文件名</param>
        private string FileOf(int directory, string file)
            => _details[directory] + (_details[directory].Contains('\\', StringComparison.Ordinal) ? '\\' : '/') + file;
    }
}
