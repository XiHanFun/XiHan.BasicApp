// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Tenancy.Domain.Entities;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证系统设置、租户与套餐、运维三块的演示数据
/// </summary>
/// <remarks>
/// 参数、字典、编号规则与发号记录、站点设置、补充的套餐与到期提醒、作业运行历史：每个页面都有数据、各状态都有、关联对得上，再跑一遍种子不重复，删掉的不补
/// </remarks>
public sealed class DemoSystemSeedTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, json);
    }

    private static async Task<JsonElement> ItemsAsync(BasicAppTestServer server, string path, string token, object? filters = null, string? keyword = null)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Post, path, new { page = new { index = 1, size = 500 }, keyword, filters = filters ?? Array.Empty<object>() }, token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body.GetProperty("items");
    }

    private static List<string?> Values(JsonElement items, string field) => items.EnumerateArray().Select(i => i.GetProperty(field).GetString()).ToList();

    private static JsonElement Find(JsonElement items, string field, string value) => items.EnumerateArray().Single(i => i.GetProperty(field).GetString() == value);

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<BasicAppTestServer> StartAsync(TestDatabase database)
    {
        var server = await BasicAppTestServer.StartAsync(database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        return server;
    }

    [Fact]
    public async Task Settings_HaveConfigsDictsNumberingAndSites_OnBothSides_AndAreWrittenOnce()
    {
        await using var server = await StartAsync(_database);
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var admin = await LoginAsync(server, "admin", DemoRoster.Password, DemoRoster.TenantId);

        // 参数：平台自定义参数五种类型、启停、加密、允许与不许覆盖都有；平台只看平台的
        var platformConfigs = await ItemsAsync(server, "/api/configs:list", platform, new[] { new { field = "isBuiltIn", @operator = "eq", value = "false" } });
        Assert.All(platformConfigs.EnumerateArray(), c => Assert.True(c.GetProperty("isPlatform").GetBoolean()));
        Assert.True(platformConfigs.GetArrayLength() >= 15);
        Assert.Equal(["Array", "Boolean", "Json", "Number", "Text"], Values(platformConfigs, "dataType").Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["Active", "Disabled"], Values(platformConfigs, "status").Distinct().Order(StringComparer.Ordinal));
        var secret = Find(platformConfigs, "key", "integration.erp.api-key");
        Assert.True(secret.GetProperty("isEncrypted").GetBoolean());
        Assert.True(secret.GetProperty("hasValue").GetBoolean());
        Assert.NotEqual("demo-placeholder-secret", secret.GetProperty("value").GetString());
        Assert.True(Find(platformConfigs, "key", "portal.service-hotline").GetProperty("allowTenantOverride").GetBoolean());
        Assert.False(Find(platformConfigs, "key", "hr.leave.annual-rules").GetProperty("allowTenantOverride").GetBoolean());

        // 租户看平台的加自己的：覆盖平台参数（含一项停用的覆盖）、自己的参数与内建参数的覆盖
        var demoOwn = await ItemsAsync(server, "/api/configs:list", admin, new[] { new { field = "owner", @operator = "eq", value = "tenant" } });
        Assert.All(demoOwn.EnumerateArray(), c => Assert.Equal(DemoRoster.TenantId, c.GetProperty("ownerTenantId").GetString()));
        Assert.Contains("portal.service-hotline", Values(demoOwn, "key"));
        Assert.Contains("sales.quarterly-target", Values(demoOwn, "key"));
        Assert.Contains("openplatform.api-credential-rate-limit", Values(demoOwn, "key"));
        Assert.Contains("settings.site", Values(demoOwn, "key"));
        Assert.Equal("Disabled", Find(demoOwn, "key", "hr.attendance.workdays").GetProperty("status").GetString());
        Assert.Equal("400-600-1234", Find(demoOwn, "key", "portal.service-hotline").GetProperty("value").GetString());
        var demoVisible = await ItemsAsync(server, "/api/configs:list", admin);
        Assert.Contains("integration.erp.endpoint", Values(demoVisible, "key"));

        // 字典：平台的业务字典与租户自己的字典，启停、树形与缺省项；租户的字典平台看不到
        var platformDicts = await ItemsAsync(server, "/api/dicts:list", platform);
        foreach (var code in new[] { "customer_industry", "opportunity_stage", "contract_status", "expense_category", "payment_method", "leave_type", "purchase_category", "ticket_priority", "project_status", "customer_source" })
        {
            Assert.Contains(code, Values(platformDicts, "code"));
        }

        Assert.DoesNotContain("meeting_room", Values(platformDicts, "code"));
        Assert.Equal("Disabled", Find(platformDicts, "code", "customer_source").GetProperty("status").GetString());
        var demoDicts = await ItemsAsync(server, "/api/dicts:list", admin, new[] { new { field = "owner", @operator = "eq", value = "tenant" } });
        Assert.Equal(["kpi_grade", "meeting_room", "product_line"], Values(demoDicts, "code").Order(StringComparer.Ordinal));
        Assert.Equal("Disabled", Find(demoDicts, "code", "kpi_grade").GetProperty("status").GetString());

        var (_, leave) = await SendAsync(server, HttpMethod.Get, "/api/dicts:options?code=leave_type", null, admin);
        var leaveTypes = leave.GetProperty("items");
        Assert.True(Find(leaveTypes, "value", "annual").GetProperty("isDefault").GetBoolean());
        Assert.True(Find(leaveTypes, "value", "home_visit").GetProperty("disabled").GetBoolean());
        var (_, expense) = await SendAsync(server, HttpMethod.Get, "/api/dicts:options?code=expense_category", null, admin);
        Assert.Equal("travel", Find(expense.GetProperty("items"), "value", "hotel").GetProperty("parentValue").GetString());
        var (_, rooms) = await SendAsync(server, HttpMethod.Get, "/api/dicts:options?code=meeting_room", null, admin);
        Assert.Equal(5, rooms.GetProperty("items").GetArrayLength());

        // 编号规则：平台的与租户的、严格与号段、四种重置周期、启停、发过号与没发过号
        var platformRules = await ItemsAsync(server, "/api/numbering-rules:list", platform);
        Assert.Equal(["invoice", "legacy-order", "tenant-contract", "ticket"], Values(platformRules, "code").Order(StringComparer.Ordinal));
        var legacy = Find(platformRules, "code", "legacy-order");
        Assert.Equal("Disabled", legacy.GetProperty("status").GetString());
        Assert.False(legacy.GetProperty("hasAllocated").GetBoolean());
        var demoRules = await ItemsAsync(server, "/api/numbering-rules:list", admin);
        Assert.Equal(["contract", "customer", "expense", "invoice", "leave", "project", "purchase", "ticket", "visitor"], Values(demoRules, "code").Order(StringComparer.Ordinal));
        Assert.Equal(["Daily", "Monthly", "Never", "Yearly"], Values(demoRules, "resetCycle").Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["Segment", "Strict"], Values(demoRules, "allocationMode").Distinct().Order(StringComparer.Ordinal));
        var visitor = Find(demoRules, "code", "visitor");
        Assert.Equal("Disabled", visitor.GetProperty("status").GetString());
        Assert.True(visitor.GetProperty("hasAllocated").GetBoolean());
        Assert.False(Find(demoRules, "code", "project").GetProperty("hasAllocated").GetBoolean());

        // 发号记录按格式与周期推算：规则的流水停在最后一次发号上，真实发号接着发
        var expenseRule = Find(demoRules, "code", "expense");
        var (_, expensePage) = await SendAsync(server, HttpMethod.Post, $"/api/numbering-rules/{expenseRule.GetProperty("id").GetString()}:allocations", new { page = new { index = 1, size = 100 } }, admin);
        var allocations = expensePage.GetProperty("items");
        Assert.Equal(16, allocations.GetArrayLength());
        var latest = allocations[0];
        Assert.Equal(expenseRule.GetProperty("currentPeriod").GetString(), latest.GetProperty("periodKey").GetString());
        Assert.Equal(expenseRule.GetProperty("currentValue").GetInt64(), latest.GetProperty("endValue").GetInt64());
        Assert.StartsWith("BX-", latest.GetProperty("firstNumber").GetString(), StringComparison.Ordinal);
        Assert.Equal("workflow.expense", latest.GetProperty("businessType").GetString());
        var (generated, generatedBody) = await SendAsync(server, HttpMethod.Post, "/api/numbering-rules:generate", new { code = "expense", idempotencyKey = "demo-test-1", count = 1 }, admin);
        Assert.True(generated == HttpStatusCode.OK, generatedBody.ToString());
        Assert.StartsWith("BX-", generatedBody.GetProperty("numbers")[0].GetString(), StringComparison.Ordinal);

        // 平台共用规则的记录带发起的租户；号段模式的规则当前值是段尾
        var ticket = Find(platformRules, "code", "ticket");
        var (_, ticketPage) = await SendAsync(server, HttpMethod.Post, $"/api/numbering-rules/{ticket.GetProperty("id").GetString()}:allocations", new { page = new { index = 1, size = 100 } }, platform);
        Assert.Equal(["demo", "platform"], Values(ticketPage.GetProperty("items"), "requestTenantId").Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(0, ticket.GetProperty("currentValue").GetInt64() % 50);
        var (_, contracts) = await SendAsync(server, HttpMethod.Post, $"/api/numbering-rules/{Find(platformRules, "code", "tenant-contract").GetProperty("id").GetString()}:allocations", new { page = new { index = 1, size = 100 } }, platform);
        Assert.Equal(["demo", "edu", "retail", "sample-tech", "startup"], Values(contracts.GetProperty("items"), "businessId").Order(StringComparer.Ordinal));

        // 站点设置：租户有自己的品牌，没写的沿用平台的
        var (_, site) = await SendAsync(server, HttpMethod.Get, "/api/site", null, admin);
        Assert.False(site.GetProperty("isPlatform").GetBoolean());
        Assert.Equal("演示协同办公", site.GetProperty("own").GetProperty("name").GetString());
        Assert.Equal("演示租户", site.GetProperty("own").GetProperty("copyrightOwner").GetString());
        Assert.NotEqual(JsonValueKind.Null, site.GetProperty("inherited").ValueKind);

        // 再跑一遍不重复；运营删掉的参数不补
        var hotline = Find(demoOwn, "key", "portal.service-hotline").GetProperty("id").GetString();
        var (removed, _) = await SendAsync(server, HttpMethod.Delete, $"/api/configs?ids={hotline}", null, admin);
        Assert.Equal(HttpStatusCode.OK, removed);
        await server.RunSeedersAsync();
        Assert.Equal(platformConfigs.GetArrayLength(), (await ItemsAsync(server, "/api/configs:list", platform, new[] { new { field = "isBuiltIn", @operator = "eq", value = "false" } })).GetArrayLength());
        Assert.DoesNotContain("portal.service-hotline", Values(await ItemsAsync(server, "/api/configs:list", admin, new[] { new { field = "owner", @operator = "eq", value = "tenant" } }), "key"));
        Assert.Equal(platformDicts.GetArrayLength(), (await ItemsAsync(server, "/api/dicts:list", platform)).GetArrayLength());
        Assert.Equal(demoRules.GetArrayLength(), (await ItemsAsync(server, "/api/numbering-rules:list", admin)).GetArrayLength());
        var (_, again) = await SendAsync(server, HttpMethod.Post, $"/api/numbering-rules/{expenseRule.GetProperty("id").GetString()}:allocations", new { page = new { index = 1, size = 100 } }, admin);
        Assert.Equal(17, again.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task TenancyAndMaintenance_HaveEditionsRemindersAndJobRuns_AndAreWrittenOnce()
    {
        await using var server = await StartAsync(_database);
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var admin = await LoginAsync(server, "admin", DemoRoster.Password, DemoRoster.TenantId);

        // 套餐：四档之外有停用的旧标准版与集团定制版
        var (_, editionsBody) = await SendAsync(server, HttpMethod.Get, "/api/editions", null, platform);
        var editions = editionsBody.GetProperty("items");
        Assert.Equal(["basic", "enterprise", "free", "group-custom", "pro", "standard"], Values(editions, "code").Order(StringComparer.Ordinal));
        Assert.Equal("Disabled", Find(editions, "code", "standard").GetProperty("status").GetString());
        Assert.Equal("Active", Find(editions, "code", "group-custom").GetProperty("status").GetString());

        // 到期提醒：即将到期的 trial 发过 7 天的，下一次是 1 天；已到期的 edu 发过三次，30 天那次租户侧没有收件人
        var (_, tenantsBody) = await SendAsync(server, HttpMethod.Post, "/api/tenants:list", new { page = new { index = 1, size = 50 } }, platform);
        async Task<JsonElement> ReminderOfAsync(string tenantId)
        {
            var id = Find(tenantsBody.GetProperty("items"), "tenantId", tenantId).GetProperty("id").GetString();
            var (status, detail) = await SendAsync(server, HttpMethod.Get, $"/api/tenants/{id}", null, platform);
            Assert.True(status == HttpStatusCode.OK, detail.ToString());
            return detail.GetProperty("expiryReminder");
        }

        var trial = await ReminderOfAsync("trial");
        Assert.Equal([7], trial.GetProperty("sent").EnumerateArray().Select(static s => s.GetProperty("days").GetInt32()));
        Assert.Equal(1, trial.GetProperty("nextDays").GetInt32());
        var edu = await ReminderOfAsync("edu");
        var sent = edu.GetProperty("sent").EnumerateArray().ToList();
        Assert.Equal([30, 7, 1], sent.Select(static s => s.GetProperty("days").GetInt32()));
        Assert.Equal("TENANCY_VALIDATION_011", sent[0].GetProperty("errorCode").GetString());
        Assert.Contains("'edu'", sent[0].GetProperty("errorMessage").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, sent[0].GetProperty("recipientCount").GetInt32());
        Assert.Equal(JsonValueKind.Null, sent[1].GetProperty("errorCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, edu.GetProperty("nextDays").ValueKind);

        // 我的订阅：主演示租户是企业版、长期有效
        var (_, subscription) = await SendAsync(server, HttpMethod.Get, "/api/subscription", null, admin);
        Assert.Equal("enterprise", subscription.GetProperty("editionCode").GetString());
        Assert.False(subscription.GetProperty("isExpired").GetBoolean());

        // 作业运行历史：成功、失败、取消与失联都有，触发方式有计划、手动、重试与恢复，重试指回首次运行
        var runs = await ItemsAsync(server, "/api/job-runs:list", platform);
        Assert.True(runs.GetArrayLength() >= 60);
        Assert.Equal(["Canceled", "Failed", "Lost", "Succeeded"], Values(runs, "state").Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["Manual", "Recovery", "Retry", "Schedule"], Values(runs, "trigger").Distinct().Order(StringComparer.Ordinal));
        var retry = runs.EnumerateArray().Single(r => r.GetProperty("trigger").GetString() == "Retry");
        Assert.Equal(2, retry.GetProperty("attempt").GetInt32());
        var first = runs.EnumerateArray().Single(r => r.GetProperty("id").GetString() == retry.GetProperty("retryOf").GetString());
        Assert.Equal("Failed", first.GetProperty("state").GetString());
        Assert.Equal("auditing.retention", first.GetProperty("job").GetString());
        var lost = runs.EnumerateArray().Single(r => r.GetProperty("state").GetString() == "Lost");
        Assert.Contains(runs.EnumerateArray(), r => r.GetProperty("triggerName").GetString() == "recovery-" + lost.GetProperty("id").GetString());

        // 作业列表的上一次结果来自运行历史（调度引擎把代码作业同步进作业表之后才带出来，等它同步完）；运维的其余页面是运行时信息，非空即可
        async Task<JsonElement> UploadsJobAsync() => Find((await SendAsync(server, HttpMethod.Post, "/api/jobs:list", new { page = new { index = 1, size = 50 } }, platform)).Body.GetProperty("items"), "name", "files.uploads.expire");
        var uploads = await UploadsJobAsync();
        for (var attempt = 0; attempt < 150 && uploads.GetProperty("triggers").GetArrayLength() == 0; attempt++)
        {
            await Task.Delay(100);
            uploads = await UploadsJobAsync();
        }

        Assert.Equal("Succeeded", runs.EnumerateArray().First(r => r.GetProperty("job").GetString() == "files.uploads.expire").GetProperty("state").GetString());
        Assert.True(uploads.GetProperty("last").GetProperty("succeeded").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Get, "/api/server", null, platform)).Status);
        Assert.True((await SendAsync(server, HttpMethod.Get, "/api/caches:namespaces", null, platform)).Body.GetProperty("items").GetArrayLength() > 0);

        // 再跑一遍不重复
        await server.RunSeedersAsync();
        Assert.Equal(runs.GetArrayLength(), (await ItemsAsync(server, "/api/job-runs:list", platform, new[] { new { field = "node", @operator = "eq", value = "app-node-01:2184:7c1e9a3f" } })).GetArrayLength()
            + (await ItemsAsync(server, "/api/job-runs:list", platform, new[] { new { field = "node", @operator = "eq", value = "app-node-02:2240:b52d0e6c" } })).GetArrayLength()
            + runs.EnumerateArray().Count(r => !r.GetProperty("nodeId").GetString()!.StartsWith("app-node-", StringComparison.Ordinal)));
        Assert.Equal([30, 7, 1], (await ReminderOfAsync("edu")).GetProperty("sent").EnumerateArray().Select(static s => s.GetProperty("days").GetInt32()));
        var (_, editionsAgain) = await SendAsync(server, HttpMethod.Get, "/api/editions", null, platform);
        Assert.Equal(6, editionsAgain.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task CustomEdition_HasNoImpersonation_AndRemovedTenantsAndMembersStayGone()
    {
        await using var server = await StartAsync(_database);
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");

        // 集团定制版给了身份管理，但与别的套餐一样不含模仿登录
        var (_, editions) = await SendAsync(server, HttpMethod.Get, "/api/editions", null, platform);
        var custom = Find(editions.GetProperty("items"), "code", "group-custom").GetProperty("id").GetString();
        var permissions = (await SendAsync(server, HttpMethod.Get, $"/api/editions/{custom}", null, platform)).Body.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()!).ToList();
        Assert.Contains("identity.users.update", permissions);
        Assert.DoesNotContain(permissions, static p => p.Contains(".impersonation.", StringComparison.Ordinal));

        async Task<JsonElement> MembersAsync() => (await SendAsync(server, HttpMethod.Get, $"/api/tenant-members?tenantId={DemoRoster.TenantId}", null, platform)).Body.GetProperty("items");
        async Task<List<string?>> TenantsAsync() => Values((await SendAsync(server, HttpMethod.Post, "/api/tenants:list", new { page = new { index = 1, size = 50 } }, platform)).Body.GetProperty("items"), "tenantId");

        // 运营删了一个演示租户、移出一名成员
        var member = (await MembersAsync()).EnumerateArray().First().GetProperty("id").GetString();
        var (removed, removedBody) = await SendAsync(server, HttpMethod.Delete, $"/api/tenant-members?ids={member}", null, platform);
        Assert.True(removed == HttpStatusCode.OK && removedBody.GetProperty("failed").GetArrayLength() == 0, removedBody.ToString());
        (await server.InvokeAsync(static async ctx =>
        {
            var tenants = ctx.Services.GetRequiredService<IRepository<SysTenant, Guid>>();
            var tenant = Assert.Single(await tenants.ListAsync(EntityQuery.All<SysTenant>().Where(new Specification<SysTenant>(static t => t.TenantId == "startup")), ctx.CancellationToken));
            return await tenants.RemoveAsync(tenant, ctx.CancellationToken);
        })).ThrowIfFailure();
        var (tenants, members) = (await TenantsAsync(), (await MembersAsync()).GetArrayLength());
        Assert.DoesNotContain("startup", tenants);

        // 再跑种子都不补回来
        await server.RunSeedersAsync();
        Assert.Equal(tenants, await TenantsAsync());
        Assert.Equal(members, (await MembersAsync()).GetArrayLength());
    }
}
