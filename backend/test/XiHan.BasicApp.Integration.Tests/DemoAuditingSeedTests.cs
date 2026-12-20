// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Auditing.Domain.Entities;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Auditing;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Identity.Domain.Entities;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Auditing.Database.Trail;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证演示日志种子
/// </summary>
/// <remarks>
/// 打开演示数据后平台与演示租户两侧的十个日志页都有数据、各结果都出现；同一个 trace-id 串起访问、操作、数据变更、出站与异常；
/// 每个账号最后一次成功登录与账号上记的时间、地址一致，从没登录过的没有成功登录；锁定与停用账号的失败登录；种子重跑不加行
/// </remarks>
public sealed class DemoAuditingSeedTests : IDisposable
{
    private const string SeederName = "auditing.demo-logs";
    private const string Prefix = "de30";

    private static readonly string[] _lists = ["access-logs", "exception-logs", "login-logs", "operation-logs", "diff-logs", "permission-change-logs", "condition-hits", "open-api-logs", "outbound-call-logs"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task DemoLogs_FillEveryPage_LinkByTrace_MatchLastLogins_AndAreWrittenOnce()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        var names = (await server.Services.GetRequiredService<SeedRunner>().DescribeAsync(CancellationToken.None)).Select(static s => s.Name).ToList();
        Assert.Contains(SeederName, names);
        await server.RunSeedersAsync([.. names.Where(static n => n != SeederName)]);
        var watch = Stopwatch.StartNew();
        await server.RunSeedersAsync([SeederName]);
        watch.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine($"demo audit logs seeded in {watch.ElapsedMilliseconds} ms");

        // 账号上记的最后登录在登录之前取（测试自己的登录会改它）
        var seeded = await SeededAsync(server);
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join(", ", seeded.Counts.Select(static c => $"{c.Key}={c.Value}")));
        AssertLastLogins(seeded);

        // 开了双因素的人，登录都带着第二步：日志与账号上的双因素对得上
        foreach (var userName in DemoRoster.TwoFactorEnabledDaysAgo.Keys)
        {
            var user = seeded.Users.Single(u => u.HomeTenantId == DemoRoster.TenantId && u.UserName == userName);
            Assert.Contains(user.Id, seeded.TwoFactor);
            Assert.True(seeded.Logins.All(l => l.UserId != user.Id) || seeded.Challenged.Contains(user.Id), $"{userName} signed in without a second step");
        }

        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var demo = await LoginAsync(server, DemoRoster.AdminUserName, DemoRoster.Password, DemoRoster.TenantId);

        // 两侧的十个日志页都有数据
        foreach (var token in new[] { platform, demo })
        {
            foreach (var list in _lists)
            {
                var total = await TotalAsync(server, token, list);
                TestContext.Current.TestOutputHelper?.WriteLine($"{(token == platform ? "platform" : "demo")} {list}: {total}");
                Assert.True(total > 0, $"{list} is empty");
            }

            var (mine, mineBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/my-login-logs?page=1&pageSize=50", token: token));
            Assert.Equal(HttpStatusCode.OK, mine.StatusCode);
            Assert.True(mineBody.GetProperty("total").GetInt64() > 0);
        }

        // 各结果、状态与级别都有
        await AssertCoversAsync(server, demo, "access-logs", "result", "Success", "Forbidden", "NotFound", "Failed", "ServerError");
        await AssertCoversAsync(server, platform, "access-logs", "result", "Success", "Unauthorized", "Forbidden", "Failed", "ServerError");
        await AssertCoversAsync(server, demo, "login-logs", "event", "Login", "Logout", "Refresh", "SwitchTenant", "ImpersonationStart", "ImpersonationStop", "TwoFactorChallenge", "TwoFactorEnable", "TwoFactorDisable", "TwoFactorReset", "RecoveryCodesGenerate", "ChangePassword", "StepUp", "RoleActivation");
        await AssertCoversAsync(server, platform, "login-logs", "event", "Login", "SwitchTenant");
        await AssertCoversAsync(server, demo, "login-logs", "errorCode", "IDENTITY_DENIED_001", "IDENTITY_DENIED_003", "IDENTITY_DENIED_004", "IDENTITY_DENIED_005", "IDENTITY_DENIED_009", "IDENTITY_DENIED_018");
        await AssertCoversAsync(server, platform, "login-logs", "errorCode", "IDENTITY_DENIED_003", "IDENTITY_DENIED_005", "IDENTITY_DENIED_018", "IDENTITY_DENIED_019", "IDENTITY_VALIDATION_007", "IDENTITY_UNAVAILABLE_001");
        foreach (var token in new[] { platform, demo })
        {
            await AssertCoversAsync(server, token, "login-logs", "succeeded", "true", "false");
            await AssertCoversAsync(server, token, "operation-logs", "succeeded", "true", "false");
            await AssertCoversAsync(server, token, "outbound-call-logs", "succeeded", "true", "false");
            await AssertCoversAsync(server, token, "open-api-logs", "succeeded", "false");
            await AssertCoversAsync(server, token, "condition-hits", "action", "LogOnly", "Deny");
            await AssertCoversAsync(server, token, "condition-hits", "isBlocked", "true", "false");
            await AssertCoversAsync(server, token, "diff-logs", "kind", "Update");
        }

        await AssertCoversAsync(server, demo, "open-api-logs", "succeeded", "true");
        await AssertCoversAsync(server, demo, "open-api-logs", "signatureValid", "true", "false");
        await AssertCoversAsync(server, demo, "open-api-logs", "clientId", DemoRoster.ErpAppKey, DemoRoster.BiAppKey, DemoRoster.PortalAppKey, DemoRoster.LegacyAppKey);
        // 调用日志记着身份种子写的凭证：名称与持有人对得上凭证页
        foreach (var (appKey, appName, owner) in new[] { (DemoRoster.ErpAppKey, "ERP 集成", "xiaoyan"), (DemoRoster.BiAppKey, "BI 报表同步", "sunhao"), (DemoRoster.PortalAppKey, "客户门户", "tangmin"), (DemoRoster.LegacyAppKey, "旧版 OA 对接", "jiangbo") })
        {
            Assert.All(await ItemsAsync(server, demo, "open-api-logs", ("clientId", "eq", appKey)), l => Assert.Equal((appName, owner), (l.GetProperty("appName").GetString(), l.GetProperty("userName").GetString())));
        }
        await AssertCoversAsync(server, demo, "diff-logs", "kind", "Insert");
        await AssertCoversAsync(server, demo, "condition-hits", "source", "AccessPolicy", "PermissionCondition");
        await AssertCoversAsync(server, demo, "condition-hits", "phase", "AfterAuthentication", "Login", "Authorization");
        await AssertCoversAsync(server, demo, "condition-hits", "policyCode", "demo.off-hours", "reporting.reports.read");
        await AssertCoversAsync(server, platform, "condition-hits", "phase", "BeforeAuthentication");
        await AssertCoversAsync(server, platform, "condition-hits", "policyCode", "preset.block-scripts", "login-auto-ban");
        await AssertCoversAsync(server, demo, "permission-change-logs", "changeType", "RoleGrant", "RoleRevoke", "RoleAssign", "RoleUnassign", "RoleInheritance", "RoleDataScope", "RoleAssignmentWindow", "RoleDelete", "UserGrant", "UserRevoke", "UserDeny", "Delegation", "ConditionChange", "FieldSecurity");
        await AssertCoversAsync(server, platform, "permission-change-logs", "changeType", "TenantEdition", "RoleAssign");
        await AssertCoversAsync(server, demo, "outbound-call-logs", "client", "openplatform.webhooks", "xihan.ai.openai");
        await AssertCoversAsync(server, platform, "outbound-call-logs", "client", "XiHan.BasicApp.Maintenance.HttpCall");
        foreach (var status in new[] { "200", "202", "401", "404", "410", "429", "500", "502" })
        {
            await AssertCoversAsync(server, demo, "outbound-call-logs", "statusCode", status);
        }

        var outbound = await ItemsAsync(server, demo, "outbound-call-logs");
        Assert.Contains(outbound, static o => o.GetProperty("statusCode").ValueKind == JsonValueKind.Null && o.GetProperty("error").GetString()!.StartsWith("TaskCanceledException", StringComparison.Ordinal));
        Assert.All(outbound, static o => Assert.EndsWith("example.com", o.GetProperty("host").GetString()!, StringComparison.Ordinal));
        var exceptions = await ItemsAsync(server, demo, "exception-logs");
        Assert.True(exceptions.Select(static e => e.GetProperty("exceptionType").GetString()).Distinct(StringComparer.Ordinal).Count() >= 8);
        Assert.True((await ItemsAsync(server, platform, "exception-logs")).Count >= 3);

        // 同一个 trace-id 串起几类日志：锁定账号（访问 + 操作 + 数据变更）、AI 回复失败（访问 + 出站 + 异常）、权限条件拦截（访问 + 条件命中）
        var locked = (await ItemsAsync(server, demo, "diff-logs", ("operationId", "eq", "users.lock"))).First();
        await AssertTraceAsync(server, demo, locked.GetProperty("traceId").GetString()!, "Access", "Operation", "Diff");
        var json = exceptions.First(static e => e.GetProperty("exceptionType").GetString() == "System.Text.Json.JsonException");
        await AssertTraceAsync(server, demo, json.GetProperty("traceId").GetString()!, "Access", "Exception", "Outbound");
        var condition = (await ItemsAsync(server, demo, "condition-hits", ("source", "eq", "PermissionCondition"))).First();
        await AssertTraceAsync(server, demo, condition.GetProperty("traceId").GetString()!, "Access", "ConditionHit");
        var reset = (await ItemsAsync(server, demo, "login-logs", ("event", "eq", "ImpersonationStart"))).First();
        await AssertTraceAsync(server, demo, reset.GetProperty("traceId").GetString()!, "Access", "Operation", "Login");

        // 周杰连输四次密码后被锁，林雪停用后登录被拒
        var zhoujie = (await ItemsAsync(server, demo, "login-logs", ("userName", "eq", "zhoujie"), ("succeeded", "eq", "false"))).Select(static l => l.GetProperty("errorCode").GetString()).Reverse().ToList();
        Assert.Equal(["IDENTITY_DENIED_003", "IDENTITY_DENIED_003", "IDENTITY_DENIED_003", "IDENTITY_DENIED_003", "IDENTITY_DENIED_004"], zhoujie.Take(5));
        var linxue = await ItemsAsync(server, demo, "login-logs", ("userName", "eq", "linxue"), ("errorCode", "eq", "IDENTITY_DENIED_018"));
        Assert.NotEmpty(linxue);
        Assert.All(linxue, static l => Assert.Contains("停用", l.GetProperty("errorMessage").GetString(), StringComparison.Ordinal));

        // 种子再跑不加行
        await server.RunSeedersAsync([SeederName]);
        Assert.Equal(seeded.Counts, (await SeededAsync(server)).Counts);
    }

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static string Body(params (string Field, string Operator, string Value)[] filters)
        => JsonSerializer.Serialize(new { page = new { index = 1, size = 500 }, filters = filters.Select(static f => new { field = f.Field, @operator = f.Operator, value = f.Value }) });

    private static async Task<long> TotalAsync(BasicAppTestServer server, string token, string list, params (string Field, string Operator, string Value)[] filters)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/{list}:list", Body(filters), token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{list}: {response.StatusCode} {body}");
        return body.GetProperty("total").GetInt64();
    }

    private static async Task<List<JsonElement>> ItemsAsync(BasicAppTestServer server, string token, string list, params (string Field, string Operator, string Value)[] filters)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/{list}:list", Body(filters), token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{list}: {response.StatusCode} {body}");
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static async Task AssertCoversAsync(BasicAppTestServer server, string token, string list, string field, params string[] values)
    {
        foreach (var value in values)
        {
            Assert.True(await TotalAsync(server, token, list, (field, "eq", value)) > 0, $"{list}: no {field} = {value}");
        }
    }

    private static async Task AssertTraceAsync(BasicAppTestServer server, string token, string traceId, params string[] types)
    {
        Assert.StartsWith(Prefix, traceId, StringComparison.Ordinal);
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/traces:timeline?dimension=TraceId&value={traceId}", token: token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var found = body.GetProperty("items").EnumerateArray().Select(static i => i.GetProperty("logType").GetString()!).ToHashSet(StringComparer.Ordinal);
        Assert.All(types, t => Assert.Contains(t, found));
    }

    // 最后一次成功登录 = 账号上记的时间与地址；没登录过的没有成功登录。只看写了日志的平台与启用中的租户，超管的登录留给测试自己
    private static void AssertLastLogins(Seeded seeded)
    {
        var sides = DemoRoster.OtherTenants.Where(static t => t.State == DemoTenantState.Active).Select(static t => t.TenantId).Append(DemoRoster.TenantId).Append(TenantIds.Platform).ToHashSet(StringComparer.Ordinal);
        var floor = DateTime.UtcNow.AddDays(-179);
        var checkedUsers = 0;
        foreach (var user in seeded.Users.Where(u => sides.Contains(u.HomeTenantId) && u.UserName != "superadmin"))
        {
            var latest = seeded.Logins.Where(l => l.UserId == user.Id).MaxBy(static l => l.OccurredAt);
            if (user.LastLoginAt is not { } last)
            {
                Assert.True(latest is null, $"{user.HomeTenantId}/{user.UserName} never signed in but has a successful login");
                continue;
            }

            if (last.UtcDateTime < floor)
            {
                continue;
            }

            Assert.True(latest is not null, $"{user.HomeTenantId}/{user.UserName} has no successful login");
            Assert.True(Math.Abs((latest.OccurredAt - last.UtcDateTime).TotalSeconds) < 1, $"{user.HomeTenantId}/{user.UserName}: {latest.OccurredAt:O} != {last:O}");
            Assert.Equal(user.LastLoginIp, latest.ClientIp);
            Assert.Equal(user.HomeTenantId, latest.TenantId);
            checkedUsers++;
        }

        Assert.True(checkedUsers >= DemoRoster.People.Count(static p => p.LastLoginDaysAgo is not null));
    }

    private static Task<Seeded> SeededAsync(BasicAppTestServer server) => StoreScope.ReadAsync(server.Services.GetRequiredService<IServiceScopeFactory>(), async (services, ct) =>
    {
        var db = services.GetRequiredService<SqlSugarUnitOfWork>();
        var counts = new SortedDictionary<string, int>(StringComparer.Ordinal)
        {
            ["access"] = await db.ConnectionFor(typeof(SysAccessLog)).Queryable<SysAccessLog>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["exception"] = await db.ConnectionFor(typeof(SysExceptionLog)).Queryable<SysExceptionLog>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["login"] = await db.ConnectionFor(typeof(SysLoginLog)).Queryable<SysLoginLog>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["diff"] = await db.ConnectionFor(typeof(SysDiffLog)).Queryable<SysDiffLog>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["permission-change"] = await db.ConnectionFor(typeof(SysPermissionChangeLog)).Queryable<SysPermissionChangeLog>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["condition-hit"] = await db.ConnectionFor(typeof(SysConditionHit)).Queryable<SysConditionHit>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["open-api"] = await db.ConnectionFor(typeof(SysOpenApiLog)).Queryable<SysOpenApiLog>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["outbound"] = await db.ConnectionFor(typeof(SysOutboundCallLog)).Queryable<SysOutboundCallLog>().Where(e => e.TraceId.StartsWith(Prefix)).SplitTable().CountAsync(ct),
            ["operation"] = await db.ConnectionFor(typeof(AuditRecord)).Queryable<AuditRecord>().Where(r => r.TraceId!.StartsWith(Prefix)).CountAsync(ct),
        };
        var logins = await db.ConnectionFor(typeof(SysLoginLog)).Queryable<SysLoginLog>()
            .Where(e => e.TraceId.StartsWith(Prefix) && e.Event == LoginEvent.Login && e.Succeeded).SplitTable().ToListAsync(ct);
        var challenges = await db.ConnectionFor(typeof(SysLoginLog)).Queryable<SysLoginLog>()
            .Where(e => e.TraceId.StartsWith(Prefix) && e.Event == LoginEvent.TwoFactorChallenge).SplitTable().ToListAsync(ct);
        var users = await services.GetRequiredService<IRepository<SysUser, Guid>>().ListAsync(EntityQuery.All<SysUser>(), ct);
        var securities = await services.GetRequiredService<IRepository<SysUserSecurity, Guid>>().ListAsync(EntityQuery.All<SysUserSecurity>(), ct);
        return new Seeded(counts, logins, [.. challenges.Select(static e => e.UserId).OfType<Guid>()], [.. securities.Where(static s => s.TwoFactorEnabled).Select(static s => s.UserId)], [.. users]);
    }, CancellationToken.None);

    private sealed record Seeded(SortedDictionary<string, int> Counts, List<SysLoginLog> Logins, HashSet<Guid> Challenged, HashSet<Guid> TwoFactor, List<SysUser> Users);
}
