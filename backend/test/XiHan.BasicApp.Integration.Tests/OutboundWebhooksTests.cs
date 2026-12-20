// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Webhooks;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.OpenPlatform;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.OpenPlatform.Jobs;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;
using XiHan.Framework.Messaging.Abstractions.Envelopes;
using XiHan.Framework.Messaging.Abstractions.Outbox;
using XiHan.Framework.Messaging.Abstractions.Publishing;
using XiHan.Framework.Messaging.InMemory;
using XiHan.Framework.Messaging.RabbitMQ;
using XiHan.Framework.Messaging.Redis;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证出站 Webhook 的订阅与投递
/// </summary>
/// <remarks>
/// 公开事件转成投递、签名「时间戳 \n 请求体」的 HMAC-SHA256；失败按配置的间隔经延迟消息重试，同一次尝试重复执行时只留先记下的结果，成功判定可要求响应体带约定文本；连续失败达到阈值自动停用并通知所属账号；
/// 推送地址过出站策略；订阅方只看自己的，两侧互相看不到；管理员指定的所属账号须是本侧在用的；已结束的投递可以重推，过了保留期的被作业删掉；事件带调用方区域的名称；种子引起的事件不推送
/// 假的接收方顶替具名 HttpClient 的主处理器（地址策略的用例不顶替）
/// </remarks>
public sealed class OutboundWebhooksTests : IDisposable
{
    private const string UserCreated = Topics.IdentityUserCreated;

    /// <summary>
    /// 用例里不会自己发生的事件：经入队接口直接投，不会混进别的事件
    /// </summary>
    private const string Quiet = Topics.WorkflowApprovalCompleted;

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 收到的一次推送
    /// </summary>
    private sealed record Received(Uri Url, IReadOnlyDictionary<string, string> Headers, string Body, DateTimeOffset At);

    /// <summary>
    /// 假的接收方：记下每次推送，按收到的推送决定怎么响应，可以拖着不应答
    /// </summary>
    private sealed class Receiver : HttpMessageHandler
    {
        private readonly ConcurrentQueue<Received> _received = new();

        public Func<Received, (HttpStatusCode Status, string Body)> Respond { get; set; } = static _ => (HttpStatusCode.OK, "ok");

        public TimeSpan Delay { get; set; }

        /// <summary>
        /// 响应头照发、响应体读到一半断开
        /// </summary>
        public bool BreakBody { get; set; }

        /// <summary>
        /// 第一次推送等它完成才应答，不设即不等
        /// </summary>
        public Task? HoldFirst { get; set; }

        public IReadOnlyList<Received> All => [.. _received];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var headers = request.Headers.ToDictionary(static h => h.Key, static h => string.Join(',', h.Value), StringComparer.OrdinalIgnoreCase);
            var received = new Received(request.RequestUri!, headers, body, DateTimeOffset.UtcNow);
            _received.Enqueue(received);
            if (HoldFirst is { } release && ReferenceEquals(received, All[0]))
            {
                await release.WaitAsync(cancellationToken);
            }

            if (Delay > TimeSpan.Zero)
            {
                await Task.Delay(Delay, cancellationToken);
            }

            var (status, text) = Respond(received);
            return new HttpResponseMessage(status) { Content = BreakBody ? new StreamContent(new BrokenStream()) : new StringContent(text, Encoding.UTF8, "text/plain") };
        }
    }

    /// <summary>
    /// 一读就断开的响应体
    /// </summary>
    private sealed class BrokenStream : MemoryStream
    {
        public override bool CanSeek => false;

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) => throw new HttpIOException(HttpRequestError.ResponseEnded, "The response ended prematurely.");
    }

    [Fact]
    public async Task SlowReceivers_TimeOut()
    {
        var receiver = new Receiver { Delay = TimeSpan.FromSeconds(5) };
        var (server, platform, _) = await StartAsync(receiver, ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty), ("BasicApp:OpenPlatform:Webhooks:TimeoutSeconds", "1"));
        await using var _ = server;
        await CreateAsync(server, platform, "slow", "https://slow.example.test/hook", [Quiet]);

        var ids = await EnqueueAsync(server, "{}");
        var timedOut = await DeliveryAsync(server, platform, d => d.GetProperty("id").GetString() == ids[0].ToString() && d.GetProperty("status").GetString() == "Failed");
        Assert.Equal("Timeout", timedOut.GetProperty("failure").GetString());
        Assert.InRange(timedOut.GetProperty("elapsedMs").GetInt32(), 900, 4900);
    }

    [Fact]
    public async Task ReceiversThatDropTheResponse_CountAsNetworkFailures()
    {
        var receiver = new Receiver { BreakBody = true };
        var (server, platform, _) = await StartAsync(receiver, ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty));
        await using var _ = server;
        await CreateAsync(server, platform, "dropping", "https://dropping.example.test/hook", [Quiet]);

        var ids = await EnqueueAsync(server, "{}");
        var dropped = await DeliveryAsync(server, platform, d => d.GetProperty("id").GetString() == ids[0].ToString() && d.GetProperty("status").GetString() == "Failed");
        Assert.Equal("Network", dropped.GetProperty("failure").GetString());
        Assert.Single(receiver.All);
    }

    [Fact]
    public async Task PublicEvents_AreSignedAndRetried_UntilTheReceiverSucceeds_AndCanBeRedelivered()
    {
        // 开通租户时初始化管理员的事件也可能晚到：只看这个用户的推送，第一次 500、之后成功
        var failedOnce = 0;
        var receiver = new Receiver();
        receiver.Respond = r => r.Body.Contains("hook.ann", StringComparison.Ordinal) && Interlocked.Exchange(ref failedOnce, 1) == 0 ? (HttpStatusCode.InternalServerError, "down") : (HttpStatusCode.OK, "ok");
        var (server, platform, _) = await StartAsync(receiver, ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", "1,1"));
        await using var _ = server;
        var (secret, subscriptionId) = await CreateAsync(server, platform, "crm", "https://receiver.example.test/hooks?source=basicapp", [UserCreated]);

        // 平台建用户：公开事件转成投递，第一次 500、隔一秒重试成功
        var (created, user) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"hook.ann","displayName":"Ann"}""", platform));
        Assert.True(created.StatusCode == HttpStatusCode.Created, user.GetRawText());
        var userId = user.GetProperty("id").GetString()!;
        List<Received> Ann() => [.. receiver.All.Where(static r => r.Body.Contains("hook.ann", StringComparison.Ordinal))];
        await EventuallyAsync(() => Ann().Count >= 2);
        var first = Ann()[0];
        var second = Ann()[1];
        Assert.Equal("https://receiver.example.test/hooks?source=basicapp", first.Url.AbsoluteUri);
        Assert.True(second.At - first.At >= TimeSpan.FromMilliseconds(900), $"retried after {(second.At - first.At).TotalMilliseconds} ms");
        foreach (var received in new[] { first, second })
        {
            AssertSigned(received, secret);
            Assert.Equal(UserCreated, received.Headers[WebhookProtocol.EventTypeHeader]);
        }

        // 同一个事件、同一条投递、同一份请求体，签名按各自的时间戳
        Assert.Equal((first.Headers[WebhookProtocol.EventIdHeader], first.Headers[WebhookProtocol.DeliveryIdHeader], first.Body), (second.Headers[WebhookProtocol.EventIdHeader], second.Headers[WebhookProtocol.DeliveryIdHeader], second.Body));
        using (var envelope = JsonDocument.Parse(first.Body))
        {
            Assert.Equal((first.Headers[WebhookProtocol.EventIdHeader], UserCreated), (envelope.RootElement.GetProperty("id").GetString(), envelope.RootElement.GetProperty("type").GetString()));
            Assert.Equal(userId, envelope.RootElement.GetProperty("data").GetProperty("userId").GetString());
        }

        var delivery = await DeliveryAsync(server, platform, d => d.GetProperty("businessKey").GetString() == userId && d.GetProperty("status").GetString() == "Succeeded");
        Assert.Equal((2, 200, userId, subscriptionId, "crm"), (delivery.GetProperty("attempts").GetInt32(), delivery.GetProperty("responseStatus").GetInt32(), delivery.GetProperty("businessKey").GetString(), delivery.GetProperty("subscriptionId").GetString(), delivery.GetProperty("subscriptionName").GetString()));
        Assert.Equal(JsonValueKind.Null, delivery.GetProperty("failure").ValueKind);
        var deliveryId = delivery.GetProperty("id").GetString()!;
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/webhook-deliveries/{deliveryId}", token: platform));
        Assert.Equal((first.Body, "ok"), (detail.GetProperty("payload").GetString(), detail.GetProperty("responseBody").GetString()));
        var (byKey, byKeyBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-deliveries:list", $$"""{"page":{"index":1,"size":20},"filters":[{"field":"businessKey","operator":"eq","value":"{{userId}}"},{"field":"eventType","operator":"eq","value":"{{UserCreated}}"}]}""", platform));
        Assert.True(byKey.StatusCode == HttpStatusCode.OK, byKeyBody.GetRawText());
        Assert.Equal(1, byKeyBody.GetProperty("total").GetInt32());

        // 重推：另起一条，事件 ID 不变、投递 ID 是新的；不存在的逐项失败
        var unknown = Guid.NewGuid();
        var (redelivered, redeliveredBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-deliveries:redeliver", $$"""{"ids":["{{deliveryId}}","{{unknown}}"]}""", platform));
        Assert.True(redelivered.StatusCode == HttpStatusCode.OK, redeliveredBody.GetRawText());
        Assert.Equal([deliveryId], redeliveredBody.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal(OpenPlatformErrors.WebhookDeliveryNotFound, Assert.Single(redeliveredBody.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        await EventuallyAsync(() => Ann().Count >= 3);
        var third = Ann()[2];
        AssertSigned(third, secret);
        Assert.Equal(first.Headers[WebhookProtocol.EventIdHeader], third.Headers[WebhookProtocol.EventIdHeader]);
        Assert.NotEqual(first.Headers[WebhookProtocol.DeliveryIdHeader], third.Headers[WebhookProtocol.DeliveryIdHeader]);
        var again = await DeliveryAsync(server, platform, d => d.GetProperty("redeliveryOf").GetString() == deliveryId && d.GetProperty("status").GetString() == "Succeeded");
        Assert.Equal(1, again.GetProperty("attempts").GetInt32());

        // 重置密钥：之后的推送按新密钥签
        var (reset, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/webhook-subscriptions/{subscriptionId}:reset-secret", "{}", platform));
        Assert.True(reset.StatusCode == HttpStatusCode.OK, resetBody.GetRawText());
        var renewed = resetBody.GetProperty("secret").GetString()!;
        Assert.NotEqual(secret, renewed);
        await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-deliveries:redeliver", $$"""{"ids":["{{deliveryId}}"]}""", platform));
        await EventuallyAsync(() => Ann().Count >= 4);
        AssertSigned(Ann()[3], renewed);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheSameAttemptRunTwiceAtOnce_KeepsOnlyTheResultRecordedFirst(bool recordedFirstSucceeds)
    {
        // 同一次尝试的消息重投，两边都读到还没试过的投递：先发出的那次一直等着应答，后发出的那次先记下结果
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var receiver = new Receiver { HoldFirst = release.Task };
        receiver.Respond = received => ReferenceEquals(received, receiver.All[0]) != recordedFirstSucceeds ? (HttpStatusCode.OK, "ok") : (HttpStatusCode.InternalServerError, "down");
        var (server, platform, _) = await StartAsync(receiver, ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", "3600"));
        await using var _ = server;
        var (_, subscriptionId) = await CreateAsync(server, platform, "twice", "https://receiver.example.test/twice", [Quiet]);

        // 直接写一条等待中的投递、不排期，两次尝试都由用例发起
        var at = DateTimeOffset.UtcNow;
        var row = new SysWebhookDelivery
        {
            Id = Guid.CreateVersion7(at),
            ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            OwnerTenantId = TenantIds.Platform,
            SubscriptionId = Guid.Parse(subscriptionId),
            EventId = Guid.CreateVersion7(at).ToString(),
            EventType = Quiet,
            TargetUrl = "https://receiver.example.test/twice",
            Payload = "{}",
            Status = WebhookDeliveryStatus.Pending,
            NextAt = at,
            CreatedAt = at.UtcDateTime,
        };
        (await StoreScope.WriteAsync(server.Services.GetRequiredService<IServiceScopeFactory>(), async (services, ct) =>
        {
            await services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysWebhookDelivery)).Insertable(row).SplitTable().ExecuteCommandAsync();
            return Result.Success();
        }, TestContext.Current.CancellationToken)).ThrowIfFailure();

        Task<Result> AttemptAsync() => SettingsTestHost.InvokeAsync(server, null, async ctx => await ctx.Services.GetRequiredService<WebhookSender>().AttemptAsync(row.Id, 1, ctx));
        var late = AttemptAsync();
        await EventuallyAsync(() => receiver.All.Count == 1);
        Assert.True((await AttemptAsync()).IsSuccess);
        release.SetResult();
        Assert.True((await late).IsSuccess);

        // 迟到的结果不盖掉已记下的，也不动订阅的连续失败：记下成功的不再转回等待，记下失败的仍按排期重试
        var recorded = Assert.Single(await DeliveriesAsync(server, platform));
        Assert.Equal(2, receiver.All.Count);
        Assert.Equal(
            recordedFirstSucceeds ? ("Succeeded", 1, 200, JsonValueKind.Null) : ("Pending", 1, 500, JsonValueKind.String),
            (recorded.GetProperty("status").GetString(), recorded.GetProperty("attempts").GetInt32(), recorded.GetProperty("responseStatus").GetInt32(), recorded.GetProperty("nextAt").ValueKind));
        Assert.Equal(recordedFirstSucceeds ? 0 : 1, (await SubscriptionAsync(server, platform, subscriptionId)).GetProperty("consecutiveFailures").GetInt32());
    }

    [Fact]
    public async Task SuccessText_RetryExhaustion_AndConsecutiveFailures_DisableTheSubscription()
    {
        var receiver = new Receiver { Respond = static _ => (HttpStatusCode.OK, "nope") };
        var (server, platform, _) = await StartAsync(receiver, ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", "1"));
        await using var _ = server;
        var (_, subscriptionId) = await CreateAsync(server, platform, "erp", "https://receiver.example.test/erp", [Quiet], successText: "ACK", failureThreshold: 3);

        // 2xx 但没有约定文本：失败，重试一次后放弃；连续失败计 2
        var firstIds = await EnqueueAsync(server, """{"order":"A-1"}""");
        var exhausted = await DeliveryAsync(server, platform, d => d.GetProperty("id").GetString() == firstIds[0].ToString() && d.GetProperty("status").GetString() == "Failed");
        Assert.Equal((2, 200, "Text"), (exhausted.GetProperty("attempts").GetInt32(), exhausted.GetProperty("responseStatus").GetInt32(), exhausted.GetProperty("failure").GetString()));
        var subscription = await SubscriptionAsync(server, platform, subscriptionId);
        Assert.Equal(("Enabled", 2), (subscription.GetProperty("status").GetString(), subscription.GetProperty("consecutiveFailures").GetInt32()));

        // 第三次失败达到阈值：自动停用、不再重试，通知所属账号
        var secondIds = await EnqueueAsync(server, """{"order":"A-2"}""");
        var stopped = await DeliveryAsync(server, platform, d => d.GetProperty("id").GetString() == secondIds[0].ToString() && d.GetProperty("status").GetString() == "Failed");
        Assert.Equal(1, stopped.GetProperty("attempts").GetInt32());
        subscription = await SubscriptionAsync(server, platform, subscriptionId);
        Assert.Equal(("AutoDisabled", 3), (subscription.GetProperty("status").GetString(), subscription.GetProperty("consecutiveFailures").GetInt32()));
        Assert.NotEqual(JsonValueKind.Null, subscription.GetProperty("autoDisabledAt").ValueKind);
        var (_, inbox) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/inbox:list", "{}", platform, "en-US"));
        var notice = Assert.Single(inbox.GetProperty("items").EnumerateArray(), static n => n.GetProperty("link").GetString() == WebhookSender.NoticeLink);
        Assert.Contains("erp", notice.GetProperty("content").GetString(), StringComparison.Ordinal);

        // 停用的订阅不再入队；停用的不能重推
        Assert.Empty(await EnqueueAsync(server, """{"order":"A-3"}"""));
        var (refused, refusedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-deliveries:redeliver", $$"""{"ids":["{{firstIds[0]}}"]}""", platform));
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Equal(OpenPlatformErrors.WebhookSubscriptionNotEnabled, Assert.Single(refusedBody.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());

        // 重新启用清零；带约定文本即成功，这一次改投的地址生效
        receiver.Respond = static _ => (HttpStatusCode.OK, "<xml>ACK</xml>");
        var (enabled, enabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/webhook-subscriptions/{subscriptionId}:set-status", """{"isEnabled":true}""", platform));
        Assert.True(enabled.StatusCode == HttpStatusCode.OK, enabledBody.GetRawText());
        Assert.Equal(("Enabled", 0), (enabledBody.GetProperty("status").GetString(), enabledBody.GetProperty("consecutiveFailures").GetInt32()));
        var before = receiver.All.Count;
        var overridden = await EnqueueAsync(server, """{"order":"A-4"}""", new Uri("https://callback.example.test/once"));
        var succeeded = await DeliveryAsync(server, platform, d => d.GetProperty("id").GetString() == overridden[0].ToString() && d.GetProperty("status").GetString() == "Succeeded");
        Assert.Equal("https://callback.example.test/once", succeeded.GetProperty("targetUrl").GetString());
        Assert.Equal("https://callback.example.test/once", receiver.All[before].Url.AbsoluteUri);

        // 事件类型须是公开事件
        var invalid = await SettingsTestHost.InvokeAsync(server, null, ctx => ctx.Services.GetRequiredService<IWebhookDispatcher>().EnqueueAsync(ctx, WebhookOwner.Side, "basicapp.crm.order-paid", JsonElement.Parse("{}")));
        Assert.Equal(OpenPlatformErrors.WebhookEventTypeUnsupported, invalid.Error?.Code);
    }

    [Fact]
    public async Task Addresses_TheOutboundPolicyDenies_AreRefused()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Configuration.AddInMemoryCollection(
        [
            new("XiHan:Security:Outbound:AllowLoopback", "false"),
            new("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty),
        ]));
        await using var _ = server;

        // 字面 IP 在建的时候就拒；不是 http / https 的也拒
        foreach (var (url, code) in new[] { ("http://127.0.0.1:8080/hook", OpenPlatformErrors.WebhookAddressDenied), ("http://169.254.169.254/latest", OpenPlatformErrors.WebhookAddressDenied), ("ftp://receiver.example.test/hook", OpenPlatformErrors.WebhookUrlInvalid), ("https://user:pass@receiver.example.test/hook", OpenPlatformErrors.WebhookUrlInvalid) })
        {
            var (refused, refusedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-subscriptions", Subscription("bad", url, [UserCreated]), platform));
            Assert.True(refused.StatusCode == HttpStatusCode.BadRequest, refusedBody.GetRawText());
            Assert.Equal(code, refusedBody.GetProperty("code").GetString());
        }

        // 主机名到发送时才解析：解析到回环即被连接回调拦下，记为 Blocked，不重试
        await CreateAsync(server, platform, "local", "http://localhost:9/hook", [Quiet]);
        var ids = await EnqueueAsync(server, "{}");
        var blocked = await DeliveryAsync(server, platform, d => d.GetProperty("id").GetString() == ids[0].ToString() && d.GetProperty("status").GetString() == "Failed");
        Assert.Equal(("Blocked", 1), (blocked.GetProperty("failure").GetString(), blocked.GetProperty("attempts").GetInt32()));
        Assert.Equal(JsonValueKind.Null, blocked.GetProperty("responseStatus").ValueKind);
    }

    [Fact]
    public async Task EventsRaisedBySeeding_AreNotPushed()
    {
        var receiver = new Receiver();
        var target = new SeedingEvents();
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.PostConfigure<HttpClientFactoryOptions>(WebhookSender.HttpClientName, options => options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = receiver));
            builder.Services.AddSingleton(target);
            builder.Services.AddSeeder<SeedingEventsSeeder>();
        });
        await using var _ = server;
        await CreateAsync(server, platform, "platform-side", "https://receiver.example.test/platform", [Quiet]);
        await CreateAsync(server, tenant, "tenant-side", "https://receiver.example.test/tenant", [Quiet]);

        // 种子在平台一侧与租户作用域里各发一条，之后两侧的业务调用各发一条
        target.Tenant = "contoso";
        await server.RunSeedersAsync([SeedingEventsSeeder.SeederName]);
        Assert.True((await SettingsTestHost.InvokeAsync(server, null, ctx => ctx.Services.GetRequiredService<IMessagePublisher>().PublishAsync(Quiet, SeedingEventsSeeder.Envelope("live"), ctx.CancellationToken))).IsSuccess);
        Assert.True((await SettingsTestHost.InvokeAsync(server, "contoso", ctx => ctx.Services.GetRequiredService<IMessagePublisher>().PublishAsync(Quiet, SeedingEventsSeeder.Envelope("live"), ctx.CancellationToken))).IsSuccess);
        await EventuallyAsync(() => receiver.All.Count >= 2);

        // 种子的两条先发：等过一阵也没有转成投递
        await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
        Assert.All(receiver.All, static r => Assert.Contains("\"marker\":\"live\"", r.Body, StringComparison.Ordinal));
        Assert.Equal(["/platform", "/tenant"], receiver.All.Select(static r => r.Url.AbsolutePath).Order(StringComparer.Ordinal));
        Assert.Single(await DeliveriesAsync(server, platform));
        Assert.Single(await DeliveriesAsync(server, tenant));
    }

    [Fact]
    public async Task Subscribers_SeeOnlyTheirOwn_AndSidesAreIsolated()
    {
        var receiver = new Receiver();
        var (server, platform, tenant) = await StartAsync(receiver, ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty));
        await using var _ = server;

        // 租户里的普通账号在个人中心建订阅：只看得到自己的，模仿之外都能做
        var (createdErin, erinBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"erin","displayName":"Erin","password":"Erin@123456"}""", tenant));
        Assert.True(createdErin.StatusCode == HttpStatusCode.Created, erinBody.GetRawText());
        var erin = (await AuthFlowTests.LoginAsync(server, "erin", "Erin@123456", "contoso")).GetProperty("accessToken").GetString()!;
        var (mine, mineBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/my-webhook-subscriptions", """{"name":"erin-hook","url":"https://erin.example.test/hook","eventTypes":["basicapp.identity.user-created"],"failureThreshold":5}""", erin));
        Assert.True(mine.StatusCode == HttpStatusCode.Created, mineBody.GetRawText());
        var erinSubscription = mineBody.GetProperty("id").GetString()!;
        var (_, adminCreated) = await CreateAsync(server, tenant, "tenant-hook", "https://tenant.example.test/hook", [UserCreated]);
        var (_, platformCreated) = await CreateAsync(server, platform, "platform-hook", "https://platform.example.test/hook", [UserCreated]);

        var (_, erinList) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/my-webhook-subscriptions", token: erin));
        Assert.Equal([erinSubscription], erinList.GetProperty("items").EnumerateArray().Select(static s => s.GetProperty("id").GetString()).ToList());
        Assert.Equal("erin", erinList.GetProperty("items")[0].GetProperty("userName").GetString());
        var (otherOne, otherOneBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/my-webhook-subscriptions/{adminCreated}", token: erin));
        Assert.Equal((HttpStatusCode.NotFound, OpenPlatformErrors.WebhookSubscriptionNotFound), (otherOne.StatusCode, otherOneBody.GetProperty("code").GetString()));
        var (deleteOther, deleteOtherBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/my-webhook-subscriptions?ids={adminCreated}", token: erin));
        Assert.Equal(HttpStatusCode.OK, deleteOther.StatusCode);
        Assert.Equal(OpenPlatformErrors.WebhookSubscriptionNotFound, Assert.Single(deleteOtherBody.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        var (adminOnly, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-subscriptions:list", "{}", erin));
        Assert.Equal(HttpStatusCode.Forbidden, adminOnly.StatusCode);
        var (types, typesBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/webhook-subscriptions:event-types", token: erin));
        Assert.Equal(HttpStatusCode.OK, types.StatusCode);
        Assert.Contains(UserCreated, typesBody.GetProperty("items").EnumerateArray().Select(static t => t.GetProperty("type").GetString()));

        // 管理员看本侧全部；两侧互相看不到
        Assert.Equal(new[] { adminCreated, erinSubscription }.Order(StringComparer.Ordinal), (await SubscriptionIdsAsync(server, tenant)).Order(StringComparer.Ordinal));
        Assert.Equal([platformCreated], await SubscriptionIdsAsync(server, platform));
        var (crossGet, crossGetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/webhook-subscriptions/{platformCreated}", token: tenant));
        Assert.Equal((HttpStatusCode.NotFound, OpenPlatformErrors.WebhookSubscriptionNotFound), (crossGet.StatusCode, crossGetBody.GetProperty("code").GetString()));

        // 租户里发生的事件只投给本侧的订阅（业务键是用户 ID）
        var (frank, frankBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"frank","displayName":"Frank"}""", tenant));
        Assert.True(frank.StatusCode == HttpStatusCode.Created, frankBody.GetRawText());
        var frankId = frankBody.GetProperty("id").GetString();
        await EventuallyAsync(() => receiver.All.Count(r => r.Body.Contains("frank", StringComparison.Ordinal)) >= 2);
        await Task.Delay(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
        Assert.Equal(["erin.example.test", "tenant.example.test"], receiver.All.Where(static r => r.Body.Contains("frank", StringComparison.Ordinal)).Select(static r => r.Url.Host).Order(StringComparer.Ordinal).ToList());
        Assert.Equal(2, (await DeliveriesAsync(server, tenant)).Count(d => d.GetProperty("businessKey").GetString() == frankId));
        Assert.DoesNotContain(await DeliveriesAsync(server, platform), d => d.GetProperty("businessKey").GetString() == frankId);

        // 平台的事件只投给平台的订阅；跨侧取投递当作不存在
        var (_, graceBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"grace","displayName":"Grace"}""", platform));
        var graceId = graceBody.GetProperty("id").GetString();
        var platformDelivery = await DeliveryAsync(server, platform, d => d.GetProperty("businessKey").GetString() == graceId && d.GetProperty("status").GetString() == "Succeeded");
        Assert.Equal(platformCreated, platformDelivery.GetProperty("subscriptionId").GetString());
        Assert.DoesNotContain(await DeliveriesAsync(server, tenant), d => d.GetProperty("businessKey").GetString() == graceId);
        var (crossDelivery, crossDeliveryBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/webhook-deliveries/{platformDelivery.GetProperty("id").GetString()}", token: tenant));
        Assert.Equal((HttpStatusCode.NotFound, OpenPlatformErrors.WebhookDeliveryNotFound), (crossDelivery.StatusCode, crossDeliveryBody.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task Retention_RemovesFinishedDeliveriesOlderThanTheRetentionDays()
    {
        var receiver = new Receiver();
        var (server, platform, _) = await StartAsync(receiver, ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty));
        await using var _ = server;
        var (_, subscriptionId) = await CreateAsync(server, platform, "keep", "https://receiver.example.test/keep", [Quiet]);
        var fresh = (await EnqueueAsync(server, "{}"))[0].ToString();
        await DeliveryAsync(server, platform, d => d.GetProperty("id").GetString() == fresh && d.GetProperty("status").GetString() == "Succeeded");

        // 40 天前入队的两条：一条已结束、一条还在等待
        var old = DateTimeOffset.UtcNow.AddDays(-40);
        SysWebhookDelivery Old(DateTimeOffset at, WebhookDeliveryStatus status) => new()
        {
            Id = Guid.CreateVersion7(at),
            OwnerTenantId = TenantIds.Platform,
            SubscriptionId = Guid.Parse(subscriptionId),
            EventId = Guid.CreateVersion7(at).ToString(),
            EventType = Quiet,
            TargetUrl = "https://receiver.example.test/keep",
            Payload = "{}",
            Status = status,
            Attempts = status == WebhookDeliveryStatus.Pending ? 0 : 1,
            CreatedAt = at.UtcDateTime,
        };
        var finished = Old(old, WebhookDeliveryStatus.Succeeded);
        var waiting = Old(old.AddMinutes(1), WebhookDeliveryStatus.Pending);
        (await StoreScope.WriteAsync(server.Services.GetRequiredService<IServiceScopeFactory>(), async (services, ct) =>
        {
            await services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysWebhookDelivery)).Insertable(new List<SysWebhookDelivery> { finished, waiting }).SplitTable().ExecuteCommandAsync();
            return Result.Success();
        }, TestContext.Current.CancellationToken)).ThrowIfFailure();
        Assert.Equal(3, (await DeliveriesAsync(server, platform)).Count);

        async Task<Result> RunAsync() => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            await ctx.Services.GetRequiredService<WebhookDeliveryRetentionJob>().RunAsync(JobRun.Create(new JobName(WebhookDeliveryRetentionJob.Name), DateTimeOffset.UtcNow, JobTrigger.Manual), ctx));

        // 缺省保留 30 天：40 天前已结束的删掉，还在等待的与刚入队的留着
        Assert.True((await RunAsync()).IsSuccess);
        Assert.Equal(new[] { waiting.Id.ToString(), fresh }.Order(StringComparer.Ordinal), (await DeliveriesAsync(server, platform)).Select(static d => d.GetProperty("id").GetString()!).Order(StringComparer.Ordinal));

        // 参数写了不合法的值：作业失败，不按错误的保留期删
        var (config, _) = await SettingsTestHost.SetBuiltInConfigAsync(server, platform, WebhookDeliveryRetentionJob.RetentionDaysConfigKey, "0");
        Assert.Equal(HttpStatusCode.OK, config);
        Assert.Equal(OpenPlatformErrors.RetentionInvalid, (await RunAsync()).Error?.Code);
    }

    [Fact]
    public async Task Administrators_ChooseTheOwner_AmongActiveAccountsOfTheirSide()
    {
        var (server, platform, tenant) = await StartAsync(new Receiver(), ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty));
        await using var _ = server;
        async Task<string> UserAsync(string token, string userName)
        {
            var (created, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", $$"""{"userName":"{{userName}}","displayName":"{{userName}}"}""", token));
            Assert.True(created.StatusCode == HttpStatusCode.Created, body.GetRawText());
            return body.GetProperty("id").GetString()!;
        }

        string Owned(string name, string? userId)
            => JsonSerializer.Serialize(new { name, url = "https://owner.example.test/hook", eventTypes = new[] { UserCreated }, successText = (string?)null, failureThreshold = 10, isEnabled = true, userId, remark = (string?)null });

        var helen = await UserAsync(tenant, "helen");
        var ivan = await UserAsync(tenant, "ivan");
        var platformUser = await UserAsync(platform, "judy");
        var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:disable", $$"""{"ids":["{{ivan}}"]}""", tenant));
        Assert.True(disabled.StatusCode == HttpStatusCode.OK && disabledBody.GetProperty("failed").GetArrayLength() == 0, disabledBody.GetRawText());

        // 指定本侧在用的账号：订阅归他
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-subscriptions", Owned("for-helen", helen), tenant));
        Assert.True(created.StatusCode == HttpStatusCode.Created, createdBody.GetRawText());
        var subscription = await SubscriptionAsync(server, tenant, createdBody.GetProperty("id").GetString()!);
        Assert.Equal((helen, "helen"), (subscription.GetProperty("userId").GetString(), subscription.GetProperty("userName").GetString()));

        // 停用的、别的侧的、不存在的：同一个校验错误，文案不带账号 ID
        foreach (var userId in new[] { ivan, platformUser, Guid.NewGuid().ToString() })
        {
            var (refused, refusedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-subscriptions", Owned("refused", userId), tenant));
            Assert.True(refused.StatusCode == HttpStatusCode.BadRequest, refusedBody.GetRawText());
            Assert.Equal(OpenPlatformErrors.WebhookOwnerInvalid, refusedBody.GetProperty("code").GetString());
            Assert.DoesNotContain(userId, refusedBody.GetProperty("detail").GetString()!, StringComparison.OrdinalIgnoreCase);
        }

        // 改所属账号同样只能换成本侧在用的账号
        var (moved, movedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/webhook-subscriptions/{subscription.GetProperty("id").GetString()}", Owned("for-helen", ivan), tenant));
        Assert.Equal((HttpStatusCode.BadRequest, OpenPlatformErrors.WebhookOwnerInvalid), (moved.StatusCode, movedBody.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task EventTypes_CarryTheirNameInTheCallersLanguage()
    {
        var (server, platform, _) = await StartAsync(new Receiver(), ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty));
        await using var _ = server;
        async Task<Dictionary<string, string>> NamesAsync(string locale)
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/webhook-subscriptions:event-types", token: platform, acceptLanguage: locale));
            Assert.True(response.StatusCode == HttpStatusCode.OK, body.GetRawText());
            return body.GetProperty("items").EnumerateArray().ToDictionary(static t => t.GetProperty("type").GetString()!, static t => t.GetProperty("name").GetString()!);
        }

        var english = await NamesAsync("en-US");
        var chinese = await NamesAsync("zh-CN");
        Assert.Equal(PublicEvents.All.Select(static e => e.Topic).Order(StringComparer.Ordinal), english.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("User created", "用户已创建"), (english[UserCreated], chinese[UserCreated]));
        Assert.Equal(("Approval completed", "审批已结束"), (english[Quiet], chinese[Quiet]));
        Assert.Equal(("Department membership changed", "部门成员已变更"), (english[Topics.OrganizationMembershipChanged], chinese[Topics.OrganizationMembershipChanged]));
        Assert.Equal(("Tenant created", "租户已创建"), (english[Topics.TenancyTenantCreated], chinese[Topics.TenancyTenantCreated]));
    }

    [Fact]
    public async Task EventTypes_LeaveOutTheEventsOfAModuleThatIsOff()
    {
        // Workflow 关掉时它的公开事件不登记，不列出；其余的名字照样从发出它的包的目录按区域取
        var (server, platform, _) = await StartAsync(new Receiver(), ("BasicApp:OpenPlatform:Webhooks:RetryDelaySeconds", string.Empty), ("BasicApp:Modules:Workflow:Enabled", "false"));
        await using var _ = server;
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/webhook-subscriptions:event-types", token: platform, acceptLanguage: "ja-JP"));
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.GetRawText());
        var names = body.GetProperty("items").EnumerateArray().ToDictionary(static t => t.GetProperty("type").GetString()!, static t => t.GetProperty("name").GetString()!);
        Assert.Equal(PublicEvents.All.Where(static e => e.Package != "workflow").Select(static e => e.Topic).Order(StringComparer.Ordinal), names.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("ユーザーの作成", "テナントの作成"), (names[UserCreated], names[Topics.TenancyTenantCreated]));
    }

    [Theory]
    [InlineData("memory")]
    [InlineData("rabbitmq")]
    [InlineData("redis")]
    public async Task Scheduler_ResolvesToTheOutbox_WithEachBroker(string broker)
    {
        List<KeyValuePair<string, string?>> settings = [];
        var variable = broker switch { "rabbitmq" => "XIHAN_TEST_RABBITMQ", "redis" => "XIHAN_TEST_REDIS", _ => null };
        if (variable is not null)
        {
            var connection = Environment.GetEnvironmentVariable(variable);
            Assert.SkipWhen(string.IsNullOrWhiteSpace(connection), $"{variable} is not set; this case only runs against a real server.");
            settings.Add(broker == "redis" ? new("XiHan:Messaging:Redis:Configuration", connection) : new("XiHan:Bindings:queue:value", connection));
        }

        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: settings);
        await using var scope = server.Services.CreateAsyncScope();
        Assert.IsType<OutboxScheduler>(scope.ServiceProvider.GetRequiredService<IMessageScheduler>());
        var expected = broker switch { "rabbitmq" => typeof(RabbitMQMessageScheduler), "redis" => typeof(RedisMessageBroker), _ => typeof(InMemoryMessageScheduler) };
        Assert.IsType(expected, scope.ServiceProvider.GetRequiredService<IDelayedMessageBroker>());
    }

    private Task<(BasicAppTestServer Server, string Platform, string Tenant)> StartAsync(Receiver receiver, params (string Key, string Value)[] settings)
        => SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection(settings.Select(static s => new KeyValuePair<string, string?>(s.Key, s.Value)));
            builder.Services.PostConfigure<HttpClientFactoryOptions>(WebhookSender.HttpClientName, options => options.HttpMessageHandlerBuilderActions.Add(handlers => handlers.PrimaryHandler = receiver));
        });

    private static string Subscription(string name, string url, string[] eventTypes, string? successText = null, int failureThreshold = 10)
        => JsonSerializer.Serialize(new { name, url, eventTypes, successText, failureThreshold, isEnabled = true, userId = (Guid?)null, remark = (string?)null });

    /// <summary>
    /// 管理员建一个订阅
    /// </summary>
    /// <returns>签名密钥与订阅 ID</returns>
    private static async Task<(string Secret, string Id)> CreateAsync(BasicAppTestServer server, string token, string name, string url, string[] eventTypes, string? successText = null, int failureThreshold = 10)
    {
        var (created, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-subscriptions", Subscription(name, url, eventTypes, successText, failureThreshold), token));
        Assert.True(created.StatusCode == HttpStatusCode.Created, body.GetRawText());
        return (body.GetProperty("secret").GetString()!, body.GetProperty("id").GetString()!);
    }

    /// <summary>
    /// 在平台一侧经 Contracts 的入队接口给这一侧的订阅入队
    /// </summary>
    private static async Task<IReadOnlyList<Guid>> EnqueueAsync(BasicAppTestServer server, string payload, Uri? urlOverride = null)
    {
        var enqueued = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            using var document = JsonDocument.Parse(payload);
            return await ctx.Services.GetRequiredService<IWebhookDispatcher>().EnqueueAsync(ctx, WebhookOwner.Side, Quiet, document.RootElement.Clone(), urlOverride);
        });
        return enqueued.ValueOrThrow();
    }

    private static async Task<JsonElement> SubscriptionAsync(BasicAppTestServer server, string token, string id)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/webhook-subscriptions/{id}", token: token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.GetRawText());
        return body;
    }

    private static async Task<List<string>> SubscriptionIdsAsync(BasicAppTestServer server, string token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-subscriptions:list", """{"page":{"index":1,"size":100}}""", token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.GetRawText());
        return [.. body.GetProperty("items").EnumerateArray().Select(static s => s.GetProperty("id").GetString()!)];
    }

    private static async Task<List<JsonElement>> DeliveriesAsync(BasicAppTestServer server, string token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/webhook-deliveries:list", """{"page":{"index":1,"size":100},"sorts":[{"field":"createdAt"}]}""", token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, body.GetRawText());
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    /// <summary>
    /// 等到列表里出现符合条件的投递
    /// </summary>
    private static async Task<JsonElement> DeliveryAsync(BasicAppTestServer server, string token, Func<JsonElement, bool> match)
    {
        JsonElement found = default;
        await EventuallyAsync(async () =>
        {
            found = (await DeliveriesAsync(server, token)).FirstOrDefault(match);
            return found.ValueKind == JsonValueKind.Object;
        });
        return found;
    }

    /// <summary>
    /// 核对签名：用订阅密钥对「X-Timestamp \n 请求体」做 HMAC-SHA256，时间戳在一分钟内
    /// </summary>
    private static void AssertSigned(Received received, string secret)
    {
        var timestamp = received.Headers[WebhookProtocol.TimestampHeader];
        var expected = Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(timestamp + "\n" + received.Body)));
        Assert.Equal(expected, received.Headers[WebhookProtocol.SignatureHeader]);
        var sent = DateTimeOffset.FromUnixTimeSeconds(long.Parse(timestamp, CultureInfo.InvariantCulture));
        Assert.True((DateTimeOffset.UtcNow - sent).Duration() < TimeSpan.FromMinutes(1));
    }

    /// <summary>
    /// 种子要在哪个租户里发事件
    /// </summary>
    /// <remarks>
    /// 起服务时种子全跑一遍，那时还没有这个租户：没给就不发
    /// </remarks>
    private sealed class SeedingEvents
    {
        public string? Tenant { get; set; }
    }

    /// <summary>
    /// 在平台一侧与指定租户的作用域里各发一条事件的种子
    /// </summary>
    private sealed class SeedingEventsSeeder(SeedingEvents target, ITenantScopeRunner tenants) : ISeeder
    {
        public const string SeederName = "test.seeding-events";

        public string Name => SeederName;

        public int Order => SeedOrders.PlatformData + 999;

        public static MessageEnvelope Envelope(string marker) => new()
        {
            Id = Guid.NewGuid().ToString("N"),
            Source = "/" + Quiet,
            Type = Quiet,
            Data = Encoding.UTF8.GetBytes($$"""{"marker":"{{marker}}"}"""),
        };

        public async ValueTask<Result> SeedAsync(InvocationContext context)
        {
            if (target.Tenant is not { } tenant)
            {
                return Result.Success();
            }

            // 租户作用域先写完再写外层：SQLite 同时只能有一个写事务
            var published = await tenants.RunAsync(tenant, ctx => ctx.Services.GetRequiredService<IMessagePublisher>().PublishAsync(Quiet, Envelope("seeded"), ctx.CancellationToken), context.CancellationToken);
            return published.IsFailure
                ? published
                : await context.Services.GetRequiredService<IMessagePublisher>().PublishAsync(Quiet, Envelope("seeded"), context.CancellationToken);
        }
    }

    private static Task EventuallyAsync(Func<bool> condition) => EventuallyAsync(() => Task.FromResult(condition()));

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 300; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Fail("The condition was not met within 30 seconds.");
    }
}
