// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Host.Contracts;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.Messaging.Abstractions.Envelopes;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 首批公开事件：建用户、改账号状态、开通租户，以及导出的事件契约
/// </summary>
/// <remarks>
/// 方案 E5.4 与 D7：领域事件随业务写入进发件箱，信封带发生时的租户；事件契约 <c>events.json</c> 与 Contracts 的公开事件一一对应
/// </remarks>
public sealed class PublicEventsTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task IdentityAndTenancy_PublishTheirPublicEvents_WithTheTenantOfTheChange()
    {
        var received = new ConcurrentQueue<MessageDelivery>();
        var (server, platform, contoso) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddSingleton(received)
            .AddMessageHandler<RecordingHandler>(Topics.IdentityUserCreated)
            .AddMessageHandler<RecordingHandler>(Topics.IdentityUserStatusChanged)
            .AddMessageHandler<RecordingHandler>(Topics.TenancyTenantCreated));
        await using var _ = server;

        // 租户管理员建用户、停用它；再停用一次状态没变，不再发
        var (created, user) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"events.alice","displayName":"Alice"}""", contoso));
        Assert.True(created.StatusCode == HttpStatusCode.Created, user.GetRawText());
        var userId = user.GetProperty("id").GetString()!;
        var disable = JsonSerializer.Serialize(new { ids = new[] { userId } });
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:disable", disable, contoso))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users:disable", disable, contoso))).Response.StatusCode);

        // 平台开通租户：在平台一侧发生，信封不带租户
        var enterprise = await EditionsTests.EditionIdAsync(server, platform, "enterprise");
        var (tenant, tenantBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", JsonSerializer.Serialize(new { tenantId = "events-tenant", name = "Events Tenant", editionId = enterprise }), platform));
        Assert.True(tenant.StatusCode == HttpStatusCode.Created, tenantBody.GetRawText());

        // 各主题各自一条队列，主题之间不保证先后：三条都等到再断言
        await EventuallyAsync(() => received.Any(d => d.Topic == Topics.IdentityUserCreated && Data(d).GetProperty("userId").GetString() == userId)
            && received.Any(d => d.Topic == Topics.IdentityUserStatusChanged && Data(d).GetProperty("userId").GetString() == userId)
            && received.Any(static d => d.Topic == Topics.TenancyTenantCreated && Data(d).GetProperty("tenantId").GetString() == "events-tenant"));
        var userCreated = received.Single(d => d.Topic == Topics.IdentityUserCreated && Data(d).GetProperty("userId").GetString() == userId);
        var home = Data(userCreated).GetProperty("homeTenantId").GetString();
        Assert.Equal(("events.alice", "Alice", Topics.IdentityUserCreated, userId), (Data(userCreated).GetProperty("userName").GetString(), Data(userCreated).GetProperty("displayName").GetString(), userCreated.Envelope.Type, userCreated.Envelope.Subject));
        Assert.Equal(home, userCreated.Envelope.Extensions[EnvelopeExtensions.Tenant]);

        var statusChanged = Assert.Single(received, d => d.Topic == Topics.IdentityUserStatusChanged && Data(d).GetProperty("userId").GetString() == userId);
        Assert.Equal(("Disabled", home), (Data(statusChanged).GetProperty("status").GetString(), Data(statusChanged).GetProperty("homeTenantId").GetString()));

        // 测试宿主开通 contoso 时也发过一条：按租户 ID 取这一条
        var tenantCreated = Assert.Single(received, static d => d.Topic == Topics.TenancyTenantCreated && Data(d).GetProperty("tenantId").GetString() == "events-tenant");
        Assert.Equal(("events-tenant", "Events Tenant", enterprise), (Data(tenantCreated).GetProperty("tenantId").GetString(), Data(tenantCreated).GetProperty("name").GetString(), Data(tenantCreated).GetProperty("editionId").GetString()));
        Assert.False(tenantCreated.Envelope.Extensions.ContainsKey(EnvelopeExtensions.Tenant));
    }

    [Fact]
    public void EventContract_ListsThePublicEvents_WithTheSchemaOfTheirPayload()
    {
        var contract = JsonDocument.Parse(ContractsExporter.BuildEvents()).RootElement;
        var events = contract.GetProperty("events").EnumerateArray().ToList();
        Assert.Equal(PublicEvents.All.Select(static e => e.Topic).Order(StringComparer.Ordinal), events.Select(static e => e.GetProperty("topic").GetString()!));
        Assert.All(events, static e => Assert.Equal(e.GetProperty("topic").GetString(), e.GetProperty("type").GetString()));

        // 载荷的 Schema 与线上的形状一致：成员名是驼峰
        var created = events.Single(static e => e.GetProperty("topic").GetString() == Topics.IdentityUserCreated);
        Assert.Equal("identity", created.GetProperty("package").GetString());
        Assert.Equal(["displayName", "homeTenantId", "occurredAt", "userId", "userName"], created.GetProperty("schema").GetProperty("properties").EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AddPublicEvent_TakesOnlyPublicEvents_AndCountsATopicOnce()
    {
        var services = new ServiceCollection().AddPublicEvent(Topics.IdentityUserCreated).AddPublicEvent(Topics.IdentityUserCreated);
        Assert.Same(PublicEvents.Find(Topics.IdentityUserCreated), Assert.Single(services, static d => d.ServiceType == typeof(PublicEvent)).ImplementationInstance);

        // 包内自用的主题不是公开事件
        Assert.Throws<ArgumentException>(static () => new ServiceCollection().AddPublicEvent(Topics.RealtimePresenceChanged));
    }

    private static JsonElement Data(MessageDelivery delivery) => JsonDocument.Parse(delivery.Envelope.Data).RootElement;

    private static async Task EventuallyAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        Assert.Fail("The condition was not met within 15 seconds.");
    }

    /// <summary>
    /// 把收到的消息记进共享队列的测试处理器
    /// </summary>
    private sealed class RecordingHandler(ConcurrentQueue<MessageDelivery> received) : IMessageHandler
    {
        /// <inheritdoc />
        public ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
        {
            received.Enqueue(delivery);
            return ValueTask.FromResult(Result.Success());
        }
    }
}
