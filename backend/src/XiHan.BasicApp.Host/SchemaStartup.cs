// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Runtime.Schema;

namespace XiHan.BasicApp.Host;

/// <summary>
/// 启动前的结构升级
/// </summary>
/// <remarks>
/// 在开始监听之前执行（方案 5.14）：升级完成前这个节点不接请求，平台库失败即中断启动；关掉 <c>BasicApp:Schema:AutoUpgrade</c> 时跳过
/// 只有租户独立库失败时照常启动：失败的租户在升级成功之前调用一律 503，健康检查降级，原因进日志与版本台账
/// 别的节点升级共享的库期间，已在运行的节点按台账返回 503（<see cref="Runtime.Middleware.MaintenanceModeMiddleware"/>）
/// </remarks>
public static partial class SchemaStartup
{
    /// <summary>
    /// 按配置执行结构升级
    /// </summary>
    /// <param name="app">装配好、还没启动的应用</param>
    /// <returns>可以接着启动时为 <see langword="true"/></returns>
    public static async Task<bool> UpgradeAsync(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        // 关掉了自动升级：由运维先跑 schema upgrade，这里不检查也不升级
        if (!app.Services.GetRequiredService<SchemaOptions>().AutoUpgrade)
        {
            return true;
        }

        var upgraded = await app.Services.GetRequiredService<SchemaUpgrader>().UpgradeAsync(CancellationToken.None).ConfigureAwait(false);
        // 只有平台库失败才走到这里；租户独立库的失败记在报告里，不拦启动
        if (upgraded.IsFailure)
        {
            LogFailed(app.Logger, upgraded.Error!.Code, upgraded.Error.Message);
            return false;
        }

        return true;
    }

    /// <summary>
    /// 记下结构升级失败、启动中断
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">错误码</param>
    /// <param name="message">失败原因</param>
    [LoggerMessage(Level = LogLevel.Critical, Message = "Startup aborted: schema upgrade failed ({Code}): {Message}")]
    private static partial void LogFailed(ILogger logger, string code, string message);
}
