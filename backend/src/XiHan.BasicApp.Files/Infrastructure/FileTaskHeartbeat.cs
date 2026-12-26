// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 导入导出任务报活的节奏
/// </summary>
/// <remarks>
/// 作业只在提交它的那个进程的内存里，任务行上看不出是谁在跑；持有作业的进程定时更新任务的报活时间，别的进程只收拾太久没更新的
/// </remarks>
public static class FileTaskHeartbeat
{
    /// <summary>
    /// 隔多久报一次活
    /// </summary>
    public static readonly TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 多久没报活算进程已经不在
    /// </summary>
    /// <remarks>
    /// 容得下连着三次没写进去与各节点时钟的小偏差
    /// </remarks>
    public static readonly TimeSpan Expiry = TimeSpan.FromMinutes(2);

    /// <summary>
    /// 每报几次活收拾一次中断的任务
    /// </summary>
    /// <remarks>
    /// 收拾要逐个连租户的独立库，不用跟着每次报活都做
    /// </remarks>
    public const int RoundsPerSweep = 4;
}
