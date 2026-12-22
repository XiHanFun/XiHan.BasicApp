// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SqlSugar;
using XiHan.BasicApp.Contracts;

namespace XiHan.BasicApp.Runtime.Persistence;

/// <summary>
/// SQL 诊断日志
/// </summary>
/// <remarks>
/// 按 <see cref="DatabaseOptions"/> 挂到连接配置的 AOP 事件上：每条 SQL、慢 SQL 与 SQL 错误。只记语句，不记参数值
/// 连接配置在装配时就建好，那时还没有日志工厂：缺省记到进程共用的日志，由运行时包启动时换上（<see cref="UseSharedLogger"/>）、停止时撤下（<see cref="ReleaseSharedLogger"/>），不留已释放的宿主的日志
/// </remarks>
/// <param name="options">配置</param>
/// <param name="logger">日志；为空即进程共用的日志</param>
public sealed partial class SqlDiagnostics(DatabaseOptions options, ILogger? logger = null)
{
    private const int MaxSqlLength = 4000;

    private static readonly AsyncLocal<long> _startedAt = new();
    private static readonly AsyncLocal<bool> _errorsExpected = new();
    private static ILogger _shared = NullLogger.Instance;

    /// <summary>
    /// 实际写入的日志
    /// </summary>
    /// <remarks>
    /// 没有指定即进程共用的
    /// </remarks>
    private ILogger Logger => logger ?? Volatile.Read(ref _shared);

    /// <summary>
    /// 换上进程共用的日志
    /// </summary>
    /// <param name="shared">日志</param>
    public static void UseSharedLogger(ILogger shared) => Volatile.Write(ref _shared, shared);

    /// <summary>
    /// 撤下进程共用的日志
    /// </summary>
    /// <remarks>
    /// 只撤自己换上的：同一进程里别的宿主后换上的留着（测试进程里多个宿主并存）
    /// </remarks>
    /// <param name="shared">当初换上的日志</param>
    public static void ReleaseSharedLogger(ILogger shared) => Interlocked.CompareExchange(ref _shared, NullLogger.Instance, shared);

    /// <summary>
    /// 这一段里的 SQL 错误在预期之内，不记
    /// </summary>
    /// <remarks>
    /// 调用方自己接住错误并处理的探测用，如新库还没建表时读升级状态
    /// </remarks>
    /// <returns>释放即恢复</returns>
    public static IDisposable ExpectErrors()
    {
        var previous = _errorsExpected.Value;
        _errorsExpected.Value = true;
        return new ExpectedErrors(previous);
    }

    /// <summary>
    /// 把日志挂到 AOP 事件上
    /// </summary>
    /// <param name="events">连接配置的 AOP 事件</param>
    public void Attach(AopEvents events)
    {
        ArgumentNullException.ThrowIfNull(events);
        var timed = options.LogSql || options.LogSlowSql;
        if (timed)
        {
            events.OnLogExecuting = (_, _) => _startedAt.Value = Stopwatch.GetTimestamp();
        }

        // 结构升级收集发出的 DDL 不看日志开关
        events.OnLogExecuted = (sql, _) =>
        {
            DdlCapture.Active?.Record(sql);
            if (timed)
            {
                Executed(sql);
            }
        };

        if (options.LogSqlErrors)
        {
            events.OnError = exception =>
            {
                if (_errorsExpected.Value)
                {
                    return;
                }

                var text = Trim(exception.Sql);
                LogSqlFailed(Logger, exception, text);
            };
        }
    }

    /// <summary>
    /// 一条 SQL 执行完后按开关记日志
    /// </summary>
    /// <param name="sql">执行的语句</param>
    private void Executed(string sql)
    {
        // 开始时间由执行前的事件记在异步本地值里
        var elapsed = Stopwatch.GetElapsedTime(_startedAt.Value).TotalMilliseconds;
        var text = Trim(sql);
        // 每条 SQL 与慢 SQL 是两个独立的开关，都开着时慢的会各记一条
        if (options.LogSql)
        {
            LogSqlExecuted(Logger, elapsed, text);
        }

        if (options.LogSlowSql && elapsed >= options.SlowSqlThresholdMilliseconds)
        {
            LogSlowSqlExecuted(Logger, elapsed, text);
        }
    }

    /// <summary>
    /// 截断过长的语句
    /// </summary>
    /// <param name="sql">语句，没有为空</param>
    /// <returns>至多 <see cref="MaxSqlLength"/> 个字符；没有语句为空串</returns>
    private static string Trim(string? sql)
        => sql is null ? string.Empty : Texts.Clip(sql, MaxSqlLength);

    /// <summary>
    /// 一段预期会出错的范围
    /// </summary>
    /// <param name="previous">进入之前是否已在这样的范围里</param>
    private sealed class ExpectedErrors(bool previous) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => _errorsExpected.Value = previous;
    }

    /// <summary>
    /// 记一条执行过的 SQL
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="elapsedMilliseconds">耗时（毫秒）</param>
    /// <param name="sql">语句</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "SQL executed in {ElapsedMilliseconds:F1} ms: {Sql}")]
    private static partial void LogSqlExecuted(ILogger logger, double elapsedMilliseconds, string sql);

    /// <summary>
    /// 记一条慢 SQL
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="elapsedMilliseconds">耗时（毫秒）</param>
    /// <param name="sql">语句</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Slow SQL took {ElapsedMilliseconds:F1} ms: {Sql}")]
    private static partial void LogSlowSqlExecuted(ILogger logger, double elapsedMilliseconds, string sql);

    /// <summary>
    /// 记一条执行失败的 SQL
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">异常</param>
    /// <param name="sql">语句</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "SQL failed: {Sql}")]
    private static partial void LogSqlFailed(ILogger logger, Exception exception, string sql);
}
