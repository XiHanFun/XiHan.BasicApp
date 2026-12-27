// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Leadership;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证 Telegram 群绑定与长轮询选主
/// </summary>
/// <remarks>
/// 夹具登记绑定主体类型 <c>test.party</c>（每侧几个主体）与命令 <c>/who</c>（回显绑定上下文与按绑定渲染的模板）：
/// 管理员给本侧的主体生成绑定码，群里 <c>/bind</c> 转为待确认，确认后生效、视同在群组白名单里；码只认一次、过期不认；确认、解绑与取消请求后群里各收到一句，用群选过的语言；模板按「绑定的所属侧 → 平台」找最近一级；
/// 各侧只看得到、只确认与解绑自己的，一个群只能绑一个主体，解绑即失效
/// 选主：两个实例只有持有领导租约的那个启动机器人并轮询，持有者的租约过期后另一个接手、原来的停下，交出租约后又能被拿回
/// </remarks>
public sealed partial class TelegramBindingTests : IDisposable
{
    private const string Token = "123456789:AAEexampleTOKEN_for-tests-only0";
    private const string Secret = "S3CR3T-token";
    private const string Kind = "test.party";

    private readonly TestDatabase _database = new();
    private readonly FakeBotApi _api = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Bindings_IssueBindConfirmAndUnbind_PerSide()
    {
        var (server, platform, contoso) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            // 唤醒可能早于提交，取不到的等下一轮：间隔调短，免得一轮就超过等待的时限
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Notification:DispatchInterval", "00:00:00.100")]);
            builder.Services.AddSingleton<ITelegramHttp>(_api);
            builder.Services.AddTelegramBindingOwner<PartyOwner>();
            builder.Services.AddScoped<ITelegramCommandHandler, WhoCommand>();
        });
        await using var running = server;
        var fabrikam = await TenantAdminAsync(server, platform, "fabrikam");
        var manager = server.Services.GetRequiredService<TelegramBotManager>();

        // Webhook 模式、群组白名单为空：没绑定的群一律不理
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.ConfigKey, """{"enabled":true,"webhookBaseUrl":"https://bot.example.com/","managerRefreshSeconds":0}""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.SecretConfigKey, Secret)).Status);
        var (botStatus, bot) = await SendAsync(server, HttpMethod.Post, "/api/telegram-bots", new { name = "ops", token = Token }, platform);
        Assert.True(botStatus == HttpStatusCode.Created, bot.ToString());
        var botId = bot.GetProperty("id").GetString()!;
        Assert.True(await manager.RefreshAsync(CancellationToken.None));

        // 模板：平台的一份，租户的覆盖随后再建
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "tg-who", channel = "Bot", name = "Who", content = "platform {{ name }}" }, platform)).Status);

        // 生成绑定码的选项与主体候选只给本侧的
        var (optionsStatus, options) = await SendAsync(server, HttpMethod.Get, "/api/telegram-chat-bindings:options", null, contoso);
        Assert.True(optionsStatus == HttpStatusCode.OK, options.ToString());
        Assert.Contains(options.GetProperty("ownerKinds").EnumerateArray(), static k => k.GetProperty("kind").GetString() == Kind);
        Assert.Equal(["ops"], options.GetProperty("bots").EnumerateArray().Select(static b => b.GetProperty("name").GetString()).ToList());
        var (_, owners) = await SendAsync(server, HttpMethod.Get, $"/api/telegram-chat-bindings:owners?ownerKind={Kind}&keyword=shang", null, contoso);
        Assert.Equal(["c1"], owners.GetProperty("items").EnumerateArray().Select(static o => o.GetProperty("key").GetString()).ToList());
        Assert.Equal("NOTIFICATION_NOTFOUND_010", (await SendAsync(server, HttpMethod.Get, "/api/telegram-chat-bindings:owners?ownerKind=test.nope", null, contoso)).Body.GetProperty("code").GetString());

        // 生成：机器人、主体类型与本侧的主体都要对；明文只给这一次
        Assert.Equal("NOTIFICATION_NOTFOUND_009", (await IssueAsync(server, contoso, Guid.NewGuid().ToString(), "c1")).Body.GetProperty("code").GetString());
        Assert.Equal("NOTIFICATION_NOTFOUND_010", (await IssueAsync(server, contoso, botId, "c1", kind: "test.nope")).Body.GetProperty("code").GetString());
        Assert.Equal("NOTIFICATION_NOTFOUND_011", (await IssueAsync(server, contoso, botId, "f1")).Body.GetProperty("code").GetString());
        var (issuedStatus, issued) = await IssueAsync(server, contoso, botId, "c1");
        Assert.True(issuedStatus == HttpStatusCode.Created, issued.ToString());
        var code = issued.GetProperty("code").GetString()!;
        Assert.Matches(CodePattern(), code);
        Assert.Equal("/bind@ops_bot " + code, issued.GetProperty("command").GetString());
        var bindingId = issued.GetProperty("id").GetString()!;

        // 没绑定的群：普通命令不理；/bind 常驻，不带码、私聊、码不对各有提示
        Assert.Empty(await DeliverAsync(server, Message(1, -100100, 3003, "/who", title: "Contoso Ops")));
        Assert.Equal(["请发送 /bind 绑定码（绑定码在管理后台的「Telegram 群绑定」页生成）。"], Texts(await DeliverAsync(server, Message(2, -100100, 3003, "/bind"))));
        Assert.Equal(["请在要绑定的群里发送 /bind。"], Texts(await DeliverAsync(server, Message(3, 3003, 3003, "/bind " + code, chatType: "private"))));
        Assert.Equal(["绑定码无效或已过期，请在管理后台重新生成。"], Texts(await DeliverAsync(server, Message(4, -100100, 3003, "/bind ABCD-EFGH-JKLM"))));

        // /bind 码（不分大小写、连字符可省）：转为待确认，记下群名与发起人；同一个码再用不认
        Assert.Equal(["已收到绑定请求，管理员在后台确认后生效。"], Texts(await DeliverAsync(server, Message(5, -100100, 3003, "/bind " + code.Replace("-", string.Empty, StringComparison.Ordinal).ToLowerInvariant(), title: "Contoso Ops"))));
        Assert.Equal(["绑定码无效或已过期，请在管理后台重新生成。"], Texts(await DeliverAsync(server, Message(6, -100200, 3003, "/bind " + code))));
        var awaiting = Assert.Single(await ListAsync(server, contoso));
        Assert.Equal(("AwaitingConfirmation", -100100L, "Contoso Ops", 3003L, "Contoso Shanghai", "ops"), (awaiting.GetProperty("status").GetString(), awaiting.GetProperty("chatId").GetInt64(), awaiting.GetProperty("chatTitle").GetString(), awaiting.GetProperty("requestedBy").GetInt64(), awaiting.GetProperty("ownerName").GetString(), awaiting.GetProperty("botName").GetString()));

        // 过期的码不认
        var (_, expiring) = await IssueAsync(server, contoso, botId, "c2");
        var expiringId = Guid.Parse(expiring.GetProperty("id").GetString()!);
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var bindings = ctx.Services.GetRequiredService<IRepository<SysTelegramChatBinding, Guid>>();
            var row = (await bindings.FindAsync(expiringId, ctx.CancellationToken)).ValueOrThrow();
            row.CodeExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1);
            Assert.True((await bindings.UpdateAsync(row, ctx.CancellationToken)).IsSuccess);
            return true;
        });
        Assert.Equal(["绑定码无效或已过期，请在管理后台重新生成。"], Texts(await DeliverAsync(server, Message(7, -100300, 3003, "/bind " + expiring.GetProperty("code").GetString()))));

        // 待确认的群还不算绑定，也还没收到「绑定成功」
        Assert.Empty(await DeliverAsync(server, Message(8, -100100, 3003, "/who")));
        Assert.Empty(_api.RichTexts());

        // 跨侧：别的租户与平台看不到、确认不了、解绑不了
        Assert.Empty(await ListAsync(server, fabrikam));
        Assert.Empty(await ListAsync(server, platform));
        Assert.Equal("NOTIFICATION_NOTFOUND_012", FailedCode(await SendAsync(server, HttpMethod.Post, "/api/telegram-chat-bindings:confirm", new { ids = new[] { bindingId } }, fabrikam)));
        Assert.Equal("NOTIFICATION_NOTFOUND_012", FailedCode(await SendAsync(server, HttpMethod.Delete, $"/api/telegram-chat-bindings?ids={bindingId}", null, platform)));

        // 确认：只有待确认的能确认；生效后群视同在白名单里，处理器拿到所属侧、主体类型与键，模板先看所属侧的、没有取平台的
        Assert.Equal("NOTIFICATION_CONFLICT_010", FailedCode(await SendAsync(server, HttpMethod.Post, "/api/telegram-chat-bindings:confirm", new { ids = new[] { expiringId.ToString() } }, contoso)));
        var (confirmedStatus, confirmed) = await SendAsync(server, HttpMethod.Post, "/api/telegram-chat-bindings:confirm", new { ids = new[] { bindingId } }, contoso);
        Assert.True(confirmedStatus == HttpStatusCode.OK, confirmed.ToString());
        Assert.Equal([bindingId], confirmed.GetProperty("succeeded").EnumerateArray().Select(static i => i.GetString()).ToList());

        // 租户确认的，也由平台的机器人发到那个群；没确认成的不发
        await WaitAsync(() => _api.RichTexts().Count > 0);
        Assert.Equal("NOTIFICATION_CONFLICT_010", FailedCode(await SendAsync(server, HttpMethod.Post, "/api/telegram-chat-bindings:confirm", new { ids = new[] { bindingId } }, contoso)));
        Assert.Equal([(-100100L, "绑定成功，管理员已确认。")], _api.RichTexts());
        Assert.Equal(["contoso|test.party|c1|platform Contoso Shanghai"], Texts(await DeliverAsync(server, Message(9, -100100, 3003, "/who"))));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "tg-who", channel = "Bot", name = "Who", content = "contoso {{ name }}" }, contoso)).Status);
        Assert.Equal(["contoso|test.party|c1|contoso Contoso Shanghai"], Texts(await DeliverAsync(server, Message(10, -100100, 3003, "/who"))));

        // 平台一侧的绑定只取平台的模板；私聊没有绑定
        var platformCode = (await IssueAsync(server, platform, botId, "hq")).Body;
        Assert.Equal(["已收到绑定请求，管理员在后台确认后生效。"], Texts(await DeliverAsync(server, Message(11, -100400, 4004, platformCode.GetProperty("command").GetString()!))));
        Assert.True((await server.Services.GetRequiredService<TelegramChatLanguages>().SetAsync(Guid.Parse(botId), -100400, "en-US", CancellationToken.None)).IsSuccess);
        Assert.Empty(FailedCodes(await SendAsync(server, HttpMethod.Post, "/api/telegram-chat-bindings:confirm", new { ids = new[] { platformCode.GetProperty("id").GetString() } }, platform)));

        // 群里选过语言的，用那种语言
        await WaitAsync(() => _api.RichTexts().Count > 1);
        Assert.Equal((-100400L, "Binding complete. An administrator has confirmed it."), _api.RichTexts()[^1]);
        Assert.Equal(["platform|test.party|hq|platform Headquarters"], Texts(await DeliverAsync(server, Message(12, -100400, 4004, "/who"))));
        Assert.Equal(["none|||platform \\-"], Texts(await DeliverAsync(server, Message(13, 4004, 4004, "/who", chatType: "private"))));

        // 一个群只绑一个主体：别的租户拿码来绑已生效的群不认
        var fabrikamCode = (await IssueAsync(server, fabrikam, botId, "f1")).Body;
        Assert.Equal(["本群已经绑定（或正在等待确认），先在管理后台解绑再重新绑定。"], Texts(await DeliverAsync(server, Message(14, -100100, 5005, "/bind " + fabrikamCode.GetProperty("code").GetString()))));

        // 解绑即失效（缓存随提交失效），群里收到一句；一起作废的没用掉的码没有群，不发；群又能用别的码绑
        Assert.Empty(FailedCodes(await SendAsync(server, HttpMethod.Delete, $"/api/telegram-chat-bindings?ids={expiringId}&ids={bindingId}", null, contoso)));
        await WaitAsync(() => _api.RichTexts().Count > 2);
        Assert.Equal((-100100L, "本群的绑定已被管理员解除。"), _api.RichTexts()[^1]);
        Assert.Empty(await DeliverAsync(server, Message(15, -100100, 3003, "/who")));
        Assert.Equal(["已收到绑定请求，管理员在后台确认后生效。"], Texts(await DeliverAsync(server, Message(16, -100100, 5005, "/bind " + fabrikamCode.GetProperty("code").GetString()))));
        var requested = Assert.Single(await ListAsync(server, fabrikam));
        Assert.Equal("AwaitingConfirmation", requested.GetProperty("status").GetString());

        // 没确认就解绑：群里收到的是请求被取消，前后一共四句
        Assert.Empty(FailedCodes(await SendAsync(server, HttpMethod.Delete, $"/api/telegram-chat-bindings?ids={requested.GetProperty("id").GetString()}", null, fabrikam)));
        await WaitAsync(() => _api.RichTexts().Count > 3);
        Assert.Equal((-100100L, "绑定请求已被管理员取消。"), _api.RichTexts()[^1]);
        Assert.Equal(4, _api.RichTexts().Count);
    }

    [Fact]
    public async Task LongPolling_OnlyTheLeaseHolderPolls_AndAnotherTakesOver()
    {
        var leases = new SharedLeases();
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddSingleton<ITelegramHttp>(_api);
            builder.Services.AddSingleton(leases.For("a"));
        });
        await using var running = server;
        var first = server.Services.GetRequiredService<TelegramBotManager>();

        // 长轮询：实例 a 拿到租约，启动机器人并轮询
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.ConfigKey, """{"enabled":true,"managerRefreshSeconds":0}""")).Status);
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, "/api/telegram-bots", new { name = "ops", token = Token }, platform)).Status);
        Assert.True(await first.RefreshAsync(CancellationToken.None));
        Assert.True(first.IsPollingLeader);
        Assert.Equal("a", leases.HolderOf(TelegramBotManager.PollingLease));
        await WaitAsync(() => _api.Polls > 0);

        // 实例 b（自己的运行时、出站与 Bot API）：没选上，不启动机器人、不调 Bot API
        var second = new FakeBotApi();
        var runtime = new TelegramRuntime();
        var notifier = ActivatorUtilities.CreateInstance<TelegramNotifier>(server.Services, new TelegramApi(second), runtime);
        var dispatcher = ActivatorUtilities.CreateInstance<TelegramDispatcher>(server.Services, runtime, notifier);
        using var other = ActivatorUtilities.CreateInstance<TelegramBotManager>(server.Services, runtime, notifier, dispatcher, leases.For("b"));
        Assert.True(await other.RefreshAsync(CancellationToken.None));
        Assert.False(other.IsPollingLeader);
        Assert.Empty(runtime.Bots);
        Assert.Empty(second.Calls);
        Assert.Equal(0, second.Polls);

        // a 挂了（租约过期、不再续）：b 接手，启动机器人并轮询；a 再刷新时续不上、停下轮询
        leases.Expire(TelegramBotManager.PollingLease, heir: "b");
        Assert.True(await other.RefreshAsync(CancellationToken.None));
        Assert.True(other.IsPollingLeader);
        Assert.Equal(["getMe", "deleteWebhook", "setMyCommands", "setMyCommands"], second.Methods());
        await WaitAsync(() => second.Polls > 0);
        Assert.True(await first.RefreshAsync(CancellationToken.None));
        Assert.False(first.IsPollingLeader);
        Assert.Empty(server.Services.GetRequiredService<TelegramRuntime>().Bots);
        var polled = _api.Polls;
        await Task.Delay(300);
        Assert.Equal(polled, _api.Polls);

        // b 下线即交出租约，a 又能拿回
        await other.StopAsync();
        Assert.False(other.IsPollingLeader);
        Assert.NotEqual("b", leases.HolderOf(TelegramBotManager.PollingLease));
        Assert.True(await first.RefreshAsync(CancellationToken.None));
        Assert.True(first.IsPollingLeader);
        Assert.Equal("a", leases.HolderOf(TelegramBotManager.PollingLease));
    }

    [GeneratedRegex("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$")]
    private static partial Regex CodePattern();

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token)
    {
        var (response, payload) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, payload);
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> IssueAsync(BasicAppTestServer server, string token, string botId, string key, string kind = Kind)
        => SendAsync(server, HttpMethod.Post, "/api/telegram-chat-bindings", new { botId, ownerKind = kind, ownerKey = key, validMinutes = 30 }, token);

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string token)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/telegram-chat-bindings:list", new { page = new { index = 1, size = 50 } }, token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body.GetProperty("items").EnumerateArray().ToList();
    }

    private static List<string?> FailedCodes((HttpStatusCode Status, JsonElement Body) result)
    {
        Assert.True(result.Status == HttpStatusCode.OK, result.Body.ToString());
        return result.Body.GetProperty("failed").EnumerateArray().Select(static f => f.GetProperty("code").GetString()).ToList();
    }

    private static string? FailedCode((HttpStatusCode Status, JsonElement Body) result) => Assert.Single(FailedCodes(result));

    private static async Task<string> TenantAdminAsync(BasicAppTestServer server, string platform, string tenantId)
    {
        var enterprise = await EditionsTests.EditionIdAsync(server, platform, "enterprise");
        var (created, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"{{tenantId}}","name":"{{tenantId}}","editionId":"{{enterprise}}"}""", platform));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var (initialized, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{body.GetProperty("id").GetString()}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", platform));
        Assert.Equal(HttpStatusCode.OK, initialized.StatusCode);
        return (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", tenantId)).GetProperty("accessToken").GetString()!;
    }

    private static string Message(long updateId, long chatId, long userId, string text, string chatType = "supergroup", string? title = null)
        => JsonSerializer.Serialize(new { update_id = updateId, message = new { message_id = 10, chat = new { id = chatId, type = chatType, title }, from = new { id = userId }, text } });

    // 纯文本与富消息都算，富消息里换行前的两个空格去掉
    private static List<string?> Texts(IEnumerable<JsonObject> calls) => calls
        .Select(static c => c["text"]?.GetValue<string>() ?? c["rich_message"]?["markdown"]?.GetValue<string>().Replace("  \n", "\n", StringComparison.Ordinal))
        .Where(static t => t is not null)
        .ToList();

    private static async Task WaitAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 100 && !condition(); attempt++)
        {
            await Task.Delay(50);
        }

        Assert.True(condition());
    }

    private async Task<List<JsonObject>> DeliverAsync(BasicAppTestServer server, string body)
    {
        var before = _api.Calls.Count;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/telegram/ops") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        request.Headers.Add(TelegramWebhookReceiver.SecretHeader, Secret);
        using var response = await server.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await server.Services.GetRequiredService<TelegramBotManager>().DrainAsync();
        lock (_api.Calls)
        {
            return _api.Calls.Skip(before).Select(static c => c.Payload).ToList();
        }
    }

    /// <summary>
    /// 假的 Bot API
    /// </summary>
    /// <remarks>
    /// 记下除 <c>getUpdates</c> 之外的调用；长轮询只计次数、每次稍等后回空
    /// </remarks>
    private sealed class FakeBotApi : HttpMessageHandler, ITelegramHttp
    {
        private int _polls;

        public List<(string Method, JsonObject Payload)> Calls { get; } = [];

        public int Polls => Volatile.Read(ref _polls);

        public HttpClient ClientFor(TelegramNetwork network) => new(this, disposeHandler: false);

        public List<string> Methods()
        {
            lock (Calls)
            {
                return Calls.Select(static c => c.Method).ToList();
            }
        }

        // 发送循环发到群里的；引用了别的消息的是对命令的回复，不算
        public List<(long ChatId, string Text)> RichTexts()
        {
            lock (Calls)
            {
                return Calls.Where(static c => c.Method == "sendRichMessage" && !c.Payload.ContainsKey("reply_parameters")).Select(static c => (c.Payload["chat_id"]!.GetValue<long>(), c.Payload["rich_message"]!["markdown"]!.GetValue<string>())).ToList();
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var method = request.RequestUri!.Segments[^1];
            var payload = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
            if (method == "getUpdates")
            {
                Interlocked.Increment(ref _polls);
                await Task.Delay(20, cancellationToken);
                return Respond("""{"ok":true,"result":[]}""");
            }

            lock (Calls)
            {
                Calls.Add((method, payload));
            }

            return method switch
            {
                "getMe" => Respond("""{"ok":true,"result":{"id":999,"is_bot":true,"username":"ops_bot"}}"""),
                "sendMessage" => Respond("""{"ok":true,"result":{"message_id":100}}"""),
                _ => Respond("""{"ok":true,"result":true}"""),
            };
        }

        private static HttpResponseMessage Respond(string json) => new(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
    }

    /// <summary>
    /// 几个实例共用的假租约
    /// </summary>
    /// <remarks>
    /// 每个实例各拿一个按名字区分的选举；<see cref="Expire"/> 模拟持有者挂掉：租约过期、不再能续，并且只留给指定的实例接手
    /// </remarks>
    private sealed class SharedLeases
    {
        private readonly Lock _gate = new();
        private readonly Dictionary<string, Lease> _leases = new(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _heirs = new(StringComparer.Ordinal);

        public ILeaderElection For(string instance) => new Election(this, instance);

        public string? HolderOf(JobName resource)
        {
            lock (_gate)
            {
                return _leases.TryGetValue(resource.Value, out var lease) && lease.IsHeld ? lease.Holder : null;
            }
        }

        public void Expire(JobName resource, string heir)
        {
            lock (_gate)
            {
                _leases[resource.Value].Expired = true;
                _heirs[resource.Value] = heir;
            }
        }

        private Result<LeaderLease> Acquire(JobName resource, string instance)
        {
            lock (_gate)
            {
                if ((_leases.TryGetValue(resource.Value, out var current) && current.IsHeld) || (_heirs.TryGetValue(resource.Value, out var heir) && heir != instance))
                {
                    return Error.Conflict(SchedulingErrors.LeaseHeld, SchedulingMessages.LeaseHeld, MessageArguments.Of(("resource", resource.Value)));
                }

                _heirs.Remove(resource.Value);
                var lease = new Lease(resource, instance);
                _leases[resource.Value] = lease;
                return Result.Success<LeaderLease>(lease);
            }
        }

        private sealed class Election(SharedLeases leases, string instance) : ILeaderElection
        {
            public ValueTask<Result<LeaderLease>> TryAcquireAsync(JobName resource, TimeSpan timeToLive, CancellationToken cancellationToken)
                => ValueTask.FromResult(leases.Acquire(resource, instance));
        }

        private sealed class Lease(JobName resource, string holder) : LeaderLease(resource, holder)
        {
            public bool Expired { get; set; }

            public bool Released { get; private set; }

            public override DateTimeOffset ExpiresAt => DateTimeOffset.MaxValue;

            public override bool IsHeld => !Expired && !Released;

            public override ValueTask<Result> RenewAsync(CancellationToken cancellationToken)
                => ValueTask.FromResult(IsHeld ? Result.Success() : Result.Failure(Error.Conflict(SchedulingErrors.LeaseHeld, SchedulingMessages.LeaseHeld, MessageArguments.Of(("resource", Resource.Value)))));

            public override ValueTask<Result> ReleaseAsync(CancellationToken cancellationToken)
            {
                Released = true;
                return ValueTask.FromResult(Result.Success());
            }
        }
    }

    /// <summary>
    /// 夹具的绑定主体：每侧几个
    /// </summary>
    private sealed class PartyOwner : ITelegramBindingOwner
    {
        private static readonly Dictionary<string, TelegramBindingOwnerOption[]> _sides = new(StringComparer.Ordinal)
        {
            [TenantIds.Platform] = [new("hq", "Headquarters")],
            ["contoso"] = [new("c1", "Contoso Shanghai"), new("c2", "Contoso Beijing")],
            ["fabrikam"] = [new("f1", "Fabrikam Berlin")],
        };

        public string Kind => TelegramBindingTests.Kind;

        public string LabelKey => "test.party.label";

        public ValueTask<Result<IReadOnlyList<TelegramBindingOwnerOption>>> SearchAsync(TelegramBindingOwnerQuery query, InvocationContext context)
        {
            var options = _sides.GetValueOrDefault(SideRows.SideOf(context)) ?? [];
            IReadOnlyList<TelegramBindingOwnerOption> found = query.Keys is { } keys
                ? options.Where(o => keys.Contains(o.Key)).ToList()
                : options.Where(o => query.Keyword is null || o.Label.Contains(query.Keyword, StringComparison.OrdinalIgnoreCase)).Take(query.Limit).ToList();
            return ValueTask.FromResult(Result.Success(found));
        }
    }

    /// <summary>
    /// 回显绑定上下文与按绑定渲染的模板 <c>tg-who</c>
    /// </summary>
    private sealed class WhoCommand : ITelegramCommandHandler
    {
        public TelegramCommand Command { get; } = new("/who", "who");

        public async Task HandleAsync(TelegramContext context, IReadOnlyList<string> arguments)
        {
            var binding = context.Binding;
            var rendered = await context.RenderAsync("tg-who", new Dictionary<string, object?> { ["name"] = binding?.OwnerName ?? "-" });
            await context.ReplyAsync($"{binding?.OwnerTenantId ?? "none"}|{binding?.OwnerKind}|{binding?.OwnerKey}|{(rendered.TryGetValue(out var text) ? text : rendered.Error!.Code)}");
        }
    }
}
