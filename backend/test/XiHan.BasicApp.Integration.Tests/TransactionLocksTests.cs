// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证事务级的按键锁
/// </summary>
/// <remarks>
/// 咨询锁只有 PostgreSQL 有，没配服务器即跳过
/// </remarks>
public sealed class TransactionLocksTests
{
    [Fact]
    public async Task SameKey_WaitsForTheHolderToCommit_AnotherKeyDoesNot()
    {
        await using var database = await PostgresDatabase.CreateAsync(PostgresDatabase.RequireServer(), "xihan_basicapp_test_locks");
        await using var server = await BasicAppTestServer.StartAsync(database.ConnectionString, DatabaseProviders.PostgreSql);
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        // 第一个调用拿着锁不放，直到用例放行才结束事务
        var holder = LockAsync(server, "same", async () =>
        {
            held.SetResult();
            await release.Task;
        });
        await held.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);

        // 别的键不受影响；同一个键排在后面
        await LockAsync(server, "other", static () => Task.CompletedTask).WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        var waiter = LockAsync(server, "same", static () => Task.CompletedTask);
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.False(waiter.IsCompleted);

        release.SetResult();
        await holder.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        await waiter.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
    }

    /// <summary>
    /// 在一次调用的事务里按键加锁，拿到后跑一段
    /// </summary>
    private static Task<bool> LockAsync(BasicAppTestServer server, string key, Func<Task> body)
        => SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            await TransactionLocks.AcquireAsync(ctx.Services.GetRequiredService<SqlSugarUnitOfWork>(), typeof(SysUser), key, ctx.CancellationToken);
            await body();
            return true;
        });
}
