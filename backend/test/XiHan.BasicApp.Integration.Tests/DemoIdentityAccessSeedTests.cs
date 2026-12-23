// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证身份与访问控制的演示数据
/// </summary>
/// <remarks>
/// 各页面有数据、状态齐全、彼此关联，常用演示账号照常登录，种子重跑不重复
/// </remarks>
public sealed class DemoIdentityAccessSeedTests : IDisposable
{
    private const string Page = """{"page":{"index":1,"size":500}}""";

    private static readonly string[] _demoGuests = ["admin", "manager", "lead", "hr"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task IdentityPages_CoverSecurityStates_SessionsCredentialsAndParties_AndSeedOnce()
    {
        await using var server = await StartAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 在线用户：多种浏览器、系统与设备，有属地的与内网的，有一条模仿登录；常用演示账号没有预置会话，已吊销与已过期的不在列表里
        var sessions = await ItemsAsync(server, "/api/sessions:list", admin);
        Assert.True(sessions.Count >= 30, $"sessions: {sessions.Count}");
        Assert.Superset(new HashSet<string?> { "Chrome", "Edge", "Safari", "Firefox", "Opera" }, Strings(sessions, "browser"));
        Assert.Superset(new HashSet<string?> { "Windows", "macOS", "iOS", "Android", "Linux" }, Strings(sessions, "os"));
        Assert.Superset(new HashSet<string?> { "Desktop", "Mobile", "Tablet" }, Strings(sessions, "device"));
        Assert.Contains(sessions, s => s.GetProperty("location").GetString() == "中国 上海 电信");
        Assert.Contains(sessions, s => s.GetProperty("location").ValueKind == JsonValueKind.Null);
        var impersonated = Assert.Single(sessions, s => s.GetProperty("impersonatorUserId").ValueKind != JsonValueKind.Null);
        Assert.Equal("luoqian", impersonated.GetProperty("userName").GetString());
        Assert.Equal(["admin"], sessions.Where(s => _demoGuests.Contains(s.GetProperty("userName").GetString())).Select(static s => s.GetProperty("userName").GetString()).ToList());
        Assert.DoesNotContain(sessions, s => s.GetProperty("userName").GetString() is "linxue" or "pengfei" or "zhoujie" or "fengyu");
        Assert.Equal(3, sessions.Count(s => s.GetProperty("userName").GetString() == "songtao"));
        Assert.Contains(sessions, s => s.GetProperty("userName").GetString() == "huaxin.zhangtao");

        // 用户：双因素、临时锁定、管理员锁定、停用与外部账号都有；常用演示账号不受影响
        var users = (await ItemsAsync(server, "/api/users:list", admin)).ToDictionary(static u => u.GetProperty("userName").GetString()!);
        Assert.True(users["denghui"].GetProperty("twoFactorEnabled").GetBoolean());
        Assert.True(users["xuming"].GetProperty("isLocked").GetBoolean());
        Assert.Equal("Active", users["xuming"].GetProperty("status").GetString());
        Assert.Equal("Locked", users["zhoujie"].GetProperty("status").GetString());
        Assert.Equal("Disabled", users["linxue"].GetProperty("status").GetString());
        Assert.True(users["huaxin.zhangtao"].GetProperty("isExternalAccount").GetBoolean());
        Assert.Equal("Disabled", users["jinding.chenxi"].GetProperty("status").GetString());
        foreach (var guest in _demoGuests)
        {
            Assert.False(users[guest].GetProperty("twoFactorEnabled").GetBoolean(), guest);
            Assert.False(users[guest].GetProperty("isLocked").GetBoolean(), guest);
        }

        var denghui = await DetailAsync(server, users["denghui"], admin);
        Assert.Equal(["Totp"], denghui.GetProperty("security").GetProperty("twoFactorMethods").EnumerateArray().Select(static m => m.GetString()));
        Assert.Equal(1, denghui.GetProperty("security").GetProperty("trustedDeviceCount").GetInt32());
        var jiangbo = (await DetailAsync(server, users["jiangbo"], admin)).GetProperty("security");
        Assert.Equal(new HashSet<string?> { "Totp", "Email" }, jiangbo.GetProperty("twoFactorMethods").EnumerateArray().Select(static m => m.GetString()).ToHashSet());
        Assert.NotEqual(JsonValueKind.Null, denghui.GetProperty("currentSession").ValueKind);
        var xuming = (await DetailAsync(server, users["xuming"], admin)).GetProperty("security");
        Assert.Equal(5, xuming.GetProperty("failedAccessCount").GetInt32());
        Assert.True(xuming.GetProperty("lockoutEndAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
        var wuting = (await DetailAsync(server, users["wuting"], admin)).GetProperty("security");
        Assert.Equal(2, wuting.GetProperty("failedAccessCount").GetInt32());
        Assert.False(wuting.GetProperty("isLocked").GetBoolean());
        var (policy, policyBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/users/{users["jiangbo"].GetProperty("id").GetString()}:login-policy", token: admin));
        Assert.True(policy.StatusCode == HttpStatusCode.OK, policyBody.ToString());
        Assert.False(policyBody.GetProperty("allowMultiLogin").GetBoolean());

        // 开放接口凭证：启用、停用、从未调用、限流覆盖都有，都挂在演示租户的成员名下
        var credentials = await ItemsAsync(server, "/api/api-credentials:list", admin);
        Assert.Equal(10, credentials.Count);
        Assert.Equal(new HashSet<bool> { true, false }, credentials.Select(static c => c.GetProperty("isEnabled").GetBoolean()).ToHashSet());
        Assert.Contains(credentials, c => c.GetProperty("lastUsedAt").ValueKind == JsonValueKind.Null);
        var orders = Assert.Single(credentials, c => c.GetProperty("name").GetString() == "订单同步服务");
        Assert.Equal("wuting", orders.GetProperty("userName").GetString());
        Assert.Equal(1200, orders.GetProperty("rateLimitPermits").GetInt32());
        Assert.True(orders.GetProperty("createdAt").GetDateTimeOffset() < DateTimeOffset.UtcNow.AddDays(-30));

        // 外部主体：三种类别、启停都有，带外部账号与主账号，也有还没开账号的
        var parties = (await ItemsAsync(server, "/api/external-parties:list", admin)).ToDictionary(static p => p.GetProperty("code").GetString()!);
        Assert.Equal(["beichen", "huaxin", "jinding", "kaiyuan", "lantu", "yunfan"], parties.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(new HashSet<string?> { "customer", "partner", "supplier" }, parties.Values.Select(static p => p.GetProperty("category").GetString()).ToHashSet());
        Assert.Equal(new HashSet<string?> { "Active", "Disabled" }, parties.Values.Select(static p => p.GetProperty("status").GetString()).ToHashSet());
        Assert.Equal(2, parties["huaxin"].GetProperty("accountCount").GetInt32());
        Assert.Equal("huaxin.zhangtao", parties["huaxin"].GetProperty("masterUserName").GetString());
        Assert.Equal(0, parties["yunfan"].GetProperty("accountCount").GetInt32());

        // 平台一侧：平台人员的会话、凭证与外部主体
        var superadmin = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var platformSessions = await ItemsAsync(server, "/api/sessions:list", superadmin);
        Assert.Superset(new HashSet<string?> { "platform.ops", "platform.support", "platform.audit", "agent.huangwei" }, Strings(platformSessions, "userName"));
        Assert.DoesNotContain(platformSessions, s => s.GetProperty("userName").GetString() == "platform.dev");
        Assert.Contains(await ItemsAsync(server, "/api/api-credentials:list", superadmin), c => c.GetProperty("name").GetString() == "租户巡检脚本");
        Assert.Equal(["channel-south", "legacy-isv"], (await ItemsAsync(server, "/api/external-parties:list", superadmin)).Select(static p => p.GetProperty("code").GetString()).Order(StringComparer.Ordinal));

        // 常用演示账号都能直接用密码登录
        foreach (var guest in _demoGuests)
        {
            await LoginAsync(server, guest, "Demo@123456", "demo");
        }

        foreach (var staff in new[] { "platform.ops", "platform.support", "platform.audit" })
        {
            await LoginAsync(server, staff, "Demo@123456");
        }

        foreach (var tenant in new[] { "sample-tech", "startup", "trial" })
        {
            await LoginAsync(server, "admin", "Demo@123456", tenant);
        }

        // 外部主体的主账号登录后看得到自己的子账号，含停用的
        foreach (var (master, sub, status) in new[] { ("huaxin.zhangtao", "huaxin.liumei", "Active"), ("jinding.wanghai", "jinding.chenxi", "Disabled") })
        {
            var subAccount = Assert.Single(await ItemsAsync(server, "/api/sub-accounts:list", await LoginAsync(server, master, "Demo@123456", "demo")));
            Assert.Equal((sub, status), (subAccount.GetProperty("userName").GetString(), subAccount.GetProperty("status").GetString()));
        }

        // 种子再跑：不重复，也不改已有的
        await server.RunSeedersAsync();
        Assert.Equal(users.Count, (await ItemsAsync(server, "/api/users:list", admin)).Count);
        Assert.Equal(credentials.Count, (await ItemsAsync(server, "/api/api-credentials:list", admin)).Count);
        Assert.Equal(parties.Count, (await ItemsAsync(server, "/api/external-parties:list", admin)).Count);
        var again = await ItemsAsync(server, "/api/sessions:list", admin);
        // 多出来的是常用演示账号与两个主账号刚才的登录
        Assert.Equal(sessions.Count + _demoGuests.Length + 2, again.Count);
        Assert.Equal(2, (await DetailAsync(server, users["wuting"], admin)).GetProperty("security").GetProperty("failedAccessCount").GetInt32());
    }

    [Fact]
    public async Task AccessPages_CoverEveryKindAndState_WithLinkedGrantsAndApprovals_AndSeedOnce()
    {
        await using var server = await StartAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");
        var superadmin = await LoginAsync(server, "superadmin", "SuperAdmin@123");

        // 访问策略：四种动作、启停，已过期与未生效的都不在生效中
        var policies = (await ItemsAsync(server, "/api/policies:list", admin, """{"keyword":"demo.","page":{"index":1,"size":500}}""")).ToDictionary(static p => p.GetProperty("code").GetString()!);
        Assert.Equal(new HashSet<string?> { "LogOnly", "Deny", "Allow", "RateLimit" }, policies.Values.Select(static p => p.GetProperty("action").GetString()).ToHashSet());
        Assert.Equal(new HashSet<string?> { "Active", "Disabled" }, policies.Values.Select(static p => p.GetProperty("status").GetString()).ToHashSet());
        Assert.False(policies["demo.year-end-freeze"].GetProperty("isEffective").GetBoolean());
        Assert.False(policies["demo.holiday-log"].GetProperty("isEffective").GetBoolean());
        Assert.True(policies["demo.block-test-net"].GetProperty("isEffective").GetBoolean());
        var rateLimit = policies["demo.openapi-rate-limit"].GetProperty("rateLimit");
        Assert.Equal((600, "Credential"), (rateLimit.GetProperty("permits").GetInt32(), rateLimit.GetProperty("partitionBy").GetString()));

        // 约束规则：五种类型、四种违规处理、启停与生效窗口
        var constraints = (await ItemsAsync(server, "/api/constraint-rules:list", admin)).Where(static c => c.GetProperty("code").GetString()!.StartsWith("demo.", StringComparison.Ordinal)).ToList();
        Assert.Equal(9, constraints.Count);
        Assert.Equal(new HashSet<string?> { "Ssd", "Dsd", "MutualExclusion", "Cardinality", "Condition" }, Strings(constraints, "type"));
        Assert.Equal(new HashSet<string?> { "Deny", "Warning", "Log", "RequireApproval" }, Strings(constraints, "violationAction"));
        Assert.Equal(new HashSet<string?> { "Active", "Disabled" }, Strings(constraints, "status"));
        Assert.Equal(new HashSet<string?> { "demo.ssd-sales-auditor", "demo.cardinality-finance-audit", "demo.ssd-hr-auditor" }, constraints.Where(static c => !c.GetProperty("isEffective").GetBoolean()).Select(static c => c.GetProperty("code").GetString()).ToHashSet());

        // 字段安全：按角色、成员、部门，六种方式，启停
        var fields = await ItemsAsync(server, "/api/field-security:list", admin);
        Assert.Equal(11, fields.Count);
        Assert.Equal(new HashSet<string?> { "Role", "User", "Department" }, Strings(fields, "targetKind"));
        Assert.Equal(new HashSet<string?> { "None", "Hidden", "FullMask", "PartialMask", "Hash", "Redact" }, Strings(fields, "strategy"));
        Assert.Equal(new HashSet<string?> { "Active", "Disabled" }, Strings(fields, "status"));
        var redacted = Assert.Single(fields, f => f.GetProperty("targetKind").GetString() == "Department" && f.GetProperty("targetName").GetString() == "市场部");
        Assert.Equal(("Redact", "仅人事可见"), (redacted.GetProperty("strategy").GetString(), redacted.GetProperty("replacement").GetString()));

        // 委托：四种状态、角色与单项权限
        var delegations = await ItemsAsync(server, "/api/delegations:list", admin);
        Assert.Equal(9, delegations.Count);
        Assert.Equal(new HashSet<string?> { "Pending", "Active", "Expired", "Revoked" }, Strings(delegations, "status"));
        Assert.Contains(delegations, d => d.GetProperty("roleName").GetString() == "审计员" && d.GetProperty("delegateeName").GetString() == "肖燕 (@xiaoyan)" && d.GetProperty("status").GetString() == "Active");
        Assert.Contains(delegations, d => d.GetProperty("permission").GetString() == "reporting.reports.read" && d.GetProperty("status").GetString() == "Active");

        // 授权申请：四种状态；待审批的都发起了流程，演示租户管理员的待办里能办
        var requests = await ItemsAsync(server, "/api/permission-requests:list", admin);
        Assert.Equal(9, requests.Count);
        Assert.Equal(new HashSet<string?> { "Pending", "Approved", "Rejected", "Withdrawn" }, Strings(requests, "status"));
        var pending = requests.Where(static r => r.GetProperty("status").GetString() == "Pending").ToList();
        Assert.Equal(3, pending.Count);
        Assert.All(pending, r => Assert.NotEqual(JsonValueKind.Null, r.GetProperty("workflowInstanceId").ValueKind));
        var tasks = await ItemsAsync(server, "/api/tasks:list", admin);
        Assert.Superset(pending.Select(static r => r.GetProperty("id").GetString()).ToHashSet(), Strings(tasks, "correlationId"));

        // 通过的申请已生效：郑凯的报表查看是限时直授，带办公网条件；数据范围是自定义的两个部门
        var users = (await ItemsAsync(server, "/api/users:list", admin)).ToDictionary(static u => u.GetProperty("userName").GetString()!, static u => u.GetProperty("id").GetString()!);
        var (_, zhengkai) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/user-grants?userId={users["zhengkai"]}", token: admin));
        var report = Assert.Single(zhengkai.GetProperty("grants").EnumerateArray(), g => g.GetProperty("permission").GetString() == "reporting.reports.read");
        Assert.Equal("Grant", report.GetProperty("action").GetString());
        Assert.NotEqual(JsonValueKind.Null, report.GetProperty("expiresAt").ValueKind);
        var (_, zhaolei) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/user-grants?userId={users["zhaolei"]}", token: admin));
        Assert.Contains(zhaolei.GetProperty("grants").EnumerateArray(), g => g.GetProperty("permission").GetString() == "files.files.create" && g.GetProperty("action").GetString() == "Deny");
        var (_, scope) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/user-data-scopes?userId={users["zhengkai"]}", token: admin));
        Assert.Equal("Custom", scope.GetProperty("dataScope").GetString());
        Assert.Equal(2, scope.GetProperty("departments").GetArrayLength());

        // 平台一侧：策略、约束、字段规则、委托与申请；二次验证规则全平台一份，只收紧
        Assert.Equal(["ops.legacy-isv-block", "ops.tenant-openapi-rate"], (await ItemsAsync(server, "/api/policies:list", superadmin, """{"keyword":"ops.","page":{"index":1,"size":500}}""")).Select(static p => p.GetProperty("code").GetString()).Order(StringComparer.Ordinal));
        Assert.Contains(await ItemsAsync(server, "/api/constraint-rules:list", superadmin), c => c.GetProperty("code").GetString() == "ops.ssd-operator-observer");
        Assert.Equal(4, (await ItemsAsync(server, "/api/field-security:list", superadmin)).Count);
        Assert.Equal(new HashSet<string?> { "Active", "Expired" }, Strings(await ItemsAsync(server, "/api/delegations:list", superadmin), "status"));
        Assert.Equal(new HashSet<string?> { "Rejected", "Withdrawn" }, Strings(await ItemsAsync(server, "/api/permission-requests:list", superadmin), "status"));
        var stepUps = (await ItemsAsync(server, "/api/step-up-rules:list", superadmin)).ToDictionary(static s => s.GetProperty("operationId").GetString()!);
        Assert.Equal(8, stepUps.Count);
        Assert.Equal((120, 300), (stepUps["users.reset-password"].GetProperty("maxAge").GetInt32(), stepUps["users.reset-password"].GetProperty("declaredMaxAge").GetInt32()));
        Assert.DoesNotContain("impersonation.start", stepUps.Keys);

        // 运营删掉一条字段规则与一条委托，种子再跑不补，其余也不重复
        var removedRule = fields[0].GetProperty("id").GetString();
        var removedDelegation = delegations[0].GetProperty("id").GetString();
        var (deletedRule, deletedRuleBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/field-security?ids={removedRule}", token: admin));
        Assert.True(deletedRule.StatusCode == HttpStatusCode.OK, deletedRuleBody.ToString());
        var (deletedDelegation, deletedDelegationBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/delegations?ids={removedDelegation}", token: admin));
        Assert.True(deletedDelegation.StatusCode == HttpStatusCode.OK, deletedDelegationBody.ToString());
        await server.RunSeedersAsync();
        Assert.Equal(fields.Count - 1, (await ItemsAsync(server, "/api/field-security:list", admin)).Count);
        Assert.Equal(delegations.Count - 1, (await ItemsAsync(server, "/api/delegations:list", admin)).Count);
        Assert.Equal(requests.Count, (await ItemsAsync(server, "/api/permission-requests:list", admin)).Count);
        Assert.Equal(policies.Count, (await ItemsAsync(server, "/api/policies:list", admin, """{"keyword":"demo.","page":{"index":1,"size":500}}""")).Count);
        Assert.Equal(constraints.Count, (await ItemsAsync(server, "/api/constraint-rules:list", admin)).Count(static c => c.GetProperty("code").GetString()!.StartsWith("demo.", StringComparison.Ordinal)));
        Assert.Equal(stepUps.Count, (await ItemsAsync(server, "/api/step-up-rules:list", superadmin)).Count);
        Assert.Equal(tasks.Count, (await ItemsAsync(server, "/api/tasks:list", admin)).Count);
    }

    private static Task<BasicAppTestServer> StartAsync(TestDatabase database) => BasicAppTestServer.StartAsync(database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);

    private Task<BasicAppTestServer> StartAsync() => StartAsync(_database);

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<List<JsonElement>> ItemsAsync(BasicAppTestServer server, string path, string token, string body = Page)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, body, token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {json}");
        return [.. json.GetProperty("items").EnumerateArray()];
    }

    private static async Task<JsonElement> DetailAsync(BasicAppTestServer server, JsonElement user, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/users/{user.GetProperty("id").GetString()}:detail", token: token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.ToString());
        return json;
    }

    private static HashSet<string?> Strings(IEnumerable<JsonElement> items, string field) => items.Select(i => i.GetProperty(field).GetString()).ToHashSet();
}
