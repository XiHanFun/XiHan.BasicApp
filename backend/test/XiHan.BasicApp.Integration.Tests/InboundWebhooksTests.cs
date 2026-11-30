// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Webhooks;
using XiHan.BasicApp.Host;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.OpenPlatform;
using XiHan.BasicApp.Tenancy;
using XiHan.BasicApp.OpenPlatform.Jobs;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks;
using XiHan.Framework.Protocols.Webhooks.Receivers;
using XiHan.Framework.Protocols.Webhooks.Storage;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证入站 Webhook 报文的存储、查看与重放
/// </summary>
/// <remarks>
/// 第三方回调经 <c>/webhooks/{kind}</c> 进来，报文存进平台库：密钥类请求头、查询串与 JSON、表单正文里的敏感字段展示时打码，验签不通过的也留着；
/// 处理结果、业务键与处理次数回写；重放用加密保存的原值重新验签、处理次数加 1、逐项给出结果；只有平台一侧能看与重放；过了保留期的被作业删掉
/// 接收方的服务主体只持有它声明的、属于派发那一侧的权限码，声明不合格的启动即失败；宿主的来源限流缺省关闭，打开后在读请求体之前按来源限流，超出 429，被挡下的不读体、不进存储
/// </remarks>
public sealed class InboundWebhooksTests : IDisposable
{
    private const string Secret = "s3cret-Partner";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 假合作方的约定：密钥（可换）与派发次数
    /// </summary>
    private sealed class PartnerState
    {
        private int _dispatched;

        public string Secret { get; set; } = InboundWebhooksTests.Secret;

        public int Dispatched => Volatile.Read(ref _dispatched);

        public void CountDispatch() => Interlocked.Increment(ref _dispatched);
    }

    /// <summary>
    /// 假合作方的接收方
    /// </summary>
    /// <remarks>
    /// 请求头带密钥；正文（JSON 或表单）的 action 决定调用操作、不调用或派发失败，order 是业务键
    /// </remarks>
    private sealed class PartnerReceiver(PartnerState state) : IWebhookReceiver
    {
        public long MaxBodyBytes => 64 * 1024;

        public WebhookProcessing Processing => WebhookProcessing.Dispatch;

        public ValueTask<Result> VerifyAsync(InboundWebhook webhook, CancellationToken cancellationToken)
            => ValueTask.FromResult(webhook.Header("X-Partner-Secret").TryGetValue(out var secret) && secret == state.Secret
                ? Result.Success()
                : Result.Failure(Error.Denied(WebhooksErrors.SignatureInvalid, WebhooksMessages.SignatureInvalid, MessageArguments.Of(("kind", webhook.Kind)))));

        public ValueTask<Result<WebhookDispatch>> DispatchAsync(InboundWebhook webhook, CancellationToken cancellationToken)
        {
            state.CountDispatch();
            string? action;
            string? order;
            if (webhook.ContentType?.Contains("json", StringComparison.OrdinalIgnoreCase) == true)
            {
                using var json = JsonDocument.Parse(webhook.Body);
                action = json.RootElement.GetProperty("action").GetString();
                order = json.RootElement.GetProperty("order").GetString();
            }
            else
            {
                var form = webhook.ReadForm();
                action = form.First(static p => p.Key == "action").Value;
                order = form.First(static p => p.Key == "order").Value;
            }

            Result<WebhookDispatch> dispatched = action switch
            {
                "invoke" => WebhookDispatch.Invoke("auth.login-config", "{}"u8.ToArray()) with { BusinessKey = order },
                "ignore" => WebhookDispatch.Ignore with { BusinessKey = order },
                _ => Error.Validation(OpenPlatformErrors.QueryUnsupported, OpenPlatformMessages.FilterUnsupported, MessageArguments.Of(("field", "order"), ("operator", action))),
            };
            return ValueTask.FromResult(dispatched);
        }

        public async ValueTask WriteAckAsync(HttpResponse response, WebhookAck ack, CancellationToken cancellationToken)
        {
            response.StatusCode = !ack.Verified ? StatusCodes.Status401Unauthorized : ack.IsSuccess ? StatusCodes.Status200OK : StatusCodes.Status500InternalServerError;
            await response.WriteAsync(ack.IsSuccess ? "success" : "fail", cancellationToken);
        }
    }

    /// <summary>
    /// 按正文调用操作的接收方
    /// </summary>
    /// <remarks>
    /// 正文的 operation 是操作 ID、request 是请求、tenant 给了即以那个租户调用；应答体是处理结果的错误码，成功为 success
    /// </remarks>
    private sealed class OperatorReceiver : IWebhookReceiver
    {
        public long MaxBodyBytes => 64 * 1024;

        public WebhookProcessing Processing => WebhookProcessing.Dispatch;

        public ValueTask<Result> VerifyAsync(InboundWebhook webhook, CancellationToken cancellationToken)
            => ValueTask.FromResult(webhook.Header("X-Partner-Secret").TryGetValue(out var secret) && secret == Secret
                ? Result.Success()
                : Result.Failure(Error.Denied(WebhooksErrors.SignatureInvalid, WebhooksMessages.SignatureInvalid, MessageArguments.Of(("kind", webhook.Kind)))));

        public ValueTask<Result<WebhookDispatch>> DispatchAsync(InboundWebhook webhook, CancellationToken cancellationToken)
        {
            using var json = JsonDocument.Parse(webhook.Body);
            var root = json.RootElement;
            var dispatch = WebhookDispatch.Invoke(root.GetProperty("operation").GetString()!, Encoding.UTF8.GetBytes(root.GetProperty("request").GetRawText()));
            return ValueTask.FromResult(Result.Success(root.TryGetProperty("tenant", out var tenant) ? dispatch with { Tenant = tenant.GetString() } : dispatch));
        }

        public async ValueTask WriteAckAsync(HttpResponse response, WebhookAck ack, CancellationToken cancellationToken)
        {
            response.StatusCode = ack.IsSuccess ? StatusCodes.Status200OK : StatusCodes.Status500InternalServerError;
            await response.WriteAsync(ack.Outcome.Error?.Code ?? "success", cancellationToken);
        }
    }

    private static Task<(BasicAppTestServer Server, string Platform, string Tenant)> StartAsync(string connectionString, PartnerState state)
        => SettingsTestHost.StartAsync(connectionString, configure: builder => builder.Services.AddSingleton(state).AddWebhookReceiver<PartnerReceiver>("partner"));

    /// <summary>
    /// 一次以接收方的服务身份调用操作
    /// </summary>
    /// <returns>应答状态与处理结果（错误码或 success）</returns>
    private static Task<(HttpStatusCode Status, string Body)> InvokeAsync(BasicAppTestServer server, string kind, string operation, string request, string? tenant = null)
        => CallbackAsync(server, $"/webhooks/{kind}", tenant is null ? $$"""{"operation":"{{operation}}","request":{{request}}}""" : $$"""{"operation":"{{operation}}","request":{{request}},"tenant":"{{tenant}}"}""", "application/json");

    private static async Task<(HttpStatusCode Status, string Body)> CallbackAsync(BasicAppTestServer server, string path, string body, string contentType, string? secret = Secret)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body, Encoding.UTF8, contentType) };
        if (secret is not null)
        {
            request.Headers.Add("X-Partner-Secret", secret);
        }

        request.Headers.TryAddWithoutValidation("Authorization", "Bearer partner-token");
        request.Headers.Add("X-Partner-Trace", "trace-7");
        using var response = await server.Client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string token, string filters = "")
    {
        var (response, page) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/inbound-webhooks:list", $$"""{"page":{"index":1,"size":100},"filters":[{{filters}}],"sorts":[{"field":"receivedAt"}]}""", token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, page.ToString());
        return page.GetProperty("items").EnumerateArray().ToList();
    }

    private static async Task<JsonElement> DetailAsync(BasicAppTestServer server, string token, string id)
    {
        var (response, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/inbound-webhooks/{id}", token: token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, detail.ToString());
        return detail;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> ReplayAsync(BasicAppTestServer server, string token, params string[] ids)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/inbound-webhooks:replay", JsonSerializer.Serialize(new { ids }), token));
        return (response.StatusCode, body);
    }

    private static string Header(JsonElement detail, string name)
        => detail.GetProperty("headers").EnumerateArray().Single(h => string.Equals(h.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase)).GetProperty("value").GetString()!;

    [Fact]
    public async Task Callbacks_AreStoredWithSecretsMasked_AndCarryTheirVerificationAndProcessing()
    {
        var state = new PartnerState();
        var (server, platform, tenant) = await StartAsync(_database.ConnectionString, state);
        await using var running = server;

        // 调用操作成功、不调用操作、派发失败、验签不通过；接收方按自己的格式应答
        Assert.Equal((HttpStatusCode.OK, "success"), await CallbackAsync(server, "/webhooks/partner/merchant-1?sign=abc&page=2", """{"action":"invoke","order":"ORD-1","password":"p@ss","nested":{"api_key":"k-9"}}""", "application/json"));
        Assert.Equal((HttpStatusCode.OK, "success"), await CallbackAsync(server, "/webhooks/partner/merchant-1", "action=ignore&order=ORD-2&sign=zzz", "application/x-www-form-urlencoded"));
        Assert.Equal((HttpStatusCode.InternalServerError, "fail"), await CallbackAsync(server, "/webhooks/partner", """{"action":"explode","order":"ORD-3"}""", "application/json"));
        Assert.Equal((HttpStatusCode.Unauthorized, "fail"), await CallbackAsync(server, "/webhooks/partner/merchant-1", """{"action":"invoke","order":"ORD-4"}""", "application/json", secret: "forged"));
        Assert.Equal(3, state.Dispatched);
        // 没有登记的类型：404，不进存储
        var (unknown, _) = await CallbackAsync(server, "/webhooks/nobody", "{}", "application/json");
        Assert.Equal(HttpStatusCode.NotFound, unknown);

        var rows = await ListAsync(server, platform);
        Assert.Equal(["Succeeded", "Succeeded", "Failed", "Rejected"], rows.Select(static r => r.GetProperty("status").GetString()).ToList());
        Assert.Equal(["ORD-1", "ORD-2", null, null], rows.Select(static r => r.GetProperty("businessKey").GetString()).ToList());
        Assert.Equal([1, 1, 1, 0], rows.Select(static r => r.GetProperty("attempts").GetInt32()).ToList());
        Assert.Equal(("auth.login-config", "partner", "merchant-1", "POST"), (rows[0].GetProperty("operationId").GetString(), rows[0].GetProperty("kind").GetString(), rows[0].GetProperty("subpath").GetString(), rows[0].GetProperty("method").GetString()));
        Assert.Equal(JsonValueKind.Null, rows[1].GetProperty("operationId").ValueKind);
        Assert.Equal(("OPENPLATFORM_VALIDATION_013", "PROTOCOLS_DENIED_003"), (rows[2].GetProperty("errorCode").GetString(), rows[3].GetProperty("errorCode").GetString()));
        Assert.All(rows[2..], static r => Assert.False(string.IsNullOrWhiteSpace(r.GetProperty("errorMessage").GetString())));
        Assert.Equal(JsonValueKind.Null, rows[0].GetProperty("errorCode").ValueKind);
        Assert.All(rows, static r => Assert.False(string.IsNullOrEmpty(r.GetProperty("traceId").GetString())));

        // 详情：密钥类请求头、查询串与正文里的敏感字段打码，别的原样
        var invoked = await DetailAsync(server, platform, rows[0].GetProperty("id").GetString()!);
        Assert.Equal(("***", "***", "trace-7"), (Header(invoked, "X-Partner-Secret"), Header(invoked, "Authorization"), Header(invoked, "X-Partner-Trace")));
        Assert.Equal("?sign=***&page=2", invoked.GetProperty("queryString").GetString());
        var body = invoked.GetProperty("body").GetString()!;
        Assert.Contains("\"order\":\"ORD-1\"", body, StringComparison.Ordinal);
        Assert.DoesNotContain("p@ss", body, StringComparison.Ordinal);
        Assert.DoesNotContain("k-9", body, StringComparison.Ordinal);
        Assert.False(invoked.GetProperty("bodyBase64").GetBoolean());
        Assert.Equal("action=ignore&order=ORD-2&sign=***", (await DetailAsync(server, platform, rows[1].GetProperty("id").GetString()!)).GetProperty("body").GetString());
        var (missing, missingBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/inbound-webhooks/{Guid.CreateVersion7()}", token: platform));
        Assert.Equal((HttpStatusCode.NotFound, "OPENPLATFORM_NOTFOUND_004"), (missing.StatusCode, missingBody.GetProperty("code").GetString()));

        // 筛选：业务键、状态（可多选）、类型、接收时间
        Assert.Equal("ORD-2", Assert.Single(await ListAsync(server, platform, """{"field":"businessKey","operator":"eq","value":"ORD-2"}""")).GetProperty("businessKey").GetString());
        Assert.Equal(2, (await ListAsync(server, platform, """{"field":"status","operator":"in","value":"Failed,Rejected"}""")).Count);
        Assert.Empty(await ListAsync(server, platform, """{"field":"kind","operator":"eq","value":"telegram"}"""));
        Assert.Empty(await ListAsync(server, platform, $$"""{"field":"receivedAt","operator":"ge","value":"{{DateTimeOffset.UtcNow.AddHours(1):O}}"}"""));
        Assert.Equal(4, (await ListAsync(server, platform, $$"""{"field":"receivedAt","operator":"ge","value":"{{DateTimeOffset.UtcNow.AddHours(-1):O}}"}""")).Count);

        // 报文落平台库、只在平台一侧看与重放
        Assert.Equal(HttpStatusCode.Forbidden, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/inbound-webhooks:list", """{"page":{"index":1,"size":10}}""", tenant))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await ReplayAsync(server, tenant, rows[0].GetProperty("id").GetString()!)).Status);
    }

    [Fact]
    public async Task Replay_VerifiesAgainWithTheOriginal_CountsAttempts_AndReportsEachItem()
    {
        var state = new PartnerState();
        var (server, platform, _) = await StartAsync(_database.ConnectionString, state);
        await using var running = server;
        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(server, "/webhooks/partner/merchant-1", """{"action":"ignore","order":"ORD-5"}""", "application/json")).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await CallbackAsync(server, "/webhooks/partner/merchant-1", """{"action":"ignore","order":"ORD-6"}""", "application/json", secret: "forged")).Status);
        var rows = await ListAsync(server, platform);
        var (good, forged) = (rows[0].GetProperty("id").GetString()!, rows[1].GetProperty("id").GetString()!);
        var stranger = Guid.CreateVersion7().ToString();

        // 存下的密钥头是打码的，重放用加密保存的原值：验签照样通过、再派发一次、处理次数加 1；重复的只处理一次，找不到与验签不过的是失败项
        var (status, result) = await ReplayAsync(server, platform, good, good, stranger, forged);
        Assert.True(status == HttpStatusCode.OK, result.ToString());
        Assert.Equal([good], result.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        var failed = result.GetProperty("failed").EnumerateArray().ToDictionary(static f => f.GetProperty("id").GetString()!, static f => f.GetProperty("code").GetString());
        Assert.Equal(new Dictionary<string, string?> { [stranger] = "PROTOCOLS_NOTFOUND_006", [forged] = "PROTOCOLS_DENIED_003" }, failed);
        Assert.All(result.GetProperty("failed").EnumerateArray(), static f => Assert.False(string.IsNullOrWhiteSpace(f.GetProperty("message").GetString())));
        Assert.Equal(2, state.Dispatched);
        var replayed = await DetailAsync(server, platform, good);
        Assert.Equal(("Succeeded", 2, "ORD-5"), (replayed.GetProperty("status").GetString(), replayed.GetProperty("attempts").GetInt32(), replayed.GetProperty("businessKey").GetString()));
        Assert.Equal("***", Header(replayed, "X-Partner-Secret"));

        // 重放的处理方要幂等：同一报文每次重放都会再派发
        Assert.Single((await ReplayAsync(server, platform, good)).Body.GetProperty("succeeded").EnumerateArray());
        Assert.Equal((3, 3), (state.Dispatched, (await DetailAsync(server, platform, good)).GetProperty("attempts").GetInt32()));

        // 重新验签：对方换了密钥，存下的报文验不过，记成验签不通过，处理次数不变
        state.Secret = "rotated";
        var (_, rejected) = await ReplayAsync(server, platform, good);
        Assert.Equal("PROTOCOLS_DENIED_003", Assert.Single(rejected.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        var after = await DetailAsync(server, platform, good);
        Assert.Equal(("Rejected", 3, "PROTOCOLS_DENIED_003"), (after.GetProperty("status").GetString(), after.GetProperty("attempts").GetInt32(), after.GetProperty("errorCode").GetString()));
        Assert.Equal(3, state.Dispatched);

        // 一次最多 100 条
        var (tooMany, _) = await ReplayAsync(server, platform, Enumerable.Range(0, 101).Select(static _ => Guid.CreateVersion7().ToString()).ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, tooMany);
    }

    [Fact]
    public async Task Receivers_HoldOnlyTheirDeclaredPermissions_OnTheirOwnSide()
    {
        // erp 是平台接收方、shop 是租户接收方，都只声明了读用户；bare 没有声明
        var (server, _, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services
            .AddWebhookReceiver<OperatorReceiver>("erp").AddWebhookReceiverPermissions("erp", PermissionScope.Platform, IdentityPermissions.UsersRead)
            .AddWebhookReceiver<OperatorReceiver>("shop").AddWebhookReceiverPermissions("shop", PermissionScope.Tenant, IdentityPermissions.UsersRead)
            .AddWebhookReceiver<OperatorReceiver>("bare"));
        await using var running = server;
        const string Page = """{"page":{"index":1,"size":10}}""";

        // 声明过的码：以服务身份照常经管道调通
        Assert.Equal((HttpStatusCode.OK, "success"), await InvokeAsync(server, "erp", "users.list", Page));
        Assert.Equal((HttpStatusCode.OK, "success"), await InvokeAsync(server, "shop", "users.list", Page, tenant: "contoso"));

        // 没声明的码、不在自己那一侧的调用、没有声明的接收方：一律拒绝
        foreach (var (kind, operation, tenant) in new[] { ("erp", "roles.list", (string?)null), ("shop", "roles.list", "contoso"), ("erp", "users.list", "contoso"), ("shop", "users.list", null), ("bare", "users.list", null) })
        {
            var (status, code) = await InvokeAsync(server, kind, operation, Page, tenant);
            Assert.True(status == HttpStatusCode.InternalServerError && code.StartsWith("SECURITY_DENIED_", StringComparison.Ordinal), $"{kind} {operation} {tenant}: {status} {code}");
        }
    }

    [Fact]
    public async Task ReceiverPermissions_OutsideTheCatalogOrTheirSide_FailTheStartup()
    {
        var unknown = await Assert.ThrowsAnyAsync<Exception>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, configure: static builder => builder.Services
            .AddWebhookReceiver<OperatorReceiver>("erp").AddWebhookReceiverPermissions("erp", PermissionScope.Platform, "identity.users.teleport")));
        Assert.Contains("identity.users.teleport", unknown.ToString(), StringComparison.Ordinal);

        // 租户接收方声明只属于平台的码
        var platformOnly = await Assert.ThrowsAnyAsync<Exception>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, configure: static builder => builder.Services
            .AddWebhookReceiver<OperatorReceiver>("shop").AddWebhookReceiverPermissions("shop", PermissionScope.Tenant, TenancyPermissions.TenantsRead)));
        Assert.Contains(TenancyPermissions.TenantsRead, platformOnly.ToString(), StringComparison.Ordinal);

        // 通配符在登记时就拒绝
        Assert.Throws<ArgumentException>(static () => new ServiceCollection().AddWebhookReceiverPermissions("erp", PermissionScope.Platform, "*"));
    }

    [Fact]
    public async Task Sources_OverTheirRate_AreRefusedBeforeTheBodyIsRead()
    {
        // 显式打开，每个来源一小时 2 次；测试服务器没有对端地址，按请求头给出连接上的地址
        const string ClientIp = "X-Test-Client-Ip";
        var state = new PartnerState();
        var (server, platform, _) = await SettingsTestHost.StartAsync(
            _database.ConnectionString,
            configure: builder =>
            {
                builder.Configuration.AddInMemoryCollection(
                [
                    new($"{InboundWebhookRateLimitSettings.ConfigurationSection}:Enabled", "true"),
                    new($"{InboundWebhookRateLimitSettings.ConfigurationSection}:PermitLimit", "2"),
                    new($"{InboundWebhookRateLimitSettings.ConfigurationSection}:PeriodSeconds", "3600"),
                ]);
                builder.Services.AddSingleton(state).AddWebhookReceiver<PartnerReceiver>("partner");
            },
            configureApp: static app => app.Use(async (http, next) =>
            {
                if (http.Request.Headers.TryGetValue(ClientIp, out var ip))
                {
                    http.Connection.RemoteIpAddress = IPAddress.Parse(ip.ToString());
                }

                await next();
            }));
        await using var running = server;

        async Task<HttpResponseMessage> SendAsync(string address, string body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/partner") { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            request.Headers.Add("X-Partner-Secret", Secret);
            request.Headers.Add(ClientIp, address);
            request.Headers.AcceptLanguage.ParseAdd("zh-CN");
            return await server.Client.SendAsync(request);
        }

        // 额度内照常处理；用完后 429 带 Retry-After，错误码与内核的限流相同
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("203.0.113.9", """{"action":"ignore","order":"A-1"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("203.0.113.9", """{"action":"ignore","order":"A-2"}""")).StatusCode);
        using (var limited = await SendAsync("203.0.113.9", """{"action":"ignore","order":"A-3"}"""))
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
            Assert.InRange(int.Parse(limited.Headers.GetValues("Retry-After").Single(), CultureInfo.InvariantCulture), 1, 3600);
            using var problem = JsonDocument.Parse(await limited.Content.ReadAsStringAsync());
            Assert.Equal("KERNEL_UNAVAILABLE_002", problem.RootElement.GetProperty("code").GetString());
            Assert.Contains("/webhooks/partner", problem.RootElement.GetProperty("detail").GetString()!, StringComparison.Ordinal);
        }

        // 超出上限的大请求体也在读之前挡下：是 429 而不是请求体过大的 400
        var oversized = $$"""{"action":"ignore","order":"A-4","pad":"{{new string('x', 128 * 1024)}}"}""";
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync("203.0.113.9", oversized)).StatusCode);

        // 别的来源各有各的额度；那边的大请求体照常读到上限即 400
        Assert.Equal(HttpStatusCode.OK, (await SendAsync("198.51.100.4", """{"action":"ignore","order":"B-1"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync("198.51.100.4", oversized)).StatusCode);

        // 被挡下的没有读体、没有进存储，也没有派发
        Assert.Equal(["A-1", "A-2", "B-1"], (await ListAsync(server, platform)).Select(static r => r.GetProperty("businessKey").GetString()).ToList());
        Assert.Equal(3, state.Dispatched);
    }

    [Fact]
    public async Task Sources_AreNotLimited_UnlessTheDeploymentTurnsItOn()
    {
        // 只写了额度、没写开关：缺省不限流
        Assert.False(InboundWebhookRateLimitSettings.FromConfiguration(new ConfigurationBuilder().Build()).Enabled);
        const string ClientIp = "X-Test-Client-Ip";
        var state = new PartnerState();
        var (server, platform, _) = await SettingsTestHost.StartAsync(
            _database.ConnectionString,
            configure: builder =>
            {
                builder.Configuration.AddInMemoryCollection([new($"{InboundWebhookRateLimitSettings.ConfigurationSection}:PermitLimit", "1")]);
                builder.Services.AddSingleton(state).AddWebhookReceiver<PartnerReceiver>("partner");
            },
            configureApp: static app => app.Use(async (http, next) =>
            {
                if (http.Request.Headers.TryGetValue(ClientIp, out var ip))
                {
                    http.Connection.RemoteIpAddress = IPAddress.Parse(ip.ToString());
                }

                await next();
            }));
        await using var running = server;
        Assert.False(server.Services.GetRequiredService<InboundWebhookRateLimitSettings>().Enabled);

        // 同一来源连发三次都照常处理
        foreach (var order in new[] { "C-1", "C-2", "C-3" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/webhooks/partner") { Content = new StringContent($$"""{"action":"ignore","order":"{{order}}"}""", Encoding.UTF8, "application/json") };
            request.Headers.Add("X-Partner-Secret", Secret);
            request.Headers.Add(ClientIp, "203.0.113.9");
            using var response = await server.Client.SendAsync(request);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.Equal(["C-1", "C-2", "C-3"], (await ListAsync(server, platform)).Select(static r => r.GetProperty("businessKey").GetString()).ToList());
        Assert.Equal(3, state.Dispatched);
    }

    [Fact]
    public async Task RateLimitSettings_ThatAreWrong_FailTheStartup()
    {
        // 补充数不是正整数、突发大于补充数、开关不是布尔、周期超过一天
        foreach (var (key, value) in new[] { ("PermitLimit", "0"), ("Burst", "5"), ("Enabled", "maybe"), ("PeriodSeconds", "86401") })
        {
            var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
            {
                [$"{InboundWebhookRateLimitSettings.ConfigurationSection}:PermitLimit"] = "2",
                [$"{InboundWebhookRateLimitSettings.ConfigurationSection}:{key}"] = value,
            };
            var failure = await Assert.ThrowsAsync<ArgumentException>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, settings: settings));
            Assert.StartsWith($"'{InboundWebhookRateLimitSettings.ConfigurationSection}", failure.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Retention_RemovesWebhooksOlderThanTheRetentionDays()
    {
        var state = new PartnerState();
        var (server, platform, _) = await StartAsync(_database.ConnectionString, state);
        await using var running = server;
        Assert.Equal(HttpStatusCode.OK, (await CallbackAsync(server, "/webhooks/partner", """{"action":"ignore","order":"ORD-NEW"}""", "application/json")).Status);
        var old = DateTimeOffset.UtcNow.AddDays(-40);
        await server.Services.GetRequiredService<IInboundWebhookStore>().SaveAsync(new InboundWebhook
        {
            Id = Guid.CreateVersion7(old).ToString("N"),
            Kind = "partner",
            Method = "POST",
            Path = "/webhooks/partner",
            Body = "{}"u8.ToArray(),
            ReceivedAt = old,
        }, CancellationToken.None);
        Assert.Equal(2, (await ListAsync(server, platform)).Count);

        async Task<Result> RunAsync() => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            await ctx.Services.GetRequiredService<InboundWebhookRetentionJob>().RunAsync(JobRun.Create(new JobName(InboundWebhookRetentionJob.Name), DateTimeOffset.UtcNow, JobTrigger.Manual), ctx));

        // 缺省保留 30 天：40 天前的删掉，刚收到的留着
        Assert.True((await RunAsync()).IsSuccess);
        Assert.Equal("ORD-NEW", Assert.Single(await ListAsync(server, platform)).GetProperty("businessKey").GetString());

        // 参数写了不合法的值：作业失败，不按错误的保留期删
        var (config, _) = await SettingsTestHost.SetBuiltInConfigAsync(server, platform, InboundWebhookRetentionJob.RetentionDaysConfigKey, "0");
        Assert.Equal(HttpStatusCode.OK, config);
        Assert.Equal(OpenPlatformErrors.RetentionInvalid, (await RunAsync()).Error?.Code);
    }
}
