// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证 Telegram 上传图片与文件，以及群里的中英互译
/// </summary>
/// <remarks>
/// 上传：multipart 表单的参数、文件名与内容，重试时重新组正文，审计记说明或文件名
/// 互译：每个机器人自己开，含汉字译成英文、其余译成中文，引用原消息；命令、私聊、机器人发的与只有单号网址的不译，模型失败不回群里
/// </remarks>
public sealed class TelegramMediaTests : IDisposable
{
    private const string Token = "123456789:AAEexampleTOKEN_for-tests-only0";
    private const string Secret = "S3CR3T-token";
    private const long Group = -100500;

    private readonly TestDatabase _database = new();
    private readonly RecordingBotApi _api = new();
    private readonly FakeOpenAIHandler _model = new();

    public void Dispose()
    {
        _database.Dispose();
        _api.Dispose();
        _model.Dispose();
    }

    [Fact]
    public async Task Files_AreUploadedAsAForm_AndRetriedWithTheWholeContent()
    {
        var (server, _, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: Configure);
        await using var running = server;
        var notifier = server.Services.GetRequiredService<TelegramNotifier>();
        var bot = new TelegramBot(Guid.NewGuid(), "ops", Token, [], [], [], false);
        byte[] image = [0x89, 0x50, 0x4E, 0x47, 0x00, 0xFF, 0x0D, 0x0A];

        // 第一次 500：重试的请求带着同样完整的内容
        _api.FailNext = true;
        Assert.True((await notifier.SendPhotoAsync(bot, Group, new TelegramFile("receipt.png", "image/png", image), "说明 1", replyToMessageId: 7)).Ok);
        Assert.Equal(["sendPhoto", "sendPhoto"], _api.Requests.Select(static r => r.Method).ToList());
        foreach (var request in _api.Requests)
        {
            Assert.StartsWith("multipart/form-data; boundary=", request.ContentType, StringComparison.Ordinal);
            var parts = request.Parts();
            Assert.Equal(["chat_id", "caption", "reply_parameters", "photo"], parts.Select(static p => p.Field).ToList());
            Assert.Equal(("-100500", "说明 1"), (parts[0].Text, parts[1].Text));
            Assert.Equal((7, true), (JsonNode.Parse(parts[2].Text)!["message_id"]!.GetValue<int>(), JsonNode.Parse(parts[2].Text)!["allow_sending_without_reply"]!.GetValue<bool>()));
            Assert.Equal(("receipt.png", "image/png"), (parts[3].FileName, parts[3].ContentType));
            Assert.Equal(image, parts[3].Content);
        }

        // 文件名里的中文原样写，引号与换行换成下划线
        _api.Requests.Clear();
        Assert.True((await notifier.SendDocumentAsync(bot, Group, new TelegramFile("对账\"单\r\n.pdf", "application/pdf", image))).Ok);
        var document = Assert.Single(_api.Requests).Parts();
        Assert.Equal(["chat_id", "document"], document.Select(static p => p.Field).ToList());
        Assert.Equal(("对账_单__.pdf", "application/pdf"), (document[1].FileName, document[1].ContentType));

        // 审计：有说明记说明，没有记文件名
        var audits = await SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<IRepository<SysTelegramMessage, Guid>>().ListAsync(EntityQuery.All<SysTelegramMessage>(), ctx.CancellationToken));
        Assert.Equal([("document", "对账\"单\r\n.pdf"), ("photo", "说明 1")], audits.Select(static a => (a.MessageType, a.Content)).OrderBy(static a => a.MessageType, StringComparer.Ordinal).ToList());
    }

    [Fact]
    public async Task GroupMessages_AreTranslatedBetweenChineseAndEnglish_OnlyWhenTheBotAllowsIt()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            Configure(builder);
            _model.Attach(builder);
        });
        await using var running = server;
        var manager = server.Services.GetRequiredService<TelegramBotManager>();
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.ConfigKey, """{"enabled":true,"webhookBaseUrl":"https://bot.example.com/","managerRefreshSeconds":0}""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, platform, TelegramSettings.SecretConfigKey, Secret)).Status);
        var (created, bot) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/telegram-bots", JsonSerializer.Serialize(new { name = "ops", token = Token, allowedGroupChatIds = $"{Group}" }), platform));
        Assert.True(created.StatusCode == HttpStatusCode.Created, bot.ToString());
        Assert.False(bot.GetProperty("enableTranslation").GetBoolean());
        await AddProviderAsync(server, platform);
        Assert.True(await manager.RefreshAsync(CancellationToken.None));

        // 没开：群里的话不发给模型
        _model.Reply = "Hello";
        Assert.Empty(await DeliverAsync(server, 1, "你好"));
        Assert.Empty(_model.Requests);

        // 开了：列表能按它筛，运行中的机器人随之重启
        var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/telegram-bots/{bot.GetProperty("id").GetString()}", JsonSerializer.Serialize(new { name = "ops", allowedGroupChatIds = $"{Group}", enableTranslation = true }), platform));
        Assert.True(updated.StatusCode == HttpStatusCode.OK, updatedBody.ToString());
        var (_, listed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/telegram-bots:list", """{"page":{"index":1,"size":10},"filters":[{"field":"enableTranslation","operator":"eq","value":"true"}]}""", platform));
        Assert.True(Assert.Single(listed.GetProperty("items").EnumerateArray()).GetProperty("enableTranslation").GetBoolean());
        Assert.True(await manager.RefreshAsync(CancellationToken.None));

        // 含汉字译成英文，引用原消息；原文放在用户消息里
        var english = Assert.Single(await DeliverAsync(server, 2, "你好，订单 A100 到了吗"));
        Assert.Equal(("Hello", 10), (english["text"]!.GetValue<string>(), english["reply_parameters"]!["message_id"]!.GetValue<int>()));
        var asked = Assert.Single(_model.Requests).Body["messages"]!.AsArray();
        Assert.Contains("en-US", asked[0]!["content"]!.ToJsonString(), StringComparison.Ordinal);
        Assert.Equal("user", asked[1]!["role"]!.GetValue<string>());

        // 其余译成中文
        _model.Reply = "早上好";
        Assert.Equal("早上好", Assert.Single(await DeliverAsync(server, 3, "good morning"))["text"]!.GetValue<string>());
        Assert.Contains("zh-CN", _model.Requests[^1].Body["messages"]![0]!["content"]!.ToJsonString(), StringComparison.Ordinal);

        // 不译的：只有单号、网址、金额、用户名，命令，私聊，机器人发的，太长的
        var before = _model.Requests.Count;
        Assert.Empty(await DeliverAsync(server, 4, "P20260101000001 https://example.com/a?b=c www.example.com @someone a@b.com 500.00"));
        Assert.Empty(await DeliverAsync(server, 5, "/unknown 你好"));
        Assert.Empty(await DeliverAsync(server, 6, "你好", chatId: 2002, chatType: "private"));
        Assert.Empty(await DeliverAsync(server, 7, "你好", isBot: true));
        Assert.Empty(await DeliverAsync(server, 8, new string('好', GroupTranslationHandler.MaxTextLength + 1)));
        Assert.Equal(before, _model.Requests.Count);

        // 译文与原文一样不重复发；太长的译文分几条
        _model.Reply = "Visa";
        Assert.Empty(await DeliverAsync(server, 9, "Visa"));
        _model.Reply = new string('a', 4000) + " " + new string('b', 200);
        Assert.Equal([4000, 200], (await DeliverAsync(server, 10, "很长")).Select(static c => c["text"]!.GetValue<string>().Length).ToList());

        // 模型不可用：群里什么也不回
        _model.Failing = true;
        Assert.Empty(await DeliverAsync(server, 11, "你好"));
    }

    private void Configure(Microsoft.AspNetCore.Builder.WebApplicationBuilder builder)
    {
        builder.Configuration.AddInMemoryCollection(
        [
            new("BasicApp:Notification:Telegram:Retry:BaseDelayMs", "1"),
            new("BasicApp:Notification:Telegram:Retry:MaxDelayMs", "2"),
        ]);
        builder.Services.AddSingleton<ITelegramHttp>(_api);
    }

    private static async Task AddProviderAsync(BasicAppTestServer server, string token)
    {
        var (created, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/ai-providers", JsonSerializer.Serialize(new { code = "main", name = "Main", chatModel = "chat-a", endpoint = FakeOpenAIHandler.Endpoint, apiKey = "sk-test", isDefault = true, vendor = "OpenAI" }), token));
        Assert.True(created.StatusCode == HttpStatusCode.Created, body.ToString());
    }

    /// <summary>
    /// 送一条消息给机器人，返回它随之发出的消息
    /// </summary>
    private async Task<List<JsonObject>> DeliverAsync(BasicAppTestServer server, long updateId, string text, long chatId = Group, string chatType = "supergroup", bool isBot = false)
    {
        _api.Requests.Clear();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/telegram/ops")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { update_id = updateId, message = new { message_id = 10, chat = new { id = chatId, type = chatType }, from = new { id = 2002, is_bot = isBot }, text } }), Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(TelegramWebhookReceiver.SecretHeader, Secret);
        using var response = await server.Client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await server.Services.GetRequiredService<TelegramBotManager>().DrainAsync();
        return _api.Requests.Select(static r => JsonNode.Parse(r.Body)!.AsObject()).ToList();
    }

    /// <summary>
    /// 表单里的一项
    /// </summary>
    private sealed record FormPart(string Field, string? FileName, string? ContentType, byte[] Content)
    {
        public string Text => Encoding.UTF8.GetString(Content);
    }

    /// <summary>
    /// 机器人发出的一次请求
    /// </summary>
    private sealed record BotRequest(string Method, string ContentType, byte[] Body)
    {
        /// <summary>
        /// 按 multipart 的边界拆出各项
        /// </summary>
        public List<FormPart> Parts()
        {
            // 逐字节对应成字符再拆，二进制内容不会走样
            var body = Encoding.Latin1.GetString(Body);
            var boundary = "--" + ContentType[(ContentType.IndexOf("boundary=", StringComparison.Ordinal) + 9)..].Trim('"');
            return body.Split(boundary)[1..^1].Select(static part =>
            {
                var split = part.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                var headers = Encoding.UTF8.GetString(Encoding.Latin1.GetBytes(part[..split]));
                return new FormPart(Between(headers, "; name=\"", "\"")!, Between(headers, "; filename=\"", "\""), Between(headers + "\r\n", "Content-Type: ", "\r\n"), Encoding.Latin1.GetBytes(part[(split + 4)..^2]));
            }).ToList();
        }

        private static string? Between(string text, string start, string end)
        {
            var from = text.IndexOf(start, StringComparison.Ordinal);
            return from < 0 ? null : text[(from + start.Length)..text.IndexOf(end, from + start.Length, StringComparison.Ordinal)];
        }
    }

    /// <summary>
    /// 假的 Bot API：原样记下每次请求的正文
    /// </summary>
    private sealed class RecordingBotApi : HttpMessageHandler, ITelegramHttp
    {
        public List<BotRequest> Requests { get; } = [];

        public bool FailNext { get; set; }

        public HttpClient ClientFor(TelegramNetwork network) => new(this, disposeHandler: false);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new BotRequest(request.RequestUri!.Segments[^1], request.Content!.Headers.ContentType!.ToString(), await request.Content.ReadAsByteArrayAsync(cancellationToken)));
            var failed = FailNext;
            FailNext = false;
            var json = failed ? """{"ok":false,"error_code":500,"description":"down"}""" : """{"ok":true,"result":{"message_id":100}}""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }
}
