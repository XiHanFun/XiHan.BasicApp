// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Seeding;

/// <summary>
/// 种子运行的关联 ID
/// </summary>
/// <remarks>
/// 运行器给每个种子的调用带上 <c>seed.&lt;种子名&gt;.&lt;进程标记&gt;</c> 的关联 ID（Baggage <see cref="BaggageKeys.Correlation"/>），框架随消息把它带到由此引起的每一级事件处理，租户作用域里的嵌套调用也沿用
/// 种子写的是初始化与演示的历史，由它引起的事件不对外推送；外部调用方可以自报关联 ID，所以带上本进程启动时随机取的标记，只认本进程的种子发出的
/// </remarks>
public static class SeedCorrelation
{
    private const string Prefix = "seed.";

    private static readonly string _process = "." + Guid.NewGuid().ToString("N");

    /// <summary>
    /// 一个种子的关联 ID
    /// </summary>
    /// <param name="seederName">种子名</param>
    /// <returns>带本进程标记的关联 ID</returns>
    public static string For(string seederName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(seederName);
        return Prefix + seederName + _process;
    }

    /// <summary>
    /// 这次调用是否由本进程的种子引起
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>由本进程的种子引起为 <see langword="true"/></returns>
    public static bool IsSeeding(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 前缀认出是种子，末尾的进程标记排除外部调用方冒充的
        return context.TryGetBaggage(BaggageKeys.Correlation, out var correlation)
            && correlation.StartsWith(Prefix, StringComparison.Ordinal)
            && correlation.EndsWith(_process, StringComparison.Ordinal);
    }
}
