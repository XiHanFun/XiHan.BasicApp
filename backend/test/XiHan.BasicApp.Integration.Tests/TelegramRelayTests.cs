// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证 Telegram 群间中转
/// </summary>
/// <remarks>
/// A 群里点名的机器人说的话转到 B 群，B 群的回复引用原消息带回来，几条同时问也不串；回复改了跟着改；没等到按规则提示；
/// 别的机器人发来的命令不执行，转得太密的丢掉，成环的规则存不进去
/// </remarks>
public sealed class TelegramRelayTests : IDisposable
{
    private const string Token = "123456789:AAEexampleTOKEN_for-tests-only0";
    private const string Secret = "S3CR3T-token";
    private const long BotId = 999;
    private const long Source = -100501;
    private const long Target = -100502;
    private static readonly Sender _asker = new(5001, "Ask_Bot", IsBot: true);
    private static readonly Sender _answerer = new(5003, "answer_bot", IsBot: true);
    private static readonly Sender _human = new(2002, "bob", IsBot: false);

    private readonly TestDatabase _database = new();
    private readonly FakeBotApi _api = new();
    private long _updateId;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Questions_GoToTheOtherGroup_AndRepliesComeBackToTheRightOne()
    {
        var (server, platform, botId) = await StartAsync();
        await using var running = server;
        await CreateRuleAsync(server, platform, new { botId, sourceChatId = Source, sourceSenders = "@ask_bot", targetChatId = Target, targetSenders = "5003", pattern = @"\d+\.\d+|photo", template = "/check@answer_bot {{ text }}{{ if name }} ({{ name }}){{ end }}" });

        // 同时问两条：都按写法转过去（两个群都没写进群组白名单）
        var first = Assert.Single(await SayAsync(server, Source, 11, _asker, "check 1.1.1.1"));
        var second = Assert.Single(await SayAsync(server, Source, 12, _asker, "check 2.2.2.2"));
        Assert.Equal(("sendMessage", Target, "/check@answer_bot check 1.1.1.1 (Ask_Bot)"), (first.Method, ChatOf(first), first.Payload["text"]!.GetValue<string>()));
        Assert.False(first.Payload.ContainsKey("parse_mode"));

        // 后问的先回、先问的连回两条：都引用各自的提问带回去
        Assert.Equal([(12L, 22L)], Copies(await SayAsync(server, Target, 22, _answerer, "2.2.2.2 is fine", replyTo: second.MessageId)));
        Assert.Equal([(11L, 21L)], Copies(await SayAsync(server, Target, 21, _answerer, "looking up", replyTo: first.MessageId)));
        Assert.Equal([(11L, 23L)], Copies(await SayAsync(server, Target, 23, _answerer, "1.1.1.1 is risky", replyTo: first.MessageId)));

        // 图片复制过去，换上按写法拼的说明
        var photo = Assert.Single(await DeliverAsync(server, "message", Message(Source, 13, _asker, new JsonObject { ["photo"] = new JsonArray(new JsonObject { ["file_id"] = "f1" }), ["caption"] = "photo" })));
        Assert.Equal(("copyMessage", Target, Source, 13L, "/check@answer_bot photo (Ask_Bot)"), (photo.Method, ChatOf(photo), photo.Payload["from_chat_id"]!.GetValue<long>(), photo.Payload["message_id"]!.GetValue<long>(), photo.Payload["caption"]!.GetValue<string>()));

        // 不归中转管的：内容不对、发的人不在名单里、改过的提问、进群之类的服务消息；目标群里别人的回复、没引用的回复、引用了别的消息的回复
        Assert.Empty(await SayAsync(server, Source, 14, _asker, "hello"));
        Assert.Empty(await SayAsync(server, Source, 15, _human, "check 3.3.3.3"));
        Assert.Empty(await SayAsync(server, Source, 11, _asker, "check 4.4.4.4", kind: "edited_message"));
        Assert.Empty(await DeliverAsync(server, "message", Message(Source, 16, _asker, new JsonObject { ["new_chat_title"] = "1.1" })));
        Assert.Empty(await SayAsync(server, Target, 24, _human, "me too", replyTo: first.MessageId));
        Assert.Empty(await SayAsync(server, Target, 25, _answerer, "anyone?"));
        Assert.Empty(await SayAsync(server, Target, 26, _answerer, "that one", replyTo: 7));
    }

    [Fact]
    public async Task EditedReplies_AreUpdatedInTheSourceGroup()
    {
        var (server, platform, botId) = await StartAsync();
        await using var running = server;
        await CreateRuleAsync(server, platform, new { botId, sourceChatId = Source, sourceSenders = "ask_bot", targetChatId = Target, targetSenders = "answer_bot" });
        var asked = Assert.Single(await SayAsync(server, Source, 11, _asker, "1.1.1.1"));
        var brought = Assert.Single(await SayAsync(server, Target, 21, _answerer, "looking up", replyTo: asked.MessageId));

        // 文字就地改，连同格式；等待时间过了也照样改；晚到的旧内容不要
        await ExpireAsync(server);
        var entities = new JsonArray(new JsonObject { ["type"] = "bold", ["offset"] = 0, ["length"] = 4 });
        var stale = ++_updateId;
        var edited = Assert.Single(await SayAsync(server, Target, 21, _answerer, "Risk high", replyTo: asked.MessageId, kind: "edited_message", entities: entities));
        Assert.Equal(("editMessageText", Source, brought.MessageId, "Risk high"), (edited.Method, ChatOf(edited), edited.Payload["message_id"]!.GetValue<long>(), edited.Payload["text"]!.GetValue<string>()));
        Assert.Equal("bold", edited.Payload["entities"]![0]!["type"]!.GetValue<string>());
        Assert.Empty(await SayAsync(server, Target, 21, _answerer, "still looking", replyTo: asked.MessageId, kind: "edited_message", updateId: stale));

        // 图片没法照着改：重新带一份，再删掉旧的，之后改的是新的那份
        var photo = new JsonObject { ["photo"] = new JsonArray(new JsonObject { ["file_id"] = "f1" }), ["caption"] = "map" };
        var replaced = await DeliverAsync(server, "edited_message", Message(Target, 21, _answerer, photo, asked.MessageId));
        Assert.Equal(["copyMessage", "deleteMessage"], replaced.Select(static c => c.Method));
        Assert.Equal((Source, brought.MessageId), (ChatOf(replaced[1]), replaced[1].Payload["message_id"]!.GetValue<long>()));
        var again = Assert.Single(await SayAsync(server, Target, 21, _answerer, "done", replyTo: asked.MessageId, kind: "edited_message"));
        Assert.Equal(replaced[0].MessageId, again.Payload["message_id"]!.GetValue<long>());

        // 改动先到、原来那条后到：按改过的带回一次，后到的不再带
        var late = Assert.Single(await SayAsync(server, Source, 12, _asker, "2.2.2.2"));
        var original = ++_updateId;
        Assert.Equal([(12L, 22L)], Copies(await SayAsync(server, Target, 22, _answerer, "fine", replyTo: late.MessageId, kind: "edited_message")));
        Assert.Empty(await SayAsync(server, Target, 22, _answerer, "looking up", replyTo: late.MessageId, updateId: original));
    }

    [Fact]
    public async Task UnansweredQuestions_AreAnnounced_AndUnquotedRepliesGoToTheLatest()
    {
        var (server, platform, botId) = await StartAsync();
        await using var running = server;
        await CreateRuleAsync(server, platform, new { botId, sourceChatId = Source, sourceSenders = "ask_bot", targetChatId = Target, targetSenders = "answer_bot", waitMinutes = 3, notifyOnTimeout = true, acceptUnquoted = true });
        Assert.Single(await SayAsync(server, Source, 11, _asker, "one"));
        var second = Assert.Single(await SayAsync(server, Source, 12, _asker, "two"));

        // 没引用的算给最近一条还在等的，一条提问只收一条没引用的；等着的都有了回复，再来的不管
        Assert.Equal([(12L, 21L)], Copies(await SayAsync(server, Target, 21, _answerer, "answer two")));
        Assert.Equal([(12L, 22L)], Copies(await SayAsync(server, Target, 22, _answerer, "more on two", replyTo: second.MessageId)));
        Assert.Equal([(11L, 23L)], Copies(await SayAsync(server, Target, 23, _answerer, "answer one")));
        Assert.Empty(await SayAsync(server, Target, 24, _answerer, "chatting"));

        // 没等到：在来源群里引用原消息回一句，只回一次；过了时间的回复不再带回
        var third = Assert.Single(await SayAsync(server, Source, 13, _asker, "three"));
        await ExpireAsync(server);
        var notice = await WaitAsync("sendRichMessage");
        Assert.Equal((Source, 13L), (ChatOf(notice), notice.Payload["reply_parameters"]!["message_id"]!.GetValue<long>()));
        Assert.Equal("等了 3 分钟，没有等到回复。", notice.Payload["rich_message"]!["markdown"]!.GetValue<string>());
        Assert.Empty(await SayAsync(server, Target, 25, _answerer, "answer three", replyTo: third.MessageId));
        await Task.Delay(500, TestContext.Current.CancellationToken);
        Assert.Single(_api.Snapshot(), static c => c.Method == "sendRichMessage");
    }

    [Fact]
    public async Task OtherBots_OnlyReachTheRelay_AndFloodsAreDropped()
    {
        var (server, platform, botId) = await StartAsync(allowed: $"{Source}", fallback: true);
        await using var running = server;
        await CreateRuleAsync(server, platform, new { botId, sourceChatId = Source, sourceSenders = "ask_bot", targetChatId = Target, targetSenders = "answer_bot", pattern = "^ask" });

        // 别的机器人发来的命令与闲聊一概不理，兜底回复也不回；人发的、匿名管理员发的照常
        Assert.Empty(await SayAsync(server, Source, 11, _asker, "/myid"));
        Assert.Empty(await SayAsync(server, Source, 12, _answerer, "hi"));
        Assert.Equal("sendRichMessage", Assert.Single(await SayAsync(server, Source, 13, _human, "/myid")).Method);
        var anonymous = Message(Source, 14, new Sender(1087968824, "GroupAnonymousBot", IsBot: true), new JsonObject { ["text"] = "/myid", ["sender_chat"] = new JsonObject { ["id"] = Source, ["type"] = "supergroup" } });
        Assert.Equal("sendRichMessage", Assert.Single(await DeliverAsync(server, "message", anonymous)).Method);

        // 中转规则里的群只放行中转：目标群没进白名单，人在里面发命令不理
        Assert.Empty(await SayAsync(server, Target, 15, _human, "/start@other_bot"));

        // 机器人引用我们说的话不算新的提问；同一条 Update 重发不再转
        Assert.Empty(await SayAsync(server, Source, 16, _asker, "ask again", replyTo: 3, replyToUserId: BotId));
        Assert.Single(await SayAsync(server, Source, 17, _asker, "ask 1"));
        Assert.Empty(await SayAsync(server, Source, 17, _asker, "ask 1", updateId: _updateId));

        // 一分钟转满 10 条，多出来的丢掉
        for (var index = 2; index <= TelegramRelayRecords.MaxAsksPerMinute; index++)
        {
            Assert.Single(await SayAsync(server, Source, 17 + index, _asker, $"ask {index}"));
        }

        Assert.Empty(await SayAsync(server, Source, 90, _asker, "ask 11"));
    }

    [Fact]
    public async Task Rules_AreValidated_AndBelongToThePlatform()
    {
        var (server, platform, botId, tenant) = await StartWithTenantAsync();
        await using var running = server;
        object Rule(string sourceSenders = "ask_bot", string targetSenders = "answer_bot", long source = Source, long target = Target, string? pattern = null, string template = "{{text}}", int waitMinutes = 5, bool isEnabled = true, string? bot = null)
            => new { botId = bot ?? botId, sourceChatId = source, sourceSenders, targetChatId = target, targetSenders, pattern, template, waitMinutes, isEnabled };

        async Task<(HttpStatusCode, string?)> RejectAsync(object rule)
        {
            var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/telegram-relay-rules", rule, platform);
            return (status, body.TryGetProperty("code", out var code) ? code.GetString() : null);
        }

        // 每一项写错都存不进去
        Assert.Equal((HttpStatusCode.NotFound, "NOTIFICATION_NOTFOUND_009"), await RejectAsync(Rule(bot: Guid.NewGuid().ToString())));
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_022"), await RejectAsync(Rule(sourceSenders: "ask_bot,a b")));
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_022"), await RejectAsync(Rule(targetSenders: " , ")));
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_023"), await RejectAsync(Rule(pattern: "(")));
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_024"), await RejectAsync(Rule(target: Source)));
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_024"), await RejectAsync(Rule(source: 5)));
        Assert.Equal((HttpStatusCode.BadRequest, "NOTIFICATION_VALIDATION_007"), await RejectAsync(Rule(template: "{{ if text }}")));
        Assert.Equal(HttpStatusCode.BadRequest, (await RejectAsync(Rule(waitMinutes: 0))).Item1);

        // 名单规整成小写、不带 @、不重复
        var (created, rule) = await SendAsync(server, HttpMethod.Post, "/api/telegram-relay-rules", Rule(sourceSenders: "@Ask_Bot, ask_bot,5001"), platform);
        Assert.Equal((HttpStatusCode.Created, "ask_bot,5001", "ops"), (created, rule.GetProperty("sourceSenders").GetString(), rule.GetProperty("botName").GetString()));

        // 反过来再来一条就成环：直接的、隔着第三个群的都拦下；停用着能存，启用不了
        const long third = -100503;
        Assert.Equal((HttpStatusCode.Conflict, "NOTIFICATION_CONFLICT_015"), await RejectAsync(Rule("answer_bot", "ask_bot", Target, Source)));
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, "/api/telegram-relay-rules", Rule("answer_bot", "third_bot", Target, third), platform)).Status);
        Assert.Equal((HttpStatusCode.Conflict, "NOTIFICATION_CONFLICT_015"), await RejectAsync(Rule("third_bot", "5001", third, Source)));
        var (_, disabled) = await SendAsync(server, HttpMethod.Post, "/api/telegram-relay-rules", Rule("third_bot", "5001", third, Source, isEnabled: false), platform);
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(server, HttpMethod.Put, $"/api/telegram-relay-rules/{disabled.GetProperty("id").GetString()}", Rule("third_bot", "5001", third, Source), platform)).Status);

        // 列表按启用筛选，选项给出机器人；租户一侧没有这一页的权限
        var (_, page) = await SendAsync(server, HttpMethod.Post, "/api/telegram-relay-rules:list", new { filters = new[] { new { field = "isEnabled", @operator = "eq", value = "false" } } }, platform);
        Assert.Equal(disabled.GetProperty("id").GetString(), Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetString());
        var (_, options) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/telegram-relay-rules:options", token: platform));
        Assert.Equal("ops", Assert.Single(options.GetProperty("bots").EnumerateArray()).GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, "/api/telegram-relay-rules:list", new { }, tenant)).Status);

        // 删掉立即不再转
        Assert.Single(await SayAsync(server, Source, 11, _asker, "one"));
        var id = rule.GetProperty("id").GetString();
        var (deleted, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/telegram-relay-rules?ids={id}", token: platform));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Empty(await SayAsync(server, Source, 12, _asker, "two"));
    }

    private async Task<(BasicAppTestServer Server, string Platform, string BotId)> StartAsync(string? allowed = null, bool fallback = false)
    {
        var (server, platform, botId, _) = await StartWithTenantAsync(allowed, fallback);
        return (server, platform, botId);
    }

    private async Task<(BasicAppTestServer Server, string Platform, string BotId, string Tenant)> StartWithTenantAsync(string? allowed = null, bool fallback = false)
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Notification:DispatchInterval", "00:00:00.100")]);
            builder.Services.AddSingleton<ITelegramHttp>(_api);
        });
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.ConfigKey, """{"enabled":true,"webhookBaseUrl":"https://bot.example.com/","managerRefreshSeconds":0}""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.SecretConfigKey, Secret)).Status);
        var (status, bot) = await SendAsync(server, HttpMethod.Post, "/api/telegram-bots", new { name = "ops", token = Token, allowedGroupChatIds = allowed, enableFallbackReply = fallback }, platform);
        Assert.True(status == HttpStatusCode.Created, bot.ToString());
        Assert.True(await server.Services.GetRequiredService<TelegramBotManager>().RefreshAsync(CancellationToken.None));
        return (server, platform, bot.GetProperty("id").GetString()!, tenant);
    }

    private static async Task CreateRuleAsync(BasicAppTestServer server, string token, object rule)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/telegram-relay-rules", rule, token);
        Assert.True(status == HttpStatusCode.Created, body.ToString());
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object body, string token)
    {
        var (response, payload) = await server.SendAsync(BasicAppTestServer.Request(method, path, JsonSerializer.Serialize(body), token));
        return (response.StatusCode, payload);
    }

    /// <summary>
    /// 让转过去的提问都刚过等待时间
    /// </summary>
    private static async Task ExpireAsync(BasicAppTestServer server)
    {
        await using var scope = server.Services.CreateAsyncScope();
        var past = DateTimeOffset.UtcNow.AddSeconds(-1);
        await scope.ServiceProvider.GetRequiredService<ISqlSugarClient>().Updateable<SysTelegramRelayMessage>()
            .SetColumns(m => new SysTelegramRelayMessage { ExpiresAt = past })
            .Where(m => m.Direction == TelegramRelayDirection.Ask)
            .ExecuteCommandAsync(TestContext.Current.CancellationToken);
    }

    private static JsonObject Message(long chatId, long messageId, Sender sender, JsonObject content, long? replyTo = null, long replyToUserId = BotId)
    {
        content["message_id"] = messageId;
        content["chat"] = new JsonObject { ["id"] = chatId, ["type"] = "supergroup" };
        content["from"] = new JsonObject { ["id"] = sender.Id, ["is_bot"] = sender.IsBot, ["first_name"] = sender.Username, ["username"] = sender.Username };
        if (replyTo is { } quoted)
        {
            content["reply_to_message"] = new JsonObject { ["message_id"] = quoted, ["from"] = new JsonObject { ["id"] = replyToUserId, ["is_bot"] = true } };
        }

        return content;
    }

    private Task<List<Call>> SayAsync(BasicAppTestServer server, long chatId, long messageId, Sender sender, string text, long? replyTo = null, long replyToUserId = BotId, string kind = "message", JsonArray? entities = null, long? updateId = null)
    {
        var content = new JsonObject { ["text"] = text };
        if (entities is not null)
        {
            content["entities"] = entities;
        }

        return DeliverAsync(server, kind, Message(chatId, messageId, sender, content, replyTo, replyToUserId), updateId);
    }

    /// <summary>
    /// 投一条 Update，给回它引起的调用（超时提示由后台循环发，不算）
    /// </summary>
    private async Task<List<Call>> DeliverAsync(BasicAppTestServer server, string kind, JsonObject message, long? updateId = null)
    {
        var before = _api.Snapshot().Count;
        var update = new JsonObject { ["update_id"] = updateId ?? ++_updateId, [kind] = message };
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/telegram/ops") { Content = new StringContent(update.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Add(TelegramWebhookReceiver.SecretHeader, Secret);
        using var response = await server.Client.SendAsync(request, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await server.Services.GetRequiredService<TelegramBotManager>().DrainAsync();
        return _api.Snapshot()[before..];
    }

    private async Task<Call> WaitAsync(string method)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (_api.Snapshot().FirstOrDefault(c => c.Method == method) is { } call)
            {
                return call;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        throw new TimeoutException($"'{method}' was not called.");
    }

    private static long ChatOf(Call call) => call.Payload["chat_id"]!.GetValue<long>();

    // 带回来源群的几条：引用的提问与复制的回复
    private static List<(long Quoted, long Copied)> Copies(List<Call> calls)
    {
        Assert.All(calls, static c => Assert.Equal(("copyMessage", Source, Target), (c.Method, ChatOf(c), c.Payload["from_chat_id"]!.GetValue<long>())));
        return [.. calls.Select(static c => (c.Payload["reply_parameters"]!["message_id"]!.GetValue<long>(), c.Payload["message_id"]!.GetValue<long>()))];
    }

    private sealed record Sender(long Id, string Username, bool IsBot);

    private sealed record Call(string Method, JsonObject Payload, long MessageId);

    /// <summary>
    /// 假的 Bot API
    /// </summary>
    /// <remarks>
    /// 记下每次调用；发出的消息编号各不相同，从 1000 起
    /// </remarks>
    private sealed class FakeBotApi : HttpMessageHandler, ITelegramHttp
    {
        private readonly List<Call> _calls = [];

        public HttpClient ClientFor(TelegramNetwork network) => new(this, disposeHandler: false);

        public List<Call> Snapshot()
        {
            lock (_calls)
            {
                return [.. _calls];
            }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var method = request.RequestUri!.Segments[^1];
            var payload = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!.AsObject();
            long messageId;
            lock (_calls)
            {
                messageId = 1000 + _calls.Count;
                _calls.Add(new Call(method, payload, messageId));
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(method switch
                {
                    "getMe" => $$$"""{"ok":true,"result":{"id":{{{BotId}}},"is_bot":true,"username":"ops_bot"}}""",
                    "sendMessage" or "sendRichMessage" or "copyMessage" or "editMessageText" => $$$"""{"ok":true,"result":{"message_id":{{{messageId}}}}}""",
                    _ => """{"ok":true,"result":true}""",
                }, Encoding.UTF8, "application/json"),
            };
        }
    }
}
