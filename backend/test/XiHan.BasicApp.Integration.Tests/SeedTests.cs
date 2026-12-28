// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Host;
using XiHan.BasicApp.Host.Commands;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.Framework.Domain.Entities;
using XiHan.Framework.Hosting.CommandLine;
using XiHan.Framework.Hosting.CommandLine.Runtime;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证种子的可重复执行与 <c>seed</c> 命令
/// </summary>
/// <remarks>
/// 可重复执行、运营数据只首写；<c>seed</c> 命令经框架的命令行运行器分发，stdout 是 JSON 报告，用法错误退出码 64
/// </remarks>
public sealed class SeedTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Seeders_AreIdempotent_AndTheSuperAdmin_KeepsItsPassword()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:SuperAdminPassword", "Initial@12345")]);
        await server.RunSeedersAsync();
        var first = await AuthFlowTests.LoginAsync(server, "superadmin", "Initial@12345");

        // 本人改密后再跑种子：账号已存在不改密码、授予已存在不重复
        var (changed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/profile:change-password", """{"currentPassword":"Initial@12345","newPassword":"Changed@12345"}""", first.GetProperty("accessToken").GetString()));
        Assert.Equal(HttpStatusCode.OK, changed.StatusCode);
        await server.RunSeedersAsync();
        var (stale, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", """{"userName":"superadmin","password":"Initial@12345"}"""));
        Assert.Equal(HttpStatusCode.Forbidden, stale.StatusCode);
        var second = await AuthFlowTests.LoginAsync(server, "superadmin", "Changed@12345");
        Assert.Equal(first.GetProperty("user").GetProperty("id").GetString(), second.GetProperty("user").GetProperty("id").GetString());

        var (list, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:list", """{"keyword":"superadmin"}""", second.GetProperty("accessToken").GetString()));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(1, listBody.GetProperty("total").GetInt64());
    }

    [Fact]
    public async Task PlatformRole_IsGivenBackToTheSuperAdmin_OnceItsMembershipHasExpired()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.RunSeedersAsync();
        async Task<(Guid Id, DateTimeOffset? EffectiveAt, DateTimeOffset? ExpiresAt)> MembershipAsync(Action<SysUserRole>? change = null) => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var members = ctx.Services.GetRequiredService<IRepository<SysUserRole, Guid>>();
            var row = Assert.Single(await members.ListAsync(EntityQuery.All<SysUserRole>(), ctx.CancellationToken));
            if (change is not null)
            {
                change(row);
                (await members.UpdateAsync(row, ctx.CancellationToken)).ThrowIfFailure();
            }

            return (row.Id, row.EffectiveAt, row.ExpiresAt);
        });

        // 到期了等于没有管理员：再跑种子改回长期有效，仍是原来那一行
        var (id, _, _) = await MembershipAsync(static row => row.ExpiresAt = DateTimeOffset.UtcNow.AddDays(-1));
        await server.RunSeedersAsync();
        Assert.Equal((id, null, null), await MembershipAsync());

        // 还有效的限期指派是运维定的，不动它
        var (_, _, until) = await MembershipAsync(static row => row.ExpiresAt = DateTimeOffset.UtcNow.AddDays(1));
        await server.RunSeedersAsync();
        Assert.True(Math.Abs(((await MembershipAsync()).ExpiresAt!.Value - until!.Value).TotalSeconds) < 1);
    }

    [Fact]
    public async Task Seeders_RunAgain_WhenOneQueryCannotReturnEveryRow()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        // 运营先建了同码的字典，种子会把它收为内建、往里补登记的项
        var descriptor = server.Services.GetRequiredService<DictCatalog>().All.First(static d => d.Items.Count > 0);
        var dict = new SysDict { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, Code = descriptor.Code, Name = "own" };
        await AddAsync([dict]);
        // 几张表各占满一次查询的上限，种子写的都排在后面：只读一次就看不到，再跑时会当成没有而重复新建
        await AddAsync(Rows(i => new SysDictItem { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, DictId = dict.Id, Code = $"!{i:D4}", Name = "own" }));
        await AddAsync(Rows(static i => new SysMessageTemplate { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, Code = $"!{i:D4}", Channel = TemplateChannel.Email, Language = "zh-CN", Name = "own", Content = "own" }));
        await AddAsync(Rows(static i => new SysMenu { Id = Guid.CreateVersion7(), Code = $"!{i:D4}", Kind = MenuKind.Directory, Title = "own" }));

        await server.RunSeedersAsync();
        var written = await IdsAsync();
        Assert.All(written, static ids => Assert.True(ids.Count > EntityQuery.DefaultMaxTake));

        // 再跑一遍：认得出已有的，不报重复，也不多写
        await server.RunSeedersAsync();
        Assert.Equal(written, await IdsAsync());

        static List<TEntity> Rows<TEntity>(Func<int, TEntity> create) => [.. Enumerable.Range(0, EntityQuery.DefaultMaxTake).Select(create)];

        async Task AddAsync<TEntity>(List<TEntity> rows)
            where TEntity : class, IEntity<Guid>
            => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            {
                // 分批写入：SQL Server 一条语句最多 2100 个参数
                foreach (var batch in rows.Chunk(50))
                {
                    foreach (var outcome in await ctx.Services.GetRequiredService<IRepository<TEntity, Guid>>().AddRangeAsync(batch, ctx.CancellationToken))
                    {
                        outcome.ThrowIfFailure();
                    }
                }

                return true;
            });

        // 这本字典的项、全部模板与菜单的主键
        async Task<List<List<Guid>>> IdsAsync() => await SettingsTestHost.InvokeAsync(server, null, async ctx => new List<List<Guid>>
        {
            (await ctx.Services.GetRequiredService<IRepository<SysDictItem, Guid>>().ListAllAsync(new Specification<SysDictItem>(i => i.DictId == dict.Id), ctx.CancellationToken)).Select(static i => i.Id).ToList(),
            (await ctx.Services.GetRequiredService<IRepository<SysMessageTemplate, Guid>>().ListAllAsync(EntityQuery.All<SysMessageTemplate>(), ctx.CancellationToken)).Select(static t => t.Id).ToList(),
            (await ctx.Services.GetRequiredService<IRepository<SysMenu, Guid>>().ListAllAsync(EntityQuery.All<SysMenu>() with { IncludeDeleted = true }, ctx.CancellationToken)).Select(static m => m.Id).ToList(),
        });
    }

    [Fact]
    public async Task SeedStartup_RunsTheSeeders_OnlyWhenRunOnStartupIsOn()
    {
        // 缺省关：启动不写种子，还没有超级管理员
        await using (var off = await BasicAppTestServer.StartAsync(_database.ConnectionString))
        {
            Assert.True(await SeedStartup.RunAsync(off.App));
            var (login, _) = await off.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", """{"userName":"superadmin","password":"SuperAdmin@123"}"""));
            Assert.Equal(HttpStatusCode.Forbidden, login.StatusCode);
        }

        await using var on = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:RunOnStartup", "true")]);
        Assert.True(await SeedStartup.RunAsync(on.App));
        await AuthFlowTests.LoginAsync(on, "superadmin", "SuperAdmin@123");
    }

    [Fact]
    public async Task SeedCommand_ListsRunsAndRejectsUnknownSeeders()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddBasicAppCommands());
        var runner = server.Services.GetRequiredService<CommandLineRunner>();

        var (listed, listedOut, _) = await RunAsync(runner, ["seed", "--list"]);
        Assert.Equal(CommandLineExitCodes.Success, listed);
        var report = JsonElement.Parse(listedOut);
        Assert.Equal("listed", report.GetProperty("status").GetString());
        Assert.Contains(report.GetProperty("seeders").EnumerateArray(), static s => s.GetProperty("name").GetString() == "identity.platform" && s.GetProperty("order").GetInt32() == 100);

        // 只列出不执行：还没有超级管理员
        var (beforeRun, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", """{"userName":"superadmin","password":"SuperAdmin@123"}"""));
        Assert.Equal(HttpStatusCode.Forbidden, beforeRun.StatusCode);

        var (unknown, _, unknownErr) = await RunAsync(runner, ["seed", "--only", "identity.platform,nope"]);
        Assert.Equal(CommandLineExitCodes.Usage, unknown);
        Assert.Equal("HOST_VALIDATION_001", JsonElement.Parse(unknownErr).GetProperty("code").GetString());

        var (ran, ranOut, _) = await RunAsync(runner, ["seed", "--only", "identity.platform"]);
        Assert.Equal(CommandLineExitCodes.Success, ran);
        Assert.Equal("completed", JsonElement.Parse(ranOut).GetProperty("status").GetString());
        await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123");

        // 框架的 help 列出本应用的命令，说明按当前消息作用域翻译（目录由命令模式登记）
        // 调用流上没有作用域时取进程默认作用域：测试进程里各宿主并行启动、后启动的覆盖它（框架设计如此），
        // 所以这里在调用流上装本宿主的作用域，说明一定出自本宿主的目录
        using (MessageScope.Use(server.Services.GetRequiredService<IMessageResolver>(), "en-US"))
        {
            var expected = HostMessages.SeedDescription.L();
            Assert.NotEqual(HostMessages.SeedDescription, expected);
            var (help, helpOut, _) = await RunAsync(runner, ["help"]);
            Assert.Equal(CommandLineExitCodes.Success, help);
            Assert.Contains("  seed", helpOut, StringComparison.Ordinal);
            Assert.Contains(expected, helpOut, StringComparison.Ordinal);
        }
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(CommandLineRunner runner, string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exitCode = await runner.RunAsync(args, output, error, CancellationToken.None);
        return (exitCode, output.ToString(), error.ToString());
    }
}
