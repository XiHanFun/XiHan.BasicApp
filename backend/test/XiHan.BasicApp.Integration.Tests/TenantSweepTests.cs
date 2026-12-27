// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Auditing.Jobs;
using XiHan.BasicApp.AI;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Jobs;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Files;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Jobs;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Jobs;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证后台遍历各侧的作业与查询在独立库上的行为
/// </summary>
/// <remarks>
/// 清理作业逐个侧绑定分片，清的是租户自己的库；配了连接还没初始化的独立库不在遍历之列，既不算失败也不挡删除提供商
/// 已就绪的库读写失败时作业报失败（其余侧照常处理），删除提供商也失败，不当作没有引用
/// </remarks>
public sealed class TenantSweepTests : IDisposable
{
    private const string Dedicated = "iso";
    private const string Uninitialized = "pending";

    private readonly SqliteDatabase _platform = new();
    private readonly SqliteDatabase _dedicated = new();
    private readonly SqliteDatabase _uninitialized = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-sweep-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _platform.Dispose();
        _dedicated.Dispose();
        _uninitialized.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, token));
        return (response.StatusCode, json);
    }

    private static async Task ProvisionAsync(BasicAppTestServer server, string superadmin, string tenantId, string connectionString, string provider, bool initialize)
    {
        var enterprise = await EditionsTests.EditionIdAsync(server, superadmin, "enterprise");
        var (created, body) = await SendAsync(server, HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"{{tenantId}}","name":"{{tenantId}}","editionId":"{{enterprise}}"}""", superadmin);
        Assert.Equal(HttpStatusCode.Created, created);
        var id = body.GetProperty("id").GetString()!;
        var (configured, _) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{id}:configure-database", JsonSerializer.Serialize(new { isolationMode = "Database", connectionString, databaseProvider = provider }), superadmin);
        Assert.Equal(HttpStatusCode.OK, configured);
        if (initialize)
        {
            var (initialized, initializedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{id}:initialize-database", "{}", superadmin);
            Assert.True(initialized == HttpStatusCode.OK, initializedBody.ToString());
            var (admin, _) = await SendAsync(server, HttpMethod.Post, $"/api/tenants/{id}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin);
            Assert.Equal(HttpStatusCode.OK, admin);
        }
    }

    // 在一侧写一条老消息（只为保留清理，不走发送流程）
    private static Task<Guid> SeedOldMessageAsync(BasicAppTestServer server, string? tenantId)
        => SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ctx.CancellationToken);
            var id = Guid.CreateVersion7();
            var row = new SysChatMessage { Id = id, TenantId = tenantId ?? TenantIds.Platform, ConversationId = Guid.CreateVersion7(), Seq = 1, Type = ChatMessageType.Text, Content = "old", CreatedAt = DateTimeOffset.UtcNow.AddDays(-400) };
            await unitOfWork.ConnectionFor(typeof(SysChatMessage)).Insertable(row).ExecuteCommandAsync(ctx.CancellationToken);
            return id;
        });

    private static Task<int> CountAsync<T>(BasicAppTestServer server, string? tenantId)
        where T : class, new()
        => SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
            await ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(T)).Queryable<T>().CountAsync(ctx.CancellationToken));

    private static Task<Guid> SeedExpiredUploadAsync(BasicAppTestServer server, string tenantId)
        => SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ctx.CancellationToken);
            var id = Guid.CreateVersion7();
            var row = new SysFileUpload
            {
                Id = id,
                TenantId = tenantId,
                ConcurrencyStamp = Guid.NewGuid().ToString("N"),
                UserId = Guid.CreateVersion7(),
                FileId = Guid.CreateVersion7(),
                StorageConfigId = Guid.CreateVersion7(),
                Bucket = "b",
                Key = "k",
                UploadId = "u",
                OriginalName = "a.txt",
                Size = 1,
                PartSize = 1,
                PartCount = 1,
                Status = FileUploadStatus.Uploading,
                ExpiresAt = DateTimeOffset.UtcNow.AddHours(-1),
            };
            await unitOfWork.ConnectionFor(typeof(SysFileUpload)).Insertable(row).ExecuteCommandAsync(ctx.CancellationToken);
            return id;
        });

    private static Task<FileUploadStatus> UploadStatusAsync(BasicAppTestServer server, string tenantId, Guid id)
        => SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
            (await ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysFileUpload)).Queryable<SysFileUpload>().FirstAsync(u => u.Id == id, ctx.CancellationToken)).Status);

    private static Task<Guid> SeedExpiredTemporaryFileAsync(BasicAppTestServer server, string tenantId)
        => SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes("temporary"));
            var saved = await ctx.Services.GetRequiredService<ITemporaryFiles>().SaveAsync(ctx, "test", stream, "temporary.txt", "text/plain", TimeSpan.FromMinutes(-1));
            return saved.ValueOrThrow().Id;
        });

    private static Task<int> DropTableAsync(BasicAppTestServer server, string tenantId, string table)
        => SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ctx.CancellationToken);
            return await unitOfWork.ConnectionFor(typeof(SysChatMessage)).Ado.ExecuteCommandAsync($"DROP TABLE {table}");
        });

    private static Task<Result> RunAsync<TJob>(BasicAppTestServer server, string name)
        where TJob : IJob
        => SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<TJob>().RunAsync(JobRun.Create(new JobName(name), DateTimeOffset.UtcNow, JobTrigger.Manual), ctx));

    private async Task SweepScenarioAsync(string platform, string dedicated, string uninitialized, string provider)
    {
        await using var server = await BasicAppTestServer.StartAsync(platform, provider, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        await ProvisionAsync(server, superadmin, Dedicated, dedicated, provider, initialize: true);
        await ProvisionAsync(server, superadmin, Uninitialized, uninitialized, provider, initialize: false);
        var admin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", Dedicated)).GetProperty("accessToken").GetString()!;

        // 聊天保留清理：独立库里的老消息被删，没初始化的租户不算失败
        await SeedOldMessageAsync(server, Dedicated);
        Assert.Equal(1, await CountAsync<SysChatMessage>(server, Dedicated));
        var chat = await RunAsync<ChatRetentionJob>(server, ChatRetentionJob.Name);
        Assert.True(chat.IsSuccess, chat.Error?.Code);
        Assert.Equal(0, await CountAsync<SysChatMessage>(server, Dedicated));

        // 日志保留清理
        var writer = server.Services.GetRequiredService<AuditLogWriter>();
        Assert.True(writer.Enqueue(new SysLoginLog { Id = Guid.CreateVersion7(), TenantId = Dedicated, OccurredAt = DateTime.UtcNow.AddDays(-400), TraceId = "old", Event = LoginEvent.Login, UserName = "ghost" }));
        await writer.FlushAsync(CancellationToken.None);
        var audit = await RunAsync<AuditRetentionJob>(server, AuditRetentionJob.Name);
        Assert.True(audit.IsSuccess, audit.Error?.Code);
        var logs = await SettingsTestHost.InvokeAsync(server, Dedicated, async ctx => await ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysLoginLog)).Queryable<SysLoginLog>().SplitTable().Where(l => l.UserName == "ghost").CountAsync(ctx.CancellationToken));
        Assert.Equal(0, logs);

        // 分片上传过期与到期临时文件：处理的是独立库里的行
        var upload = await SeedExpiredUploadAsync(server, Dedicated);
        var expiry = await RunAsync<FileUploadExpiryJob>(server, FileUploadExpiryJob.Name);
        Assert.True(expiry.IsSuccess, expiry.Error?.Code);
        Assert.Equal(FileUploadStatus.Expired, await UploadStatusAsync(server, Dedicated, upload));
        var temporary = await SeedExpiredTemporaryFileAsync(server, Dedicated);
        var purge = await RunAsync<TemporaryFilePurgeJob>(server, TemporaryFilePurgeJob.Name);
        Assert.True(purge.IsSuccess, purge.Error?.Code);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(server, HttpMethod.Get, $"/api/files/{temporary}", null, admin)).Status);

        // 没初始化的租户不挡删除提供商
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/ai-providers", JsonSerializer.Serialize(new { code = "spare", name = "Spare", chatModel = "m", vendor = "OpenAI", endpoint = "https://example.invalid/v1" }), superadmin);
        Assert.True(created == HttpStatusCode.Created, createdBody.ToString());
        var spare = createdBody.GetProperty("id").GetString()!;
        var (removed, removedBody) = await SendAsync(server, HttpMethod.Delete, $"/api/ai-providers?ids={spare}", null, superadmin);
        Assert.True(removed == HttpStatusCode.OK, removedBody.ToString());
        Assert.Equal(spare, Assert.Single(removedBody.GetProperty("succeeded").EnumerateArray()).GetString());

        // 已就绪的库读写失败：作业报失败、这一侧整批回滚，其余侧照常；删除提供商也失败，不当作没有引用
        await DropTableAsync(server, Dedicated, "sys_chat_message_reaction");
        await SeedOldMessageAsync(server, Dedicated);
        await SeedOldMessageAsync(server, null);
        var failed = await RunAsync<ChatRetentionJob>(server, ChatRetentionJob.Name);
        Assert.Equal(RuntimeErrors.SweepIncomplete, failed.Error?.Code);
        // 失败原因写明是哪个租户、缺的是哪张表
        Assert.Contains($"\n{Dedicated}: ", failed.Error!.Message, StringComparison.Ordinal);
        Assert.Contains("sys_chat_message_reaction", failed.Error.Message, StringComparison.Ordinal);
        Assert.Equal(1, await CountAsync<SysChatMessage>(server, Dedicated));
        Assert.Equal(0, await CountAsync<SysChatMessage>(server, null));

        var (another, anotherBody) = await SendAsync(server, HttpMethod.Post, "/api/ai-providers", JsonSerializer.Serialize(new { code = "other", name = "Other", chatModel = "m", vendor = "OpenAI", endpoint = "https://example.invalid/v1" }), superadmin);
        Assert.Equal(HttpStatusCode.Created, another);
        await DropTableAsync(server, Dedicated, "sys_knowledge_document");
        var (blocked, blockedBody) = await SendAsync(server, HttpMethod.Delete, $"/api/ai-providers?ids={anotherBody.GetProperty("id").GetString()}", null, superadmin);
        Assert.Equal((HttpStatusCode.ServiceUnavailable, AIErrors.ProviderReferencesUnavailable), (blocked, blockedBody.GetProperty("code").GetString()));
    }

    [Fact]
    public Task Sweeps_ReachDedicatedDatabases_AndSkipUninitializedOnes()
        => SweepScenarioAsync(_platform.ConnectionString, _dedicated.ConnectionString, _uninitialized.ConnectionString, "sqlite");

    [Fact]
    public async Task InSide_WritesTheSidesOwnDatabase_AndTakesBackWhatThrows()
    {
        await using var server = await BasicAppTestServer.StartAsync(_platform.ConnectionString, "sqlite", configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        await ProvisionAsync(server, superadmin, Dedicated, _dedicated.ConnectionString, "sqlite", initialize: true);
        var scopes = server.Services.GetRequiredService<IServiceScopeFactory>();
        Task<int> InsertAsync(string side, bool fail) => StoreScope.InSideAsync(
            scopes,
            side,
            async (services, ct) =>
            {
                var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
                await unitOfWork.EnsureTransactionAsync(ct);
                var row = new SysChatMessage { Id = Guid.CreateVersion7(), TenantId = side, ConversationId = Guid.CreateVersion7(), Seq = 1, Type = ChatMessageType.Text, Content = "side", CreatedAt = DateTimeOffset.UtcNow };
                var written = await unitOfWork.ConnectionFor(typeof(SysChatMessage)).Insertable(row).ExecuteCommandAsync(ct);
                return fail ? throw new InvalidOperationException("after the write") : written;
            },
            TestContext.Current.CancellationToken);

        // 写进独立库的只在独立库里，平台一侧的只在平台库里
        Assert.Equal(1, await InsertAsync(Dedicated, fail: false));
        Assert.Equal((1, 0), (await CountAsync<SysChatMessage>(server, Dedicated), await CountAsync<SysChatMessage>(server, null)));
        Assert.Equal(1, await InsertAsync(TenantIds.Platform, fail: false));
        Assert.Equal((1, 1), (await CountAsync<SysChatMessage>(server, Dedicated), await CountAsync<SysChatMessage>(server, null)));

        // 写完再抛出：写入撤回，异常原样到调用方
        await Assert.ThrowsAsync<InvalidOperationException>(() => InsertAsync(Dedicated, fail: true));
        Assert.Equal(1, await CountAsync<SysChatMessage>(server, Dedicated));
    }

    /// <summary>
    /// 作业的失败原因逐处写明是哪一侧、为什么
    /// </summary>
    /// <remarks>
    /// 管道把抛出的异常换成通用错误，作业仍写得出原来的异常，返回给调用方的错误里则没有它的内容
    /// </remarks>
    [Fact]
    public async Task Outcome_NamesEachSideAndItsReason()
    {
        await using var server = await BasicAppTestServer.StartAsync(_platform.ConnectionString, "sqlite", configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterprise = await EditionsTests.EditionIdAsync(server, superadmin, "enterprise");
        var (created, _) = await SendAsync(server, HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"acme","name":"Acme Pay","editionId":"{{enterprise}}"}""", superadmin);
        Assert.Equal(HttpStatusCode.Created, created);
        await using var scope = server.Services.CreateAsyncScope();
        var sides = scope.ServiceProvider.GetRequiredService<TenantSides>();
        var runner = server.Services.GetRequiredService<ITenantScopeRunner>();
        var cancellationToken = TestContext.Current.CancellationToken;

        // 没有失败即成功
        var failures = new SweepFailures();
        Assert.True((await sides.OutcomeAsync("demo.sweep", failures, cancellationToken)).IsSuccess);

        // 在租户里抛出的异常：调用方拿到的还是通用错误
        var thrown = await runner.RunAsync("acme", static _ => throw new InvalidOperationException("no rate\r\n  for USD"), cancellationToken);
        Assert.Equal(KernelErrors.Unexpected, thrown.Error?.Code);
        Assert.DoesNotContain("no rate", thrown.Error!.Message, StringComparison.Ordinal);
        Assert.Null(thrown.Error.Inner);

        // 三种来法各写各的原因：抛出的异常写类型与消息并压成一行，失败结果写错误码与说明，平台库的写到哪张表
        failures.Add("acme", thrown.Error);
        failures.Add("gone", Error.Literal("DEMO_CONFLICT_001", "already closed"));
        failures.Add(TenantIds.Platform, "sys_email", new TimeoutException("too slow"));
        var failed = await sides.OutcomeAsync("demo.sweep", failures, cancellationToken);
        Assert.Equal(RuntimeErrors.SweepIncomplete, failed.Error?.Code);
        Assert.Equal(
            """
            Background job 'demo.sweep' failed in 3 places:
            Acme Pay (acme): InvalidOperationException: no rate for USD
            gone: [DEMO_CONFLICT_001] already closed
            Platform sys_email: TimeoutException: too slow
            """.ReplaceLineEndings("\n"),
            failed.Error!.Message);

        // 一处的原因过长截断，处数过多只列前五处
        var many = new SweepFailures();
        for (var index = 0; index < 7; index++)
        {
            many.Add($"t{index}", new InvalidOperationException(new string('x', 1000)));
        }

        var lines = (await sides.OutcomeAsync("demo.sweep", many, cancellationToken)).Error!.Message.Split('\n');
        Assert.Equal(7, lines.Length);
        Assert.Equal("t0: ".Length + 300, lines[1].Length);
        Assert.EndsWith("…", lines[1], StringComparison.Ordinal);
        Assert.Equal("2 more; see the logs for the reasons", lines[^1]);
    }

    /// <summary>
    /// 清理要分几步删的，后面一步失败时前面删掉的一起撤回
    /// </summary>
    /// <remarks>
    /// 用触发器挡住最后一步（只有 SQLite 的写法）；放开之后下一轮照常删掉
    /// </remarks>
    [Fact]
    public async Task MultiStepPurges_TakeBackEarlierSteps_WhenALaterOneFails()
    {
        await using var server = await BasicAppTestServer.StartAsync(_platform.ConnectionString, "sqlite", configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var old = DateTimeOffset.UtcNow.AddDays(-400);
        var message = await SeedOldMessageAsync(server, null);
        var notice = Guid.CreateVersion7();
        async Task ExecuteAsync(Func<ISqlSugarClient, Task> work)
        {
            await using var scope = server.Services.CreateAsyncScope();
            await work(scope.ServiceProvider.GetRequiredService<ISqlSugarClient>());
        }

        await ExecuteAsync(async client =>
        {
            await client.Insertable(new SysChatMessageReaction { Id = Guid.CreateVersion7(), TenantId = TenantIds.Platform, MessageId = message, UserId = Guid.CreateVersion7(), Emoji = "+1", CreatedAt = old }).ExecuteCommandAsync(TestContext.Current.CancellationToken);
            await client.Insertable(new SysNotification { Id = notice, TenantId = TenantIds.Platform, Title = "old", IsSystem = true, IsPublished = true, PublishedAt = old, ConcurrencyStamp = "s", CreatedAt = old }).ExecuteCommandAsync(TestContext.Current.CancellationToken);
            await client.Insertable(new SysUserNotification { Id = Guid.CreateVersion7(), TenantId = TenantIds.Platform, NotificationId = notice, UserId = Guid.CreateVersion7(), ConcurrencyStamp = "s", CreatedAt = old }).ExecuteCommandAsync(TestContext.Current.CancellationToken);
            await client.Ado.ExecuteCommandAsync("CREATE TRIGGER keep_messages BEFORE DELETE ON sys_chat_message BEGIN SELECT RAISE(ABORT, 'kept'); END");
            await client.Ado.ExecuteCommandAsync("CREATE TRIGGER keep_notices BEFORE DELETE ON sys_notification BEGIN SELECT RAISE(ABORT, 'kept'); END");
        });
        Task<int> EntriesAsync() => SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysUserNotification)).Queryable<SysUserNotification>().Where(u => u.NotificationId == notice).CountAsync(ctx.CancellationToken));

        Assert.Equal(RuntimeErrors.SweepIncomplete, (await RunAsync<ChatRetentionJob>(server, ChatRetentionJob.Name)).Error?.Code);
        Assert.Equal((1, 1), (await CountAsync<SysChatMessage>(server, null), await CountAsync<SysChatMessageReaction>(server, null)));
        Assert.Equal(RuntimeErrors.SweepIncomplete, (await RunAsync<MessageRetentionJob>(server, MessageRetentionJob.Name)).Error?.Code);
        Assert.Equal(1, await EntriesAsync());

        await ExecuteAsync(async client =>
        {
            await client.Ado.ExecuteCommandAsync("DROP TRIGGER keep_messages");
            await client.Ado.ExecuteCommandAsync("DROP TRIGGER keep_notices");
        });
        Assert.True((await RunAsync<ChatRetentionJob>(server, ChatRetentionJob.Name)).IsSuccess);
        Assert.Equal((0, 0), (await CountAsync<SysChatMessage>(server, null), await CountAsync<SysChatMessageReaction>(server, null)));
        Assert.True((await RunAsync<MessageRetentionJob>(server, MessageRetentionJob.Name)).IsSuccess);
        Assert.Equal(0, await EntriesAsync());
    }

    [Fact]
    public async Task Sweeps_ReachDedicatedDatabases_OnPostgres()
    {
        var host = PostgresDatabase.RequireServer();
        await using var platform = await PostgresDatabase.CreateAsync(host, "xihan_sweep");
        await using var dedicated = await PostgresDatabase.CreateAsync(host, "xihan_sweep_iso");
        // 没初始化的库不建：连接串指向的库还不存在
        await SweepScenarioAsync(platform.ConnectionString, dedicated.ConnectionString, $"{host.TrimEnd(';')};Database=xihan_sweep_absent_{Guid.NewGuid():N}", "postgresql");
    }
}
