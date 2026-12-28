// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Data.Sqlite;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 每个测试一个临时 SQLite 文件
/// </summary>
/// <remarks>
/// 建库时切到 WAL 日志模式（记在库文件里，之后的连接都生效），别的连接正在提交时照样能读。缺省的回滚日志在提交时挡住读取：连接记下的表结构过时、又读不到新的，SQLite 报的是「no such table」而不是库忙，驱动不会重试，用例就偶发失败
/// 释放时清空连接池再删文件（Windows 上池化连接持有文件句柄；宿主停止后后台的发件箱 / 审计批次可能还在收尾，删文件带短暂重试）
/// </remarks>
public sealed class SqliteDatabase : IDisposable
{
    /// <summary>
    /// 建出库文件与工作流租约的库文件，都切到 WAL
    /// </summary>
    public SqliteDatabase() => CreateFiles(Path);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"xihan-basicapp-{Guid.NewGuid():N}.db");

    public string ConnectionString => $"Data Source={Path}";

    /// <summary>
    /// 工作流租约表所在库文件的后缀（见 <see cref="BasicAppTestServer"/>）
    /// </summary>
    public const string LeasesSuffix = ".leases";

    public void Dispose()
    {
        DeleteFiles(Path);
        TestFileStorage.Delete(ConnectionString);
    }

    /// <summary>
    /// 建出一对空的库文件：库本身与工作流租约的库
    /// </summary>
    /// <param name="path">库文件路径</param>
    internal static void CreateFiles(string path)
    {
        foreach (var file in new[] { path, path + LeasesSuffix })
        {
            EnableWriteAheadLog(file);
        }
    }

    /// <summary>
    /// 把一对库文件的预写日志并回库文件
    /// </summary>
    /// <param name="path">库文件路径</param>
    internal static void Checkpoint(string path)
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { path, path + LeasesSuffix })
        {
            using var connection = new SqliteConnection($"Data Source={file};Pooling=False");
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA wal_checkpoint(TRUNCATE)";
            command.ExecuteNonQuery();
        }
    }

    /// <summary>
    /// 把一对库文件复制成另一对，盖掉已有的空库
    /// </summary>
    /// <param name="source">来源的库文件路径，预写日志已经并回</param>
    /// <param name="target">目标的库文件路径，没有连接开着</param>
    internal static void CopyFiles(string source, string target)
    {
        foreach (var suffix in new[] { string.Empty, LeasesSuffix })
        {
            File.Copy(source + suffix, target + suffix, overwrite: true);
        }
    }

    /// <summary>
    /// 删掉一对库文件与它们的日志文件
    /// </summary>
    /// <param name="path">库文件路径</param>
    internal static void DeleteFiles(string path)
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { path, path + LeasesSuffix })
        {
            foreach (var suffix in new[] { "", "-journal", "-wal", "-shm" })
            {
                DeleteWithRetry(file + suffix);
            }
        }
    }

    /// <summary>
    /// 把库文件切到 WAL 日志模式，文件不存在时建出空库
    /// </summary>
    /// <param name="path">库文件路径</param>
    private static void EnableWriteAheadLog(string path)
    {
        using var connection = new SqliteConnection($"Data Source={path};Pooling=False");
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA journal_mode = WAL";
        // 切不过去时 SQLite 只返回仍在用的模式，不报错
        if (command.ExecuteScalar() is not "wal")
        {
            throw new InvalidOperationException($"SQLite could not switch '{path}' to the write-ahead log.");
        }
    }

    /// <summary>
    /// 删除一个文件，还被占用时短暂重试
    /// </summary>
    /// <param name="path">文件路径</param>
    private static void DeleteWithRetry(string path)
    {
        var deadline = Environment.TickCount64 + 30_000;
        while (true)
        {
            try
            {
                File.Delete(path);
                return;
            }
            catch (IOException) when (Environment.TickCount64 < deadline)
            {
                // 临时库文件还被收尾中的连接持有：等一下再删，机器忙时要几秒，30 秒还不放就是连接泄漏
                SqliteConnection.ClearAllPools();
                Thread.Sleep(100);
            }
        }
    }
}
