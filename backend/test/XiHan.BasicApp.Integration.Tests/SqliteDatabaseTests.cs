// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Data.Sqlite;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 测试用的 SQLite 临时库：别的连接正在提交时，读取照常进行
/// </summary>
public sealed class SqliteDatabaseTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData("")]
    [InlineData(SqliteDatabase.LeasesSuffix)]
    public void Reading_FindsTablesCreatedByOtherConnections_WhileAWriterHoldsTheLock(string suffix)
    {
        // 不走连接池：两个连接必须是各自独立的
        var connectionString = $"{_database.ConnectionString}{suffix};Pooling=False";
        using var reader = Open(connectionString);
        using var writer = Open(connectionString);
        Execute(writer, "CREATE TABLE first_table (id INTEGER)");
        // 读的一方此时记下的表结构里只有 first_table
        Assert.Equal(0L, Execute(reader, "SELECT COUNT(*) FROM first_table"));
        Execute(writer, "CREATE TABLE second_table (id INTEGER)");

        // 写的一方占着锁（相当于正在提交），读的一方要重新读取表结构才认得 second_table
        Execute(writer, "BEGIN EXCLUSIVE");
        Assert.Equal(0L, Execute(reader, "SELECT COUNT(*) FROM second_table"));
        Execute(writer, "COMMIT");
    }

    /// <summary>
    /// 打开一个连接
    /// </summary>
    /// <param name="connectionString">连接串</param>
    /// <returns>已打开的连接</returns>
    private static SqliteConnection Open(string connectionString)
    {
        var connection = new SqliteConnection(connectionString);
        connection.Open();
        return connection;
    }

    /// <summary>
    /// 执行一条语句
    /// </summary>
    /// <param name="connection">已打开的连接</param>
    /// <param name="sql">语句</param>
    /// <returns>首行首列，没有结果为空</returns>
    private static object? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
