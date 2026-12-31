// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证机器人消息的按钮与多语言
/// </summary>
/// <remarks>
/// 模板按语言各一份，正文与按钮都用这个群的语言，写死文字的按钮原样显示；链接与动作按钮的样子；
/// 动作只有机器人管理员点得动、只受理一次、失败可以再点，做完去掉按钮并回一句结果；<c>/language</c> 看与改会话的语言；
/// 登录地址被自动封禁时发告警，群里点一下就解封
/// </remarks>
public sealed class TelegramButtonTests : IDisposable
{
    private const string Token = "123456789:AAEexampleTOKEN_for-tests-only0";
    private const string Secret = "S3CR3T-token";
    private const string ClientIpHeader = "X-Test-Client-Ip";
    private const long Group = -100777;
    private const long Admin = 1001;
    private const long Member = 2002;

    private readonly TestDatabase _database = new();
    private readonly FakeBotApi _api = new();
    private long _updateId;

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Buttons_FollowTheLanguageOfTheChat_AndRunOnlyOnceForAdmins()
    {
        var (server, platform, _) = await StartAsync(builder => builder.Services.AddBotAction<ApproveAction>());
        await using var running = server;

        // 种子里已有中英两份，同一种语言不能再建一份；这里把英文那份改成自己的
        Assert.Equal(HttpStatusCode.Conflict, (await SendAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "bot-notification", channel = "Bot", language = "en-US", name = "Notice (en)", content = "Notice: **{{title}}**" }, platform)).Status);
        await RewriteEnglishAsync(server, platform);

        // 群换成英文：正文取英文那份，消息键的按钮也翻成英文，写死文字的原样；链接与动作两个一行（localhost 的链接 Telegram 不收，不带）
        Assert.Equal("Language changed to English.", await ReplyAsync(server, Group, Admin, "/language en-US"));
        await EnqueueAsync(server, "Deploy v7",
            BotButton.Link(NotificationMessages.BotButtonDetails, new Uri("https://app.example.com/release/7")),
            BotButton.Link("Local", new Uri("http://localhost:9100/release/7")),
            BotButton.Run("通过", ApproveAction.ActionCode, "v7", BotButtonStyle.Success));
        var sent = await WaitAsync("sendRichMessage");
        Assert.Equal((Group, "Notice: **Deploy v7**"), (sent["chat_id"]!.GetValue<long>(), TextOf(sent)));
        var row = Assert.Single(Keyboard(sent));
        Assert.Equal(["View details", "通过"], row.Select(static b => b["text"]!.GetValue<string>()));
        Assert.Equal("https://app.example.com/release/7", row[0]["url"]!.GetValue<string>());
        Assert.Equal("success", row[1]["style"]!.GetValue<string>());
        var approve = row[1]["callback_data"]!.GetValue<string>();

        // 动作只有机器人管理员点得动；别的会话拿着这个数据也没用
        Assert.Equal((true, "Only administrators can do this."), Alert(await ClickAsync(server, Member, approve)));
        Assert.Equal((true, "这个按钮已失效。"), Alert(await ClickAsync(server, Admin, approve, chatId: Admin)));
        Assert.Equal((true, "This button no longer works."), Alert(await ClickAsync(server, Admin, approve[..^1] + "9")));

        // 动作失败：原因弹给点的人看，占住的一起回滚，可以再点
        ApproveAction.Refusals = 1;
        Assert.Equal((true, "The delivery targets resolve to no active recipients."), Alert(await ClickAsync(server, Admin, approve)));

        // 做成了：去掉动作按钮（链接留着），用群的语言回一句结果
        var done = await ClickAsync(server, Admin, approve);
        Assert.Equal(["editMessageReplyMarkup", "sendRichMessage", "answerCallbackQuery"], done.Select(static c => c.Method));
        Assert.Equal(["View details"], Keyboard(done[0].Payload).SelectMany(static r => r).Select(static b => b["text"]!.GetValue<string>()));
        Assert.Equal("v7 approved (en-US)\nHandled by: Ann Lee (`1001`)", TextOf(done[1].Payload));

        // 再点：告诉他谁处理过了，动作不重复执行
        Assert.Equal((true, "Already handled by Ann Lee (1001)."), Alert(await ClickAsync(server, Admin, approve)));
        Assert.Equal(1, ApproveAction.Runs);

        // 后台没有日文的：用随程序发布的日文那份，按钮也按群的语言
        await SayAsync(server, Group, Admin, "/language ja-JP");
        await EnqueueAsync(server, "Deploy v8", BotButton.Link(NotificationMessages.BotButtonDetails, new Uri("https://app.example.com/release/8")));
        var fallback = await WaitAsync("sendRichMessage", skip: 1);
        Assert.Equal("**Deploy v8**", TextOf(fallback));
        Assert.Equal("詳細を見る", Assert.Single(Assert.Single(Keyboard(fallback)))["text"]!.GetValue<string>());
        await SettingsTestHost.InvokeAsync(server, null, async ctx => (await ctx.Services.GetRequiredService<IBotMessenger>().EnqueueAsync(ctx, new BotMessage(MessageTemplateCodes.BotLoginBan, [new("ip", "198.51.100.7"), new("window", "10"), new("failures", "5"), new("minutes", "30")]))).ValueOrThrow());
        Assert.StartsWith("**ログイン失敗が多すぎるため、自動的にブロックしました**\n\nアドレス：`198.51.100.7`", TextOf(await WaitAsync("sendRichMessage", skip: 2)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Language_IsKeptPerChat_AndDecidesTheTemplate()
    {
        var (server, platform, botId) = await StartAsync();
        await using var running = server;
        var chinese = "当前语言：简体中文";
        await RewriteEnglishAsync(server, platform);

        // 群里只有机器人管理员能用，给出其余语言的按钮；别人看与改都只回一句提示，不带按钮
        var refused = Assert.Single(await SayAsync(server, Group, Member, "/lang")).Payload;
        Assert.Equal("该命令仅管理员可用。", TextOf(refused));
        Assert.False(refused.ContainsKey("reply_markup"));
        var shown = Assert.Single(await SayAsync(server, Group, Admin, "/language")).Payload;
        Assert.StartsWith(chinese, TextOf(shown), StringComparison.Ordinal);
        Assert.Contains("`/language en-US`", TextOf(shown), StringComparison.Ordinal);
        Assert.DoesNotContain(Keyboard(shown).SelectMany(static r => r), static b => b["callback_data"]!.GetValue<string>() == "lang:zh-CN");
        Assert.Equal("该命令仅管理员可用。", await ReplyAsync(server, Group, Member, "/language en-US"));
        Assert.StartsWith("不认识语言「x\\_x」", await ReplyAsync(server, Group, Admin, "/lang x_x"), StringComparison.Ordinal);
        Assert.Equal("Language changed to English.", await ReplyAsync(server, Group, Admin, "/lang EN-us"));

        // 之后这个群的提示与通知都用英文，别的会话照旧
        Assert.StartsWith("ChatId: `", await ReplyAsync(server, Group, Member, "/myid"), StringComparison.Ordinal);
        Assert.StartsWith("ChatId：`", await ReplyAsync(server, Member, Member, "/myid"), StringComparison.Ordinal);
        await EnqueueAsync(server, "Weekly");
        Assert.Equal("Notice: **Weekly**", TextOf(await WaitAsync("sendRichMessage")));

        // 按钮改：群里不是管理员只弹提示，按钮留着；管理员选好后那条改成「已换成」，按钮去掉，别人点不了；私聊随意
        Assert.Equal((true, "Only administrators can do this."), Alert(await ClickAsync(server, Member, "lang:ja-JP")));
        foreach (var (user, chat) in new[] { (Admin, Group), (Member, Member) })
        {
            var changed = await ClickAsync(server, user, "lang:ja-JP", chatId: chat);
            Assert.Equal(["editMessageText", "answerCallbackQuery"], changed.Select(static c => c.Method));
            Assert.Equal((chat, 20L), (changed[0].Payload["chat_id"]!.GetValue<long>(), changed[0].Payload["message_id"]!.GetValue<long>()));
            Assert.Equal("言語を日本語に変更しました。", TextOf(changed[0].Payload));
            Assert.False(changed[0].Payload.ContainsKey("reply_markup"));
        }

        // 清除设置即跟着机器人的缺省语言走；机器人改了缺省语言，没设过的会话跟着变
        Assert.Equal("语言已换成简体中文。", await ReplyAsync(server, Group, Admin, "/language auto"));
        var (updated, bot) = await SendAsync(server, HttpMethod.Put, $"/api/telegram-bots/{botId}", new { name = "ops", adminUsers = $"{Admin}", allowedGroupChatIds = $"{Group}", broadcastChatIds = $"{Group}", language = "en-US" }, platform);
        Assert.Equal((HttpStatusCode.OK, "en-US"), (updated, bot.GetProperty("language").GetString()));
        Assert.True(await server.Services.GetRequiredService<TelegramBotManager>().RefreshAsync(CancellationToken.None));
        Assert.StartsWith("Current language: English", await ReplyAsync(server, Group, Admin, "/language"), StringComparison.Ordinal);
        // 私聊里谁都能看能改
        Assert.StartsWith("現在の言語", await ReplyAsync(server, Member, Member, "/language"), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Put, $"/api/telegram-bots/{botId}", new { name = "ops", language = "xx-YY" }, platform)).Status);
    }

    [Fact]
    public async Task LoginBan_IsAnnounced_AndLiftedFromTheGroup()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;
        const string attacker = "198.51.100.20";
        var settings = JsonSerializer.Serialize(new { isEnabled = true, windowMinutes = 10, maxFailures = 2, banMinutes = 5, maxBanMinutes = 20 });
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, "access.security.login-auto-ban", settings)).Status);

        // 封禁成立即告警，带上地址、原因与时长；登录的回答不受影响
        Assert.Equal("IDENTITY_DENIED_003", (await LoginFromAsync(server, attacker, "ghost-1", "wrong")).Body.GetProperty("code").GetString());
        Assert.Equal("IDENTITY_DENIED_003", (await LoginFromAsync(server, attacker, "ghost-2", "wrong")).Body.GetProperty("code").GetString());
        var alert = await WaitAsync("sendRichMessage");
        Assert.Equal($"**登录失败过多，已自动封禁**\n\n地址：`{attacker}`\n原因：10 分钟内登录失败 2 次\n时长：5 分钟，到期自动解封", TextOf(alert));
        var lift = Keyboard(alert)[0][0];
        Assert.Equal(("解除封禁", "danger"), (lift["text"]!.GetValue<string>(), lift["style"]!.GetValue<string>()));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await LoginFromAsync(server, attacker, "superadmin", "SuperAdmin@123")).Status);

        // 群里点一下：立即可登录，并在群里说明谁解的
        var done = await ClickAsync(server, Admin, lift["callback_data"]!.GetValue<string>());
        Assert.Equal($"已解除对 `{attacker}` 的封禁。\n处理人：Ann Lee (`1001`)", TextOf(done.Single(static c => c.Method == "sendRichMessage").Payload));
        Assert.Equal(HttpStatusCode.OK, (await LoginFromAsync(server, attacker, "superadmin", "SuperAdmin@123")).Status);

        // 已经在后台解封的：点按钮只说没封着
        await LoginFromAsync(server, attacker, "ghost-3", "wrong");
        await LoginFromAsync(server, attacker, "ghost-4", "wrong");
        var second = await WaitAsync("sendRichMessage", skip: 1);
        await SendAsync(server, HttpMethod.Post, "/api/login-bans:lift", new { ip = attacker }, platform);
        Assert.Equal((true, $"地址 {attacker} 没有被封禁。"), Alert(await ClickAsync(server, Admin, Keyboard(second)[0][0]["callback_data"]!.GetValue<string>())));
    }

    /// <summary>
    /// 起宿主并配好一个 Webhook 模式的机器人，广播到一个群
    /// </summary>
    private async Task<(BasicAppTestServer Server, string Platform, string BotId)> StartAsync(Action<WebApplicationBuilder>? configure = null)
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Notification:DispatchInterval", "00:00:00.100")]);
            builder.Services.AddSingleton<ITelegramHttp>(_api);
            configure?.Invoke(builder);
        }, configureApp: app => app.Use(async (http, next) =>
        {
            if (http.Request.Headers.TryGetValue(ClientIpHeader, out var ip))
            {
                http.Connection.RemoteIpAddress = IPAddress.Parse(ip.ToString());
            }

            await next();
        }));
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.ConfigKey, """{"enabled":true,"webhookBaseUrl":"https://bot.example.com/","managerRefreshSeconds":0}""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.SecretConfigKey, Secret)).Status);
        var (status, bot) = await SendAsync(server, HttpMethod.Post, "/api/telegram-bots", new { name = "ops", token = Token, adminUsers = $"{Admin}", allowedGroupChatIds = $"{Group}", broadcastChatIds = $"{Group}" }, platform);
        Assert.True(status == HttpStatusCode.Created, bot.ToString());
        Assert.Equal("zh-CN", bot.GetProperty("language").GetString());
        Assert.True(await server.Services.GetRequiredService<TelegramBotManager>().RefreshAsync(CancellationToken.None));
        return (server, platform, bot.GetProperty("id").GetString()!);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object body, string token)
    {
        var (response, payload) = await server.SendAsync(BasicAppTestServer.Request(method, path, JsonSerializer.Serialize(body), token));
        return (response.StatusCode, payload);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> LoginFromAsync(BasicAppTestServer server, string ip, string userName, string password)
    {
        var request = BasicAppTestServer.Request(HttpMethod.Post, "/api/auth:login", JsonSerializer.Serialize(new { userName, password }));
        request.Headers.Add(ClientIpHeader, ip);
        var (response, body) = await server.SendAsync(request);
        return (response.StatusCode, body);
    }

    // 把种子里系统通知的英文那份换成自己的写法，好与中文那份分开
    private static async Task RewriteEnglishAsync(BasicAppTestServer server, string token)
    {
        var (_, page) = await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", new { keyword = "bot-notification", filters = new[] { new { field = "language", @operator = "eq", value = "en-US" } } }, token);
        var id = Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        var (status, body) = await SendAsync(server, HttpMethod.Put, $"/api/message-templates/{id}", new { name = "Notice (en)", content = "Notice: **{{title}}**" }, token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
    }

    private static async Task EnqueueAsync(BasicAppTestServer server, string title, params BotButton[] buttons)
    {
        var queued = await SettingsTestHost.InvokeAsync(server, null, ctx => ctx.Services.GetRequiredService<IBotMessenger>().EnqueueAsync(ctx, new BotMessage("bot-notification", [new("title", title)], buttons)));
        Assert.Equal(1, queued.ValueOrThrow());
    }

    /// <summary>
    /// 群里点一下按钮，给回这次点击引起的调用
    /// </summary>
    private Task<List<(string Method, JsonObject Payload)>> ClickAsync(BasicAppTestServer server, long userId, string data, long chatId = Group)
        => DeliverAsync(server, new
        {
            update_id = ++_updateId,
            callback_query = new { id = $"cb{_updateId}", from = Person(userId), message = new { message_id = 20, chat = new { id = chatId, type = chatId < 0 ? "supergroup" : "private" } }, data },
        });

    private Task<List<(string Method, JsonObject Payload)>> SayAsync(BasicAppTestServer server, long chatId, long userId, string text)
        => DeliverAsync(server, new
        {
            update_id = ++_updateId,
            message = new { message_id = 10, chat = new { id = chatId, type = chatId < 0 ? "supergroup" : "private" }, from = Person(userId), text },
        });

    private async Task<string> ReplyAsync(BasicAppTestServer server, long chatId, long userId, string text)
    {
        var payload = Assert.Single(await SayAsync(server, chatId, userId, text)).Payload;
        return payload.ContainsKey("rich_message") ? TextOf(payload) : payload["text"]!.GetValue<string>();
    }

    private static object Person(long userId) => userId == Admin ? new { id = userId, first_name = "Ann", last_name = "Lee" } : new { id = userId, first_name = "Bob", last_name = "Ray" };

    private async Task<List<(string Method, JsonObject Payload)>> DeliverAsync(BasicAppTestServer server, object update)
    {
        var before = _api.Snapshot().Count;
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/telegram/ops") { Content = new StringContent(JsonSerializer.Serialize(update), Encoding.UTF8, "application/json") };
        request.Headers.Add(TelegramWebhookReceiver.SecretHeader, Secret);
        using var response = await server.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await server.Services.GetRequiredService<TelegramBotManager>().DrainAsync();
        return _api.Snapshot()[before..];
    }

    /// <summary>
    /// 等发送循环发出一条
    /// </summary>
    /// <remarks>
    /// 引用了别的消息的是对命令与按钮的回复，不算
    /// </remarks>
    private async Task<JsonObject> WaitAsync(string method, int skip = 0)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (_api.Snapshot().Where(c => c.Method == method && !c.Payload.ContainsKey("reply_parameters")).Skip(skip).Select(static c => c.Payload).FirstOrDefault() is { } payload)
            {
                return payload;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"'{method}' was not called.");
    }

    // 富消息的正文；发出时每行末尾补了两个空格，比对时去掉
    private static string TextOf(JsonObject payload) => payload["rich_message"]!["markdown"]!.GetValue<string>().Replace("  \n", "\n", StringComparison.Ordinal);

    private static List<List<JsonObject>> Keyboard(JsonObject payload)
        => [.. payload["reply_markup"]!["inline_keyboard"]!.AsArray().Select(static row => row!.AsArray().Select(static b => b!.AsObject()).ToList())];

    // 这次点击只弹了一句提示，没有别的动静
    private static (bool Alert, string Text) Alert(List<(string Method, JsonObject Payload)> calls)
    {
        var (method, payload) = Assert.Single(calls);
        Assert.Equal("answerCallbackQuery", method);
        return (payload["show_alert"]!.GetValue<bool>(), payload["text"]!.GetValue<string>());
    }

    /// <summary>
    /// 夹具动作：按排好的次数先拒绝，之后回一句带参数与语言的结果
    /// </summary>
    private sealed class ApproveAction : IBotAction
    {
        public const string ActionCode = "test.releases.approve";

        public static int Refusals { get; set; }

        public static int Runs { get; private set; }

        public string Code => ActionCode;

        public ValueTask<Result<string>> RunAsync(BotActionRequest request, InvocationContext context)
        {
            if (Refusals > 0)
            {
                Refusals--;
                return ValueTask.FromResult<Result<string>>(Error.Conflict("TEST_CONFLICT_001", NotificationMessages.NoRecipients));
            }

            Runs++;
            return ValueTask.FromResult<Result<string>>($"{request.Argument} approved ({request.Language})");
        }
    }

    /// <summary>
    /// 假的 Bot API
    /// </summary>
    /// <remarks>
    /// 记下每次调用；发送循环与更新处理在不同线程，读写同一把锁
    /// </remarks>
    private sealed class FakeBotApi : HttpMessageHandler, ITelegramHttp
    {
        private readonly List<(string Method, JsonObject Payload)> _calls = [];

        public HttpClient ClientFor(TelegramNetwork network) => new(this, disposeHandler: false);

        public List<(string Method, JsonObject Payload)> Snapshot()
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
            lock (_calls)
            {
                _calls.Add((method, payload));
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(method switch
                {
                    "getMe" => """{"ok":true,"result":{"id":999,"is_bot":true,"username":"ops_bot"}}""",
                    "sendMessage" or "sendRichMessage" or "editMessageText" => """{"ok":true,"result":{"message_id":20}}""",
                    _ => """{"ok":true,"result":true}""",
                }, Encoding.UTF8, "application/json"),
            };
        }
    }
}
