// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Maintenance.Jobs;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// HTTP 调用作业与作业失败告警
/// </summary>
/// <remarks>
/// 参数校验、密钥请求头加密存储、运行时解开发出、失败的错误码，以及只对最终失败发站内信与邮件、同一作业冷却
/// </remarks>
public sealed class MaintenanceHttpCallJobTests : IDisposable
{
    private const string Secret = "Bearer s3cret-token";

    private const string OpsEmail = "ops@example.com";

    private readonly TestDatabase _database = new();

    private readonly FakeEmailTransport _email = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 假的对方：/ok 回 200、其余回 500，记下收到的请求
    /// </summary>
    private sealed class Partner : HttpMessageHandler
    {
        public ConcurrentQueue<(string Method, string Path, string? Authorization, string? Trace, string? ContentType, string? Body)> Received { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Received.Enqueue((
                request.Method.Method,
                request.RequestUri!.AbsolutePath,
                request.Headers.Authorization?.ToString(),
                request.Headers.TryGetValues("X-Trace", out var trace) ? trace.Single() : null,
                request.Content?.Headers.ContentType?.ToString(),
                body));
            return new HttpResponseMessage(request.RequestUri.AbsolutePath == "/ok" ? HttpStatusCode.OK : HttpStatusCode.InternalServerError);
        }
    }

    private sealed class FakeEmailTransport : IEmailTransport
    {
        public ConcurrentQueue<EmailEnvelope> Sent { get; } = new();

        public Task<TransportResult> SendAsync(EmailServer server, EmailEnvelope envelope, CancellationToken cancellationToken)
        {
            Sent.Enqueue(envelope);
            return Task.FromResult(TransportResult.Sent(null));
        }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, json);
    }

    private static object Create(string name, object data, int? maxRetries = null)
        => new { name, jobType = HttpCallJob.TypeKey, expression = "manual", data = JsonSerializer.Serialize(data), maxRetries, retryDelaySeconds = 1 };

    /// <summary>
    /// 等到这个作业有 <paramref name="count"/> 次运行都结束
    /// </summary>
    private static async Task<List<JsonElement>> RunsAsync(BasicAppTestServer server, string token, string job, int count)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            var (_, page) = await SendAsync(server, HttpMethod.Post, "/api/job-runs:list", new { page = new { index = 1, size = 50 }, filters = new[] { new { field = "job", @operator = "eq", value = job } } }, token);
            var done = page.GetProperty("items").EnumerateArray().Where(static r => r.GetProperty("completedAt").ValueKind != JsonValueKind.Null).ToList();
            if (done.Count >= count)
            {
                return done;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Job '{job}' did not finish {count} runs.");
    }

    private static async Task<List<JsonElement>> AlertsAsync(BasicAppTestServer server, string token, string job)
    {
        var (_, inbox) = await SendAsync(server, HttpMethod.Post, "/api/inbox:list", new { page = new { index = 1, size = 50 } }, token);
        return inbox.GetProperty("items").EnumerateArray().Where(n => n.GetProperty("title").GetString()!.Contains(job, StringComparison.Ordinal)).ToList();
    }

    [Fact]
    public async Task HttpCalls_StoreSecretsEncrypted_SendThemDecrypted_AndOnlyFinalFailuresAlertOncePerCooldown()
    {
        var partner = new Partner();
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Notification:DispatchInterval", "00:00:00.100")]);
            builder.Services.AddSingleton<IEmailTransport>(_email);
            builder.Services.PostConfigure<HttpClientFactoryOptions>(HttpCallJob.ClientName, options => options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = partner));
        });
        await using var running = server;

        // 告警的收件人（平台管理员角色里的 superadmin）有邮箱、平台配了邮件：站内信之外一并发邮件
        var (_, me) = await SendAsync(server, HttpMethod.Get, "/api/auth:me", null, platform);
        var superAdmin = me.GetProperty("user").GetProperty("id").GetString();
        var (updated, updatedBody) = await SendAsync(server, HttpMethod.Put, $"/api/users/{superAdmin}", new { displayName = "Super Admin", email = OpsEmail }, platform);
        Assert.True(updated == HttpStatusCode.OK, updatedBody.ToString());
        var (configured, configuredBody) = await SendAsync(server, HttpMethod.Post, "/api/email-configs", new { code = "primary", name = "Primary", smtpHost = "smtp.example.com", smtpPort = 465, fromEmail = "noreply@example.com", userName = "noreply", password = "s3cret-pass" }, platform);
        Assert.True(configured == HttpStatusCode.Created, configuredBody.ToString());
        var (_, types) = await SendAsync(server, HttpMethod.Get, "/api/jobs:types", null, platform);
        // 以指定键登记的类型用它自己的名称
        Assert.Equal("HTTP call", types.GetProperty("items").EnumerateArray().Single(static t => t.GetProperty("key").GetString() == HttpCallJob.TypeKey).GetProperty("title").GetString());

        // 参数不合规逐项拒绝
        foreach (var bad in new object[]
        {
            new { method = "POST" },
            new { url = "ftp://partner.example.test/ok" },
            new { url = "https://user:pass@partner.example.test/ok" },
            new { url = "https://partner.example.test/ok", method = "TRACE" },
            new { url = "https://partner.example.test/ok", body = "{}" },
            new { url = "https://partner.example.test/ok", headers = new Dictionary<string, string> { ["X-Bad"] = "a\r\nb" } },
            new { url = "https://partner.example.test/ok", headers = new Dictionary<string, string> { ["Host"] = "evil.test" } },
            new { url = "https://partner.example.test/ok", headers = new Dictionary<string, string> { ["X-Trace"] = "1" }, secretHeaders = new Dictionary<string, string> { ["x-trace"] = "2" } },
            new { url = "https://partner.example.test/ok", timeoutSeconds = 0 },
            new { url = "https://partner.example.test/ok", header = new Dictionary<string, string> { ["X-Trace"] = "1" } },
        })
        {
            var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/jobs", Create("hooks.bad", bad), platform);
            Assert.True(status == HttpStatusCode.BadRequest, body.ToString());
            Assert.Equal("MAINTENANCE_VALIDATION_008", body.GetProperty("code").GetString());
        }

        // 密钥请求头加密存储、运行时解开发出；内容类型没写即 JSON
        var ok = new
        {
            url = "https://partner.example.test/ok",
            method = "post",
            headers = new Dictionary<string, string> { ["X-Trace"] = "abc" },
            secretHeaders = new Dictionary<string, string> { ["Authorization"] = Secret },
            body = """{"ping":true}""",
        };
        var (created, createdBody) = await SendAsync(server, HttpMethod.Post, "/api/jobs", Create("hooks.ok", ok), platform);
        Assert.True(created == HttpStatusCode.Created, createdBody.ToString());
        var found = await server.Services.GetRequiredService<IJobScheduler>().FindStatusAsync(new JobName("hooks.ok"), CancellationToken.None);
        Assert.True(found.TryGetValue(out var maybe));
        Assert.True(maybe.TryGetValue(out var okJob));
        var stored = okJob.Job.Data;
        var ciphertext = stored["secretHeaders"]!["Authorization"]!.GetValue<string>();
        Assert.NotEqual(Secret, ciphertext);
        Assert.DoesNotContain("s3cret", stored.ToJsonString(), StringComparison.Ordinal);
        Assert.True(server.Services.GetRequiredService<ISecretProtector>().TryUnprotect(HttpCallSpec.SecretPurpose, ciphertext, out var plaintext));
        Assert.Equal(Secret, plaintext);

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/jobs/hooks.ok:trigger", new { }, platform)).Status);
        var okRun = Assert.Single(await RunsAsync(server, platform, "hooks.ok", 1));
        Assert.Equal("Succeeded", okRun.GetProperty("state").GetString());
        Assert.Contains(("POST", "/ok", Secret, "abc", "application/json; charset=utf-8", """{"ping":true}"""), partner.Received);

        // 非 2xx 记失败；第一次失败后还会重试，不告警，重试也失败才告警一条
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, "/api/jobs", Create("hooks.fail", new { url = "https://partner.example.test/fail" }, maxRetries: 1), platform)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/jobs/hooks.fail:trigger", new { }, platform)).Status);
        var failed = await RunsAsync(server, platform, "hooks.fail", 2);
        Assert.All(failed, static r => Assert.Equal(("Failed", "MAINTENANCE_UNAVAILABLE_004"), (r.GetProperty("state").GetString(), r.GetProperty("errorCode").GetString())));
        List<JsonElement> alerts = [];
        for (var attempt = 0; attempt < 100 && alerts.Count == 0; attempt++)
        {
            await Task.Delay(100);
            alerts = await AlertsAsync(server, platform, "hooks.fail");
        }

        var alert = Assert.Single(alerts);
        Assert.Equal(("System", "/maintenance/jobs"), (alert.GetProperty("notificationType").GetString(), alert.GetProperty("link").GetString()));
        Assert.Contains("500", alert.GetProperty("content").GetString(), StringComparison.Ordinal);
        for (var attempt = 0; attempt < 100 && !_email.Sent.Any(static m => m.To == OpsEmail); attempt++)
        {
            await Task.Delay(100);
        }

        Assert.Contains("hooks.fail", Assert.Single(_email.Sent, static m => m.To == OpsEmail).Subject, StringComparison.Ordinal);

        // 冷却期内同一作业再最终失败也不再发
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/jobs/hooks.fail:trigger", new { }, platform)).Status);
        _ = await RunsAsync(server, platform, "hooks.fail", 4);
        await Task.Delay(1000);
        Assert.Single(await AlertsAsync(server, platform, "hooks.fail"));
        Assert.Single(_email.Sent, static m => m.To == OpsEmail);
        Assert.Empty(await AlertsAsync(server, platform, "hooks.ok"));
    }
}
