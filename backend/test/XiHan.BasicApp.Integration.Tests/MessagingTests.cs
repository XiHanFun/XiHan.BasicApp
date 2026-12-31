// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证邮件与短信的模板、渠道配置、排队发送与重试
/// </summary>
/// <remarks>
/// 平台的模板种子、模板语法检查与编码唯一、租户的同编码模板覆盖平台的；渠道配置的缺省与密钥不回显；
/// 通知按投递渠道给有邮箱 / 手机号的接收人排队，后台循环用缺省配置（租户没有取平台的）发出、HTML 模板转义参数、短信按映射取服务商模板；
/// 失败按次数退避直到失败、重发后再发；发送中的不能删、只有排队中的能取消；发送记录只看本侧
/// </remarks>
public sealed class MessagingTests : IDisposable
{
    private static readonly string[] _allChannels = ["InApp", "Email", "Sms"];
    private static readonly string[] _withEmail = ["InApp", "Email"];
    private static readonly string[] _emailOnly = ["Email"];

    private readonly TestDatabase _database = new();
    private readonly FakeEmailTransport _email = new();
    private readonly FakeSmsTransport _sms = new();

    public void Dispose() => _database.Dispose();

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token)
    {
        var json = body switch
        {
            null => null,
            string text => text,
            _ => JsonSerializer.Serialize(body),
        };
        var (response, payload) = await server.SendAsync(BasicAppTestServer.Request(method, path, json, token));
        return (response.StatusCode, payload);
    }

    private static async Task<string> CodeAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token)
        => (await SendAsync(server, method, path, body, token)).Body.GetProperty("code").GetString()!;

    private static async Task<string> CreatedAsync(BasicAppTestServer server, string path, object body, string token)
    {
        var (status, created) = await SendAsync(server, HttpMethod.Post, path, body, token);
        Assert.True(status == HttpStatusCode.Created, created.ToString());
        return created.GetProperty("id").GetString()!;
    }

    private static async Task<List<JsonElement>> RecordsAsync(BasicAppTestServer server, string token, string kind)
        => (await SendAsync(server, HttpMethod.Post, $"/api/{kind}:list", """{"page":{"index":1,"size":50}}""", token)).Body.GetProperty("items").EnumerateArray().ToList();

    /// <summary>
    /// 等到这一侧的记录都不再排队或发送中
    /// </summary>
    private static async Task<List<JsonElement>> SettledAsync(BasicAppTestServer server, string token, string kind, int count)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var records = await RecordsAsync(server, token, kind);
            if (records.Count == count && records.All(static r => r.GetProperty("status").GetString() is not ("Pending" or "Sending")))
            {
                return records;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"{kind} did not settle.");
    }

    private static async Task<string> PublishAsync(BasicAppTestServer server, string token, object draft)
    {
        var id = await CreatedAsync(server, "/api/notifications", draft, token);
        var (status, body) = await SendAsync(server, HttpMethod.Post, $"/api/notifications/{id}:publish", "{}", token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return id;
    }

    [Fact]
    public async Task EveryReceiver_GetsTheirOwnLanguage_AndTheTenantOverridesOnlyTheLanguagesItWrote()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Notification:DispatchInterval", "00:00:00.100")]);
            builder.Services.AddSingleton<IEmailTransport>(_email);
            builder.Services.AddSingleton<ISmsTransport>(_sms);
        });
        await using var running = server;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Put, "/api/site", new { name = "Acme" }, tenant)).Status);
        await CreatedAsync(server, "/api/email-configs", new { code = "primary", name = "Primary", smtpHost = "smtp.example.com", fromEmail = "noreply@example.com" }, platform);
        await CreatedAsync(server, "/api/sms-configs", new { code = "ali", name = "Aliyun", provider = "Aliyun", accessKeyId = "id", accessKeySecret = "key", signName = "Acme", templateMap = """{"sms-notification":"SMS_0001"}""" }, platform);

        // 四个人：界面分别用英文、日文，第三个没存过，第四个界面用中文、资料里填了收英文
        var users = new List<string>();
        foreach (var (name, locale, language) in new[] { ("eva", "en-US", null), ("jun", "ja-JP", null), ("nan", null, null), ("zoe", "zh-CN", "en-US") })
        {
            var id = await CreatedAsync(server, "/api/users", new { userName = name, displayName = name, password = "Pass@123456", email = $"{name}@example.com", phoneNumber = $"1380000000{users.Count}", language }, tenant);
            users.Add(id);
            if (locale is not null)
            {
                await SettingsTestHost.InvokeAsync(server, null, async ctx => (await ctx.Services.GetRequiredService<IRepository<SysUserSetting, Guid>>().AddAsync(
                    new SysUserSetting { Id = Guid.CreateVersion7(), UserId = Guid.Parse(id), Scene = UserSettingScene.Preference, Key = UserLocales.PreferenceKey, Value = $$"""{"{{UserLocales.LocaleProperty}}":"{{locale}}"}""" }, ctx.CancellationToken)).IsSuccess);
            }
        }

        // 各按界面的语言，没存过的用缺省的简体中文，资料里填了的不看界面
        await PublishAsync(server, tenant, new { title = "One", content = "x", targetType = "User", targetIds = users, deliveryChannels = _allChannels });
        await SettledAsync(server, tenant, "emails", 4);
        Assert.Equal(["[Acme] One", "【Acme】One", "【Acme】One", "[Acme] One"], SubjectsOf("One"));
        Assert.Contains("This is an automated message.", BodyOf("eva"), StringComparison.Ordinal);
        Assert.Contains("このメールは自動送信です。", BodyOf("jun"), StringComparison.Ordinal);
        Assert.Contains("本邮件由系统自动发送", BodyOf("nan"), StringComparison.Ordinal);
        Assert.Contains("This is an automated message.", BodyOf("zoe"), StringComparison.Ordinal);
        var texts = (await SettledAsync(server, tenant, "sms", 4)).OrderBy(static s => s.GetProperty("toPhone").GetString(), StringComparer.Ordinal).Select(static s => s.GetProperty("content").GetString());
        Assert.Equal(["[Acme] You have a new notification: One. Sign in to view it.", "【Acme】新しい通知があります：One。詳しくはログインしてご確認ください。", "【Acme】您有新的通知：One，详情请登录查看。", "[Acme] You have a new notification: One. Sign in to view it."], texts);

        // 平台停用了日文那份：日文改用随程序发布的，不改发别的语言
        var japanese = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", """{"keyword":"email-notification","filters":[{"field":"language","operator":"eq","value":"ja-JP"}]}""", platform)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Put, $"/api/message-templates/{japanese.GetProperty("id").GetString()}", new { name = "Muted", content = "muted", isEnabled = false }, platform)).Status);

        // 租户只改了简体中文那份：别的语言照旧
        await CreatedAsync(server, "/api/message-templates", new { code = "email-notification", channel = "Email", language = "zh-CN", name = "Ours", subject = "租户 {{title}}", content = "{{content}}" }, tenant);
        await PublishAsync(server, tenant, new { title = "Two", content = "x", targetType = "User", targetIds = users, deliveryChannels = _withEmail });
        await SettledAsync(server, tenant, "emails", 8);
        Assert.Equal(["[Acme] Two", "【Acme】Two", "租户 Two", "[Acme] Two"], SubjectsOf("Two"));
        Assert.Contains("このメールは自動送信です。", _email.Sent.Last(static s => s.Envelope.To == "jun@example.com").Envelope.Body!, StringComparison.Ordinal);

        // 同一渠道同一编码每种语言一份：英文的还能建，再建一份才冲突
        await CreatedAsync(server, "/api/message-templates", new { code = "email-notification", channel = "Email", language = "en-US", name = "Ours", subject = "Tenant {{title}}", content = "{{content}}" }, tenant);
        Assert.Equal("NOTIFICATION_CONFLICT_003", await CodeAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "email-notification", channel = "Email", language = "en-US", name = "Again", content = "x" }, tenant));

        List<string> SubjectsOf(string title) => _email.Sent.Select(static s => s.Envelope).Where(m => m.Subject.EndsWith(title, StringComparison.Ordinal)).OrderBy(static m => m.To, StringComparer.Ordinal).Select(static m => m.Subject).ToList();
        string BodyOf(string name) => _email.Sent.Select(static s => s.Envelope).First(m => m.To == $"{name}@example.com").Body!;
    }

    [Fact]
    public async Task Messages_RenderTemplates_AndTheOutboxSendsRetriesAndCancels()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection(
            [
                new("BasicApp:Notification:DispatchInterval", "00:00:00.100"),
                new("BasicApp:Notification:RetryDelay", "00:00:00"),
                new("BasicApp:Notification:MaxAttempts", "2"),
            ]);
            builder.Services.AddSingleton<IEmailTransport>(_email);
            builder.Services.AddSingleton<ISmsTransport>(_sms);
        });
        await using var running = server;
        // 邮件、短信与机器人消息的品牌名 brand 取站点设置的系统名
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Put, "/api/site", new { name = "Acme" }, platform)).Status);

        // 模板：平台种子的邮件与短信 8 份、机器人 21 份，各 10 种语言；语法错误与同渠道同编码同语言拒绝
        Assert.Equal(290, (await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", "{}", platform)).Body.GetProperty("total").GetInt32());
        // 按语言筛选：能选几种，不认识的报错
        var (_, some) = await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", """{"page":{"index":1,"size":100},"filters":[{"field":"language","operator":"in","value":"ja-JP,de-DE"}]}""", platform);
        Assert.Equal(58, some.GetProperty("total").GetInt32());
        Assert.Equal(["de-DE", "ja-JP"], some.GetProperty("items").EnumerateArray().Select(static t => t.GetProperty("language").GetString()!).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal("NOTIFICATION_VALIDATION_005", await CodeAsync(server, HttpMethod.Post, "/api/message-templates:list", """{"filters":[{"field":"language","operator":"in","value":"ja-JP,xx-XX"}]}""", platform));
        Assert.Equal("NOTIFICATION_VALIDATION_007", await CodeAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "broken", channel = "Email", name = "Broken", content = "{{ if }}" }, platform));
        // 语法没错、求值时撑爆线程栈的模板：保存时就拒绝
        Assert.Equal("NOTIFICATION_VALIDATION_007", await CodeAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "deep", channel = "Email", name = "Deep", content = "{{ a" + string.Concat(Enumerable.Repeat(".a", 20000)) + " }}" }, platform));
        Assert.Equal("NOTIFICATION_CONFLICT_003", await CodeAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "email-notification", channel = "Email", name = "Again", content = "x" }, platform));

        // 渠道四种：主题只留给邮件与站内通知（通知标题），正文格式不给即按渠道的缺省
        var (_, inApp) = await SendAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "welcome-note", channel = "InApp", name = "Welcome", subject = "Hi {{name}}", content = "Welcome", language = "en-US" }, platform);
        Assert.Equal(("InApp", "Hi {{name}}", "Text", true), (inApp.GetProperty("channel").GetString(), inApp.GetProperty("subject").GetString(), inApp.GetProperty("contentFormat").GetString(), inApp.GetProperty("isPlatform").GetBoolean()));
        var (_, bot) = await SendAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "welcome-note", channel = "Bot", name = "Welcome", subject = "ignored", content = "Welcome" }, platform);
        Assert.Equal((JsonValueKind.Null, "Markdown"), (bot.GetProperty("subject").ValueKind, bot.GetProperty("contentFormat").GetString()));
        // 给了就按给的存，修改时也能换
        var (_, note) = await SendAsync(server, HttpMethod.Post, "/api/message-templates", new { code = "format-note", channel = "Bot", name = "Format", content = "Hi", contentFormat = "Html" }, platform);
        Assert.Equal("Html", note.GetProperty("contentFormat").GetString());
        var noteId = note.GetProperty("id").GetString()!;
        Assert.Equal("Text", (await SendAsync(server, HttpMethod.Put, $"/api/message-templates/{noteId}", new { name = "Format", content = "Hi", contentFormat = "Text" }, platform)).Body.GetProperty("contentFormat").GetString());
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/message-templates?ids={noteId}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        // 不给语言按简体中文；站内通知不分语言，给了也不存
        Assert.Equal(("zh-CN", JsonValueKind.Null), (bot.GetProperty("language").GetString(), inApp.GetProperty("language").ValueKind));

        // 没有配置时发布带邮件渠道的通知不可用，通知仍是草稿
        var ann = await CreatedAsync(server, "/api/users", new { userName = "ann", displayName = "Ann", password = "Pass@123456", email = "ann@example.com", phoneNumber = "13800000000" }, platform);
        var bob = await CreatedAsync(server, "/api/users", new { userName = "bob", displayName = "Bob", password = "Pass@123456" }, platform);
        var early = await CreatedAsync(server, "/api/notifications", new { title = "Early", targetType = "User", targetIds = new[] { ann }, deliveryChannels = _withEmail }, platform);
        Assert.Equal("NOTIFICATION_UNAVAILABLE_003", await CodeAsync(server, HttpMethod.Post, $"/api/notifications/{early}:publish", "{}", platform));
        Assert.Equal("NOTIFICATION_VALIDATION_010", await CodeAsync(server, HttpMethod.Post, "/api/notifications", new { title = "Mail only", deliveryChannels = _emailOnly }, platform));

        // 渠道配置：第一个即缺省、密码不回显；地址与模板映射校验；缺省的不能删
        Assert.Equal("NOTIFICATION_VALIDATION_008", await CodeAsync(server, HttpMethod.Post, "/api/email-configs", new { code = "bad", name = "Bad", smtpHost = "smtp.example.com", fromEmail = "nope" }, platform));
        var (smtpStatus, smtp) = await SendAsync(server, HttpMethod.Post, "/api/email-configs", new { code = "primary", name = "Primary", smtpHost = "smtp.example.com", smtpPort = 465, fromEmail = "noreply@example.com", fromName = "Acme", userName = "noreply", password = "s3cret-pass" }, platform);
        Assert.Equal(HttpStatusCode.Created, smtpStatus);
        Assert.True(smtp.GetProperty("isDefault").GetBoolean());
        Assert.True(smtp.GetProperty("hasPassword").GetBoolean());
        Assert.DoesNotContain("s3cret-pass", smtp.ToString(), StringComparison.Ordinal);
        // 口令留空即保留，但改了服务器、关了加密或不再验证书就要重填：旧口令不能跟着发到别处
        foreach (var moved in new object[]
        {
            new { name = "Primary", smtpHost = "attacker.example.com", smtpPort = 465, useSsl = true, fromEmail = "noreply@example.com", userName = "noreply" },
            new { name = "Primary", smtpHost = "smtp.example.com", smtpPort = 25, useSsl = true, fromEmail = "noreply@example.com", userName = "noreply" },
            new { name = "Primary", smtpHost = "smtp.example.com", smtpPort = 465, useSsl = false, fromEmail = "noreply@example.com", userName = "noreply" },
            new { name = "Primary", smtpHost = "smtp.example.com", smtpPort = 465, useSsl = true, acceptInvalidCertificate = true, fromEmail = "noreply@example.com", userName = "noreply" },
        })
        {
            Assert.Equal("NOTIFICATION_VALIDATION_016", await CodeAsync(server, HttpMethod.Put, $"/api/email-configs/{smtp.GetProperty("id").GetString()}", moved, platform));
        }

        var backup = await CreatedAsync(server, "/api/email-configs", new { code = "backup", name = "Backup", smtpHost = "backup.example.com", fromEmail = "backup@example.com" }, platform);
        Assert.Equal("NOTIFICATION_CONFLICT_005", (await SendAsync(server, HttpMethod.Delete, $"/api/email-configs?ids={smtp.GetProperty("id").GetString()}", null, platform)).Body.GetProperty("failed")[0].GetProperty("code").GetString());
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/email-configs?ids={backup}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Equal("NOTIFICATION_VALIDATION_009", await CodeAsync(server, HttpMethod.Post, "/api/sms-configs", new { code = "ali", name = "Aliyun", provider = "Aliyun", accessKeyId = "id", accessKeySecret = "key", signName = "Acme", templateMap = "[1]" }, platform));
        var (aliStatus, ali) = await SendAsync(server, HttpMethod.Post, "/api/sms-configs", new { code = "ali", name = "Aliyun", provider = "Aliyun", accessKeyId = "id", accessKeySecret = "ali-secret", signName = "Acme", templateMap = """{"sms-notification":"SMS_0001"}""" }, platform);
        Assert.Equal(HttpStatusCode.Created, aliStatus);
        Assert.DoesNotContain("ali-secret", ali.ToString(), StringComparison.Ordinal);

        // 发布：有邮箱 / 手机号的接收人各排一条，循环用缺省配置发出；HTML 模板里的参数被转义，短信不把品牌名交给服务商
        await PublishAsync(server, platform, new { title = "Release", content = "a <b>bold</b> move", targetType = "User", targetIds = new[] { ann, bob }, deliveryChannels = _allChannels });
        var emails = await SettledAsync(server, platform, "emails", 1);
        Assert.Equal(("Success", "ann@example.com", "【Acme】Release", "email-notification"), (emails[0].GetProperty("status").GetString(), emails[0].GetProperty("toEmail").GetString(), emails[0].GetProperty("subject").GetString(), emails[0].GetProperty("templateCode").GetString()));
        var (server1, mail) = Assert.Single(_email.Sent);
        Assert.Equal(("smtp.example.com", 465, "noreply", "s3cret-pass"), (server1.Host, server1.Port, server1.UserName, server1.Password));
        Assert.True(mail.IsHtml);
        Assert.Contains("a &lt;b&gt;bold&lt;/b&gt; move", mail.Body, StringComparison.Ordinal);
        var sms = await SettledAsync(server, platform, "sms", 1);
        Assert.Equal(("Success", "13800000000", "Aliyun", "【Acme】您有新的通知：Release，详情请登录查看。"), (sms[0].GetProperty("status").GetString(), sms[0].GetProperty("toPhone").GetString(), sms[0].GetProperty("provider").GetString(), sms[0].GetProperty("content").GetString()));
        var (account, text) = Assert.Single(_sms.Sent);
        Assert.Equal(("ali-secret", "SMS_0001", "13800000000"), (account.AccessKeySecret, text.ProviderTemplateId, text.Phone));
        Assert.DoesNotContain(text.Parameters, static p => p.Key == "brand");
        Assert.Contains(text.Parameters, static p => p.Key == "title" && p.Value == "Release");

        // 失败：两次都失败即记为失败；重发后清零再发
        _email.FailNext(2);
        await PublishAsync(server, platform, new { title = "Flaky", targetType = "User", targetIds = new[] { ann }, deliveryChannels = _withEmail });
        var failed = (await SettledAsync(server, platform, "emails", 2)).Single(static e => e.GetProperty("subject").GetString() == "【Acme】Flaky");
        Assert.Equal(("Failed", 2, "smtp down"), (failed.GetProperty("status").GetString(), failed.GetProperty("attempts").GetInt32(), failed.GetProperty("errorMessage").GetString()));
        var failedId = failed.GetProperty("id").GetString()!;
        Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/emails:resend", new { ids = new[] { failedId } }, platform)).Body.GetProperty("succeeded").EnumerateArray());
        var resent = (await SettledAsync(server, platform, "emails", 2)).Single(e => e.GetProperty("id").GetString() == failedId);
        Assert.Equal(("Success", 1), (resent.GetProperty("status").GetString(), resent.GetProperty("attempts").GetInt32()));
        Assert.Equal("NOTIFICATION_CONFLICT_007", (await SendAsync(server, HttpMethod.Post, "/api/emails:cancel", new { ids = new[] { failedId } }, platform)).Body.GetProperty("failed")[0].GetProperty("code").GetString());

        // 发送中的不能删也不能重发，排在后面的能取消
        var carl = await CreatedAsync(server, "/api/users", new { userName = "carl", displayName = "Carl", password = "Pass@123456", email = "carl@example.com" }, platform);
        _email.Hold();
        await PublishAsync(server, platform, new { title = "Queued", targetType = "User", targetIds = new[] { ann, carl }, deliveryChannels = _withEmail });
        List<JsonElement> queued = [];
        for (var attempt = 0; attempt < 150 && !queued.Any(static e => e.GetProperty("status").GetString() == "Sending"); attempt++)
        {
            await Task.Delay(100);
            queued = (await RecordsAsync(server, platform, "emails")).Where(static e => e.GetProperty("subject").GetString() == "【Acme】Queued").ToList();
        }

        var sending = queued.Single(static e => e.GetProperty("status").GetString() == "Sending").GetProperty("id").GetString()!;
        var waiting = queued.Single(static e => e.GetProperty("status").GetString() == "Pending").GetProperty("id").GetString()!;
        Assert.Equal("NOTIFICATION_CONFLICT_006", (await SendAsync(server, HttpMethod.Delete, $"/api/emails?ids={sending}", null, platform)).Body.GetProperty("failed")[0].GetProperty("code").GetString());
        Assert.Equal("NOTIFICATION_CONFLICT_006", (await SendAsync(server, HttpMethod.Post, "/api/emails:resend", new { ids = new[] { sending } }, platform)).Body.GetProperty("failed")[0].GetProperty("code").GetString());
        Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/emails:cancel", new { ids = new[] { waiting } }, platform)).Body.GetProperty("succeeded").EnumerateArray());
        _email.Release();
        var after = await SettledAsync(server, platform, "emails", 4);
        Assert.Equal("Success", after.Single(e => e.GetProperty("id").GetString() == sending).GetProperty("status").GetString());
        Assert.Equal("Cancelled", after.Single(e => e.GetProperty("id").GetString() == waiting).GetProperty("status").GetString());
        Assert.Equal(3, _email.Sent.Count);
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/emails?ids={waiting}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Equal(3, (await RecordsAsync(server, platform, "emails")).Count);

        // 租户一侧：平台的模板看得到、改不了，同编码模板覆盖平台的，没有自己的配置即用平台缺省；记录只看本侧
        const string EmailInChinese = """{"keyword":"email-notification","filters":[{"field":"language","operator":"eq","value":"zh-CN"}]}""";
        var shared = (await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", """{"page":{"index":1,"size":50}}""", tenant)).Body;
        Assert.Equal(292, shared.GetProperty("total").GetInt32());
        Assert.All(shared.GetProperty("items").EnumerateArray(), static t => Assert.True(t.GetProperty("isPlatform").GetBoolean()));
        var platformEmail = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", EmailInChinese, tenant)).Body.GetProperty("items").EnumerateArray()).GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Get, $"/api/message-templates/{platformEmail}", null, tenant)).Status);
        Assert.Equal("NOTIFICATION_DENIED_002", await CodeAsync(server, HttpMethod.Put, $"/api/message-templates/{platformEmail}", new { name = "Mine", content = "x" }, tenant));
        Assert.Equal("NOTIFICATION_DENIED_002", (await SendAsync(server, HttpMethod.Delete, $"/api/message-templates?ids={platformEmail}", null, tenant)).Body.GetProperty("failed")[0].GetProperty("code").GetString());
        var ours = await CreatedAsync(server, "/api/message-templates", new { code = "email-notification", channel = "Email", name = "Ours", subject = "[{{brand}}] {{title}}", content = "Hi: {{content}}", contentFormat = "Text" }, tenant);
        var both = (await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", EmailInChinese, tenant)).Body.GetProperty("items").EnumerateArray().ToDictionary(static t => t.GetProperty("id").GetString()!, static t => t.GetProperty("isPlatform").GetBoolean());
        Assert.Equal(new Dictionary<string, bool> { [platformEmail] = true, [ours] = false }, both);
        Assert.Equal("Html", (await SendAsync(server, HttpMethod.Get, $"/api/message-templates/{platformEmail}", null, tenant)).Body.GetProperty("contentFormat").GetString());
        Assert.Equal(292, (await SendAsync(server, HttpMethod.Post, "/api/message-templates:list", "{}", platform)).Body.GetProperty("total").GetInt32());
        var dana = await CreatedAsync(server, "/api/users", new { userName = "dana", displayName = "Dana", password = "Pass@123456", email = "dana@example.com" }, tenant);
        // 品牌名取发送这一侧的站点设置：租户设了自己的系统名即用它
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Put, "/api/site", new { name = "Contoso Mail" }, tenant)).Status);
        await PublishAsync(server, tenant, new { title = "Team", content = "<hello>", targetType = "User", targetIds = new[] { dana }, deliveryChannels = _withEmail });
        var tenantEmails = await SettledAsync(server, tenant, "emails", 1);
        Assert.Equal(("Success", "[Contoso Mail] Team"), (tenantEmails[0].GetProperty("status").GetString(), tenantEmails[0].GetProperty("subject").GetString()));
        var (_, tenantMail) = _email.Sent.Last();
        Assert.Equal(("dana@example.com", "Hi: <hello>", false), (tenantMail.To, tenantMail.Body, tenantMail.IsHtml));
        Assert.Equal("NOTIFICATION_NOTFOUND_006", await CodeAsync(server, HttpMethod.Get, $"/api/emails/{sending}", null, tenant));
        Assert.Empty(await RecordsAsync(server, tenant, "sms"));
        Assert.Equal(3, (await RecordsAsync(server, platform, "emails")).Count);
    }

    private sealed class FakeEmailTransport : IEmailTransport
    {
        private int _failures;
        private TaskCompletionSource? _gate;

        public ConcurrentQueue<(EmailServer Server, EmailEnvelope Envelope)> Sent { get; } = new();

        public void FailNext(int count) => Volatile.Write(ref _failures, count);

        public void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => Interlocked.Exchange(ref _gate, null)?.TrySetResult();

        public async Task<TransportResult> SendAsync(EmailServer server, EmailEnvelope envelope, CancellationToken cancellationToken)
        {
            if (_gate is { } gate)
            {
                await gate.Task.WaitAsync(cancellationToken);
            }

            if (Volatile.Read(ref _failures) > 0 && Interlocked.Decrement(ref _failures) >= 0)
            {
                return TransportResult.Failed("smtp down");
            }

            Sent.Enqueue((server, envelope));
            return TransportResult.Sent(null);
        }
    }

    private sealed class FakeSmsTransport : ISmsTransport
    {
        public SmsProvider Provider => SmsProvider.Aliyun;

        public ConcurrentQueue<(SmsAccount Account, SmsEnvelope Envelope)> Sent { get; } = new();

        public Task<TransportResult> SendAsync(SmsAccount account, SmsEnvelope envelope, CancellationToken cancellationToken)
        {
            Sent.Enqueue((account, envelope));
            return Task.FromResult(TransportResult.Sent("biz-1"));
        }
    }
}
