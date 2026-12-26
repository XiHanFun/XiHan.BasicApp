// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Host;

/// <summary>
/// 启动应用，起不来就停干净
/// </summary>
/// <remarks>
/// 监听端口排在内核之后：端口被占用这类失败发生时，内核与各包的后台循环已经在跑，不停掉它们进程就一直不退出，
/// 容器与 systemd 也就看不出它挂了
/// </remarks>
public static partial class HostStartup
{
    /// <summary>
    /// 启动应用
    /// </summary>
    /// <param name="app">装配好、还没启动的应用</param>
    /// <returns>启动成功为 <see langword="true"/>；失败时原因已经写进日志、已启动的部分已经停下</returns>
    public static async Task<bool> StartAsync(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        try
        {
            await app.StartAsync().ConfigureAwait(false);
            return true;
        }
        catch (Exception exception)
        {
            LogFailed(app.Logger, exception, exception.Message);
        }

        try
        {
            // 已经起来的部分按正常停机的次序停下，进程才退得出去
            await app.StopAsync().ConfigureAwait(false);
        }
        catch (Exception exception)
        {
            // 停的过程又出错：启动本来就失败了，只记下来，照样以失败退出
            LogStopFailed(app.Logger, exception);
        }

        return false;
    }

    /// <summary>
    /// 记下启动失败、启动中断
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">启动时的异常</param>
    /// <param name="message">失败原因</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "Startup aborted: the application failed to start: {Message}")]
    private static partial void LogFailed(ILogger logger, Exception exception, string message);

    /// <summary>
    /// 记下启动失败之后停机又出错
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">停机时的异常</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Stopping the application after the failed startup failed too.")]
    private static partial void LogStopFailed(ILogger logger, Exception exception);
}
