// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Hosting;
using XiHan.Framework.Primitives;
using XiHanApp = XiHan.Framework.Kernel.Hosting.App;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 记下执行体开始时内核是否已在服务的后台服务
/// </summary>
/// <remarks>
/// 直接登记在宿主里的 <see cref="BackgroundService"/>，用来核对框架的启动次序（框架 ADR-0353）：执行体开始时特性应已就绪；宿主起不来时它不该开始
/// </remarks>
/// <param name="app">内核</param>
public sealed class ProbeBackgroundService(XiHanApp app) : BackgroundService
{
    /// <summary>
    /// 执行体开始时内核是否已在服务
    /// </summary>
    /// <remarks>
    /// 执行体没开始过就一直没有结果
    /// </remarks>
    public TaskCompletionSource<bool> Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <inheritdoc />
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Started.TrySetResult(app.State.IsServing());
        await Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken);
    }
}
