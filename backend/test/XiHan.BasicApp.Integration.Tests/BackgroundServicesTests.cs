// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Printing;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Printing.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Schema;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证宿主里的后台服务只在内核启动核对通过、特性就绪之后才开始
/// </summary>
/// <remarks>
/// 框架 5.0.0-rc.8 起（ADR-0353），内核在宿主的 StartingAsync 里执行启动核对并启动特性，宿主服务的 StartAsync 都排在它之后：
/// 核对失败时宿主服务一个都不开始，也就不会在执行体跑起来之前被取消、记成后台服务故障。所以宿主与二开可以直接登记 BackgroundService；
/// 以前（rc.7）它们先于核对开始，这里守护的是「宿主里不登记后台服务」
/// </remarks>
public sealed class BackgroundServicesTests : IDisposable
{
    private readonly SqliteDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task FailedStart_StartsNoBackgroundService()
    {
        ProbeBackgroundService? probe = null;
        TenantSchemaWatch? watch = null;

        // 打印数据源重复登记：内核启动核对时失败
        await Assert.ThrowsAnyAsync<Exception>(() => BasicAppTestServer.StartAsync(
            _database.ConnectionString,
            DatabaseProviders.Sqlite,
            configure: static builder =>
            {
                builder.Services.AddPrintDataSource(BuiltInPrintDataSources.SystemPrintDemo);
                builder.Services.AddSingleton<ProbeBackgroundService>();
                builder.Services.AddHostedService(static sp => sp.GetRequiredService<ProbeBackgroundService>());
            },
            afterMap: app =>
            {
                probe = app.Services.GetRequiredService<ProbeBackgroundService>();
                watch = app.Services.GetRequiredService<TenantSchemaWatch>();
            }));

        // 宿主里登记的后台服务没开始过：执行体一次也没跑
        Assert.False(probe!.Started.Task.IsCompleted);
        // 能力包的轮询也没开始过：独立库核对的第一遍既没完成也没被取消
        Assert.False(watch!.FirstPass.IsCompleted);
    }

    [Fact]
    public async Task BackgroundService_StartsAfterTheKernelServes()
    {
        await using var server = await BasicAppTestServer.StartAsync(
            _database.ConnectionString,
            DatabaseProviders.Sqlite,
            configure: static builder =>
            {
                builder.Services.AddSingleton<ProbeBackgroundService>();
                builder.Services.AddHostedService(static sp => sp.GetRequiredService<ProbeBackgroundService>());
            });

        // 执行体开始时特性已就绪：不用像能力包的循环那样先等 app.State.IsServing()
        var serving = await server.Services.GetRequiredService<ProbeBackgroundService>().Started.Task.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(serving);
    }

    /// <summary>
    /// 数据库连不上时的作用域工厂
    /// </summary>
    private sealed class BrokenScopes : IServiceScopeFactory
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public IServiceScope CreateScope()
        {
            Asked.TrySetResult();
            throw new InvalidOperationException("The database is down.");
        }
    }

    [Fact]
    public async Task NotificationLoops_EndQuietly_WhenStoppedWhileWaitingOutAFailure()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, DatabaseProviders.Sqlite);

        // 上一轮出错、正等着再试的时候停机：循环正常结束，不把取消当成故障抛出来
        static async Task StopWhileWaitingAsync(Func<BrokenScopes, CancellationToken, Task> run)
        {
            var scopes = new BrokenScopes();
            using var stopping = new CancellationTokenSource();
            var loop = run(scopes, stopping.Token);
            await scopes.Asked.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await stopping.CancelAsync();
            await loop.WaitAsync(TimeSpan.FromSeconds(30));
        }

        await StopWhileWaitingAsync((scopes, stopping) => ActivatorUtilities.CreateInstance<MessageDispatcher>(server.Services, scopes).RunAsync(stopping));

        // 机器人的循环停之前还要交出租约，同样得走到结尾
        TelegramBotManager? bots = null;
        await StopWhileWaitingAsync((scopes, stopping) => (bots = ActivatorUtilities.CreateInstance<TelegramBotManager>(server.Services, scopes)).RunAsync(stopping));
        bots!.Dispose();
    }
}
