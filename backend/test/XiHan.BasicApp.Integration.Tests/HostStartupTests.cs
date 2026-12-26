// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Host;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证应用起不来时不留下已经跑起来的后台服务
/// </summary>
/// <remarks>
/// 监听端口排在后台服务之后：端口被占用时后台服务已经在跑，要停掉它们进程才退得出去。只搭最小的宿主，不装业务包
/// </remarks>
public sealed class HostStartupTests
{
    [Fact]
    public async Task OccupiedPort_FailsTheStartup_AndStopsWhatIsAlreadyRunning()
    {
        // 先占住一个端口
        using var occupied = new TcpListener(IPAddress.Loopback, 0);
        occupied.Start();
        var (app, logs, background) = Create(((IPEndPoint)occupied.LocalEndpoint).Port);
        await using var _ = app;

        Assert.False(await HostStartup.StartAsync(app));

        Assert.Equal((true, true), (background.Started, background.Stopped));
        Assert.True(app.Lifetime.ApplicationStopped.IsCancellationRequested);
        Assert.Contains(logs.Entries, static e => e.Level == LogLevel.Critical && e.Message.StartsWith("Startup aborted: the application failed to start:", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FreePort_StartsAndKeepsRunning()
    {
        var (app, logs, background) = Create(0);
        await using var _ = app;

        Assert.True(await HostStartup.StartAsync(app));

        Assert.Equal((true, false), (background.Started, background.Stopped));
        Assert.DoesNotContain(logs.Entries, static e => e.Level == LogLevel.Critical);
        await app.StopAsync(TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// 只监听一个本机端口、带一个后台服务的宿主
    /// </summary>
    /// <param name="port">监听端口；0 由系统挑一个空闲的</param>
    private static (WebApplication App, LogCapture Logs, BackgroundProbe Background) Create(int port)
    {
        var logs = new LogCapture();
        var background = new BackgroundProbe();
        var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { EnvironmentName = Environments.Staging });
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, port));
        builder.Logging.ClearProviders().AddProvider(logs);
        // 比服务器先登记，就比监听端口先启动
        builder.Services.Insert(0, ServiceDescriptor.Singleton<IHostedService>(background));
        return (builder.Build(), logs, background);
    }

    /// <summary>
    /// 记下有没有启动、有没有停下的后台服务
    /// </summary>
    private sealed class BackgroundProbe : IHostedService
    {
        public bool Started { get; private set; }

        public bool Stopped { get; private set; }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            Started = true;
            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Stopped = true;
            return Task.CompletedTask;
        }
    }
}
