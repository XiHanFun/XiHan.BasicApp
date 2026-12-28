// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using SqlSugar;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 守护模板库的克隆与宿主自己建的库一致
/// </summary>
/// <remarks>
/// 其余用例的库都从模板克隆（<see cref="SchemaTemplates"/>），表结构若与宿主按实体建出的有出入，它们验证的就不是真实的结构
/// 对照的一侧写明建表开关，由宿主在空库上启动时逐表建出，每种库都走一遍真实的建表启动
/// </remarks>
public sealed class SchemaTemplatesTests
{
    [Fact]
    public async Task ClonedDatabase_HasTheSameColumnsAndIndexes_AsTheOneBuiltByTheHost()
    {
        var type = DatabaseProviders.Parse(TestDatabase.Provider);
        Assert.SkipWhen(type == DbType.Oracle, "Oracle databases are never cloned.");
        using var built = new TestDatabase();
        await using (await BasicAppTestServer.StartAsync(built.ConnectionString, settings: [new("XiHan:Persistence:SqlSugar:InitTables", "true")]))
        {
        }

        using var cloned = new TestDatabase();
        await using (await BasicAppTestServer.StartAsync(cloned.ConnectionString))
        {
        }

        var expected = await StructureAsync(built, type);
        var actual = await StructureAsync(cloned, type);
        Assert.True(expected.Count > 1000 || type == DbType.Sqlite && expected.Count > 200, $"Only {expected.Count} columns and indexes were read from {type}.");
        Assert.Equal([], expected.Except(actual, StringComparer.Ordinal));
        Assert.Equal([], actual.Except(expected, StringComparer.Ordinal));
    }

    /// <summary>
    /// 读出一个库的全部列与索引，一项一行
    /// </summary>
    /// <param name="database">要读的库</param>
    /// <param name="type">库类型</param>
    /// <returns>每列、每个索引的定义，不分先后</returns>
    private static async Task<List<string>> StructureAsync(TestDatabase database, DbType type)
    {
        using var client = database.Client();
        string[] queries = type switch
        {
            // SQLite 存着每张表与每个索引的建表语句
            DbType.Sqlite => ["SELECT type || ' ' || name || ' ' || COALESCE(sql, '') FROM sqlite_master"],
            DbType.MySql =>
            [
                "SELECT CONCAT_WS('|', 'column', table_name, ordinal_position, column_name, column_type, is_nullable, COALESCE(column_default, 'NULL'), extra, COALESCE(collation_name, ''), column_comment) FROM information_schema.columns WHERE table_schema = DATABASE()",
                "SELECT CONCAT_WS('|', 'index', table_name, index_name, non_unique, seq_in_index, COALESCE(column_name, expression), collation) FROM information_schema.statistics WHERE table_schema = DATABASE()",
            ],
            DbType.SqlServer =>
            [
                "SELECT CONCAT('column|', t.name, '|', c.column_id, '|', c.name, '|', TYPE_NAME(c.user_type_id), '|', c.max_length, '|', c.precision, '|', c.scale, '|', c.is_nullable, '|', c.is_identity, '|', OBJECT_DEFINITION(c.default_object_id), '|', CAST(p.value AS nvarchar(4000))) FROM sys.columns c JOIN sys.tables t ON t.object_id = c.object_id LEFT JOIN sys.extended_properties p ON p.major_id = c.object_id AND p.minor_id = c.column_id AND p.class = 1 AND p.name = N'MS_Description'",
                "SELECT CONCAT('index|', t.name, '|', i.name, '|', i.type, '|', i.is_unique, '|', i.filter_definition, '|', ic.key_ordinal, '|', COL_NAME(ic.object_id, ic.column_id), '|', ic.is_descending_key, '|', ic.is_included_column) FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id WHERE i.is_primary_key = 0",
                "SELECT CONCAT('primary|', t.name, '|', ic.key_ordinal, '|', COL_NAME(ic.object_id, ic.column_id)) FROM sys.indexes i JOIN sys.tables t ON t.object_id = i.object_id JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id WHERE i.is_primary_key = 1",
            ],
            _ =>
            [
                "SELECT concat_ws('|', 'column', c.relname, a.attnum, a.attname, format_type(a.atttypid, a.atttypmod), a.attnotnull, a.attidentity, pg_get_expr(d.adbin, d.adrelid), col_description(c.oid, a.attnum)) FROM pg_attribute a JOIN pg_class c ON c.oid = a.attrelid JOIN pg_namespace n ON n.oid = c.relnamespace LEFT JOIN pg_attrdef d ON d.adrelid = a.attrelid AND d.adnum = a.attnum WHERE n.nspname = 'public' AND c.relkind = 'r' AND a.attnum > 0 AND NOT a.attisdropped",
                "SELECT 'index|' || indexdef FROM pg_indexes WHERE schemaname = 'public'",
            ],
        };
        var structure = new List<string>();
        foreach (var query in queries)
        {
            structure.AddRange(await client.Ado.SqlQueryAsync<string>(query));
        }

        return structure;
    }
}
