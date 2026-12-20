// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Seeds;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 演示流程数据
/// </summary>
/// <remarks>
/// 打开演示数据后演示账号登录，流程中心各页都有数据：admin、manager、lead、hr 各有待办、已办、我发起的与抄送我的，实例覆盖运行中、挂起、已通过、已驳回、已撤回、已终止与故障，
/// 定义有多版本与草稿、停用、归档，发起与办理散在最近一个月里、统计有数也有用时，常用意见与审批代理（生效中、未开始、已结束）都在；生效中的代理把待办转给了受托人。种子再跑一遍不重复写；
/// 采购停在总经理审批的那条到时按超时关闭，入职等过 60 秒逐件起采购子流程
/// </remarks>
public sealed class DemoWorkflowSeedTests : IDisposable
{
    private const string Password = "Demo@123456";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task DemoDefinitions_AreSeededOnce_LaunchableByForm_AndAssignedByTheRoster()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")], configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = (await AuthFlowTests.LoginAsync(server, "admin", Password, "demo")).GetProperty("accessToken").GetString()!;
        // 五个演示流程各发布第 1 版；演示版本种子另建用章申请三个版本、归档的加班申请与报销的第 2 版草稿；内置的授权申请流程随演示数据里第一次发起授权申请登记
        var definitions = (await ListAsync(server, "/api/workflow-definitions:list", admin)).Select(static d => $"{d.GetProperty("name").GetString()} v{d.GetProperty("version").GetInt32()} {d.GetProperty("status").GetString()}").ToList();
        Assert.All(WorkflowDemoSeeder.Names, name => Assert.Contains($"{name} v1 Published", definitions));
        Assert.Equal(
            ["demo-expense v1 Published", "demo-expense v2 Draft", "demo-leave v1 Published", "demo-leave-form v1 Published", "demo-onboarding v1 Published", "demo-overtime v1 Archived", "demo-procurement v1 Published", "demo-seal v1 Disabled", "demo-seal v2 Published", "demo-seal v3 Draft", $"{PermissionRequestStore.BusinessCode} v1 Published"],
            definitions.Order(StringComparer.Ordinal));

        // 发起中心：绑定表单的演示流程填演示模板「请假申请单」，主管意见在开始节点隐藏；管理员填好即可发起
        var (_, launches) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/workflow-launches", token: admin));
        var launch = Assert.Single(launches.GetProperty("items").EnumerateArray());
        Assert.Equal(("demo-leave-form", "demo.leave-form"), (launch.GetProperty("name").GetString(), launch.GetProperty("templateCode").GetString()));
        var (_, form) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/workflow-launches:get-form?name=demo-leave-form", token: admin));
        Assert.Equal("Hidden", form.GetProperty("access").GetProperty("fields").GetProperty("managerOpinion").GetString());
        var (launched, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/workflow-launches:start", JsonSerializer.Serialize(new { name = "demo-leave-form", version = 1, data = """{"leaveType":"annual","startDate":"2026-12-21","days":2,"reason":"回家探亲"}""" }), admin));
        Assert.Equal(HttpStatusCode.OK, launched.StatusCode);

        // 受理人照演示名册解析；请假（表单）由管理员自己发起时没有上级，兜底转给管理员
        var driver = await WorkflowDriver.CreateAsync(server, clock, "demo");
        Assert.Equal(["manager"], await driver.FirstAssigneesAsync("demo-expense", "lead", """{"amount":12000}"""));
        Assert.Equal(["manager"], await driver.FirstAssigneesAsync("demo-leave", "lead", """{"days":5}"""));
        Assert.Equal(["admin", "manager"], await driver.FirstAssigneesAsync("demo-procurement", "lead", "{}"));
        Assert.Equal(["hr", "yangqing"], await driver.FirstAssigneesAsync("demo-onboarding", "admin", """{"employeeName":"Newcomer"}"""));
        Assert.Equal(["manager"], await driver.FirstAssigneesAsync("demo-leave-form", "lead", """{"days":2,"reason":"回家探亲"}"""));
        Assert.Equal(["admin"], await driver.FirstAssigneesAsync("demo-leave-form", "admin", """{"days":2,"reason":"回家探亲"}"""));
    }

    [Fact]
    public async Task DemoFlows_RunToTheirConclusions()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")], configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var driver = await WorkflowDriver.CreateAsync(server, clock, "demo");
        static string? Approve(UserTask task) => UserTaskOutcomes.Approved;

        // 四个流程各走一遍同意；采购由子流程带到
        foreach (var (name, starter, variables) in ((string Name, string Starter, string Variables)[])[
            ("demo-expense", "lead", """{"amount":12000}"""),
            ("demo-leave", "lead", """{"days":5}"""),
            ("demo-leave-form", "lead", """{"days":5,"reason":"回家探亲"}"""),
            ("demo-onboarding", "admin", """{"employeeName":"Newcomer"}"""),
        ])
        {
            var id = await driver.StartAsync(name, starter, variables);
            Assert.NotEmpty(await driver.DriveAsync(id, Approve));
            Assert.Equal((name, "approved"), (name, (await driver.InstanceAsync(id)).Outcome));
        }
    }

    [Fact]
    public async Task DemoData_FillsTheWorkflowPages_AndSeedsOnce()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")], configure: builder => builder.Services.AddSingleton<TimeProvider>(clock));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        // 邓辉兼审计员、肖燕开了双因素，两人的待办从引擎侧看
        foreach (var user in (string[])["admin", "manager", "lead", "hr"])
        {
            tokens[user] = (await AuthFlowTests.LoginAsync(server, user, Password, "demo")).GetProperty("accessToken").GetString()!;
        }

        // 待办：四个演示账号各有几条；邓辉的代理生效中，报销待办转给了肖燕
        // 管理员另有访问控制演示种子发起的三条待审批授权申请
        var adminTodo = await ListAsync(server, "/api/tasks:list", tokens["admin"]);
        Assert.Equal(3, adminTodo.Count - DemoFlows(adminTodo).Count);
        Assert.Equal(["BX-0002", "BX-0011", "BX-0012", "CG-0004", "CG-0005", "QJ-0004", "QJD-0004"], Keys(DemoFlows(adminTodo)));
        Assert.Equal(["BX-0003", "CG-0002", "CG-0004", "QJ-0003"], Keys(await ListAsync(server, "/api/tasks:list", tokens["manager"])));
        Assert.Equal(["BX-0010", "RZ-0002", "RZ-0003"], Keys(await ListAsync(server, "/api/tasks:list", tokens["lead"])));
        Assert.Equal(["QJ-0002", "QJD-0002", "RZ-0001", "YZ-0002"], Keys(await ListAsync(server, "/api/tasks:list", tokens["hr"])));
        await EventuallyAsync(async () => (await PendingKeysAsync(server, "xiaoyan")).SequenceEqual(["BX-0006"]));
        var denghui = await SettingsTestHost.InvokeAsync(server, "demo", async ctx =>
        {
            var id = (await ctx.Services.GetRequiredService<IUserDirectory>().SearchActiveInSideAsync("demo", "denghui", 1, ctx.CancellationToken)).Single().Id;
            var pending = (await ctx.Services.GetRequiredService<IWorkflowTaskService>().QueryAsync(new UserTaskQuery { AssigneeId = WorkflowIds.ToEngineUser(id), Take = UserTaskQuery.MaxTake }, ctx.CancellationToken)).ValueOrThrow().Items;
            var now = clock.GetUtcNow();
            var delegations = await ctx.Services.GetRequiredService<WorkflowDelegations>().ListAsync("demo", id, ctx.CancellationToken);
            return (Pending: pending.Count, Active: delegations.Count(d => d.StartsAt <= now && d.EndsAt > now));
        });
        Assert.Equal((0, 1), denghui);

        // 已办：同意、驳回、转办、加签与撤销都在
        Assert.Equal(["BX-0004", "BX-0014", "CG-0001", "CG-0002", "CG-0005", "QJ-0001", "QJ-0005", "YZ-0001", "YZ-0003"], Keys(await ListAsync(server, "/api/approvals:list-done", tokens["admin"])));
        var managerDone = await ListAsync(server, "/api/approvals:list-done", tokens["manager"]);
        Assert.Equal(["BX-0001", "BX-0002", "BX-0010", "CG-0001", "CG-0003", "CG-0004", "CG-0005", "QJ-0001", "QJ-0002", "QJD-0002", "YZ-0002"], Keys(managerDone));
        Assert.Equal(["AddedAssignees", "Completed", "Revoked", "Transferred"], managerDone.Select(static r => r.GetProperty("action").GetString()!).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["CG-0001", "RZ-0004"], Keys(await ListAsync(server, "/api/approvals:list-done", tokens["lead"])));
        Assert.Equal(["RZ-0002", "RZ-0004", "YZ-0003"], Keys(await ListAsync(server, "/api/approvals:list-done", tokens["hr"])));

        // 我发起的
        Assert.Equal(["RZ-0003"], Keys(await ListAsync(server, "/api/approvals:list-started", tokens["admin"])));
        Assert.Equal(["BX-0012", "QJD-0004", "RZ-0001", "YZ-0003"], Keys(await ListAsync(server, "/api/approvals:list-started", tokens["manager"])));
        Assert.Equal(["BX-0001", "BX-0002", "CG-0002", "QJ-0001", "QJD-0002", "RZ-0002", "YZ-0002"], Keys(await ListAsync(server, "/api/approvals:list-started", tokens["lead"])));
        Assert.Equal(["BX-0013", "QJ-0005"], Keys(await ListAsync(server, "/api/approvals:list-started", tokens["hr"])));

        // 抄送我的：请假抄送人事专员，入职与用章抄送发起人（待办发出后异步写）
        await EventuallyAsync(async () => Keys(await ListAsync(server, "/api/approvals:list-cc", tokens["hr"])).SequenceEqual(["QJ-0001", "QJ-0002", "QJ-0003", "QJ-0004", "QJ-0005", "QJ-0006"]));
        await EventuallyAsync(async () => Keys(await ListAsync(server, "/api/approvals:list-cc", tokens["admin"])).SequenceEqual(["RZ-0003"]));
        await EventuallyAsync(async () => Keys(await ListAsync(server, "/api/approvals:list-cc", tokens["manager"])).SequenceEqual(["RZ-0001", "YZ-0003"]));
        await EventuallyAsync(async () => Keys(await ListAsync(server, "/api/approvals:list-cc", tokens["lead"])).SequenceEqual(["RZ-0002", "YZ-0002"]));

        // 实例：各种状态都有（授权申请的三条另算）
        var instances = DemoFlows(await ListAsync(server, "/api/workflow-instances:list", tokens["admin"]));
        Assert.Equal(40, instances.Count);
        Assert.Equal(["BX-0002", "BX-0003", "BX-0005", "BX-0006", "BX-0007", "BX-0010", "BX-0011", "BX-0012", "CG-0002", "CG-0004", "CG-0005", "QJ-0002", "QJ-0003", "QJ-0004", "QJD-0002", "QJD-0004", "RZ-0001", "RZ-0002", "RZ-0003", "RZ-0004", "YZ-0002"], Keys(instances, "Running"));
        Assert.Equal(["YZ-0004"], Keys(instances, "Suspended"));
        Assert.Equal(["BX-0001", "BX-0008", "BX-0013", "BX-0014", "CG-0001", "JB-0001", "QJ-0001", "QJ-0005", "QJD-0001", "YZ-0003"], Keys(instances, "Completed", "approved"));
        Assert.Equal(["BX-0004", "CG-0003", "JB-0002", "QJD-0003"], Keys(instances, "Completed", "rejected"));
        Assert.Equal(["BX-0009"], Keys(instances, "Canceled"));
        Assert.Equal(["CG-0006", "QJ-0006"], Keys(instances, "Terminated"));
        Assert.Equal(["YZ-0001"], Keys(instances, "Faulted"));

        // 发起散在最近一个月里，办理接在各自的发起之后，定义的发布早于所有实例
        var started = instances.Select(static i => i.GetProperty("createdAt").GetDateTimeOffset()).ToList();
        var now = clock.GetUtcNow();
        Assert.All(started, at => Assert.InRange(at, now.AddDays(-30), now));
        Assert.True(started.Max() - started.Min() > TimeSpan.FromDays(20));
        Assert.All(instances.Where(static i => i.TryGetProperty("endedAt", out var ended) && ended.ValueKind == JsonValueKind.String), static i => Assert.True(i.GetProperty("endedAt").GetDateTimeOffset() > i.GetProperty("createdAt").GetDateTimeOffset()));

        // 填表发起的请假带表单数据，直属上级填了主管意见
        var leaveForm = instances.Single(static i => i.GetProperty("correlationId").GetString() == "QJD-0001").GetProperty("id").GetString();
        var (_, form) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/approvals/{leaveForm}:get-form", token: tokens["admin"]));
        var data = JsonElement.Parse(form.GetProperty("form").GetProperty("data").GetString()!);
        Assert.Equal(("annual", "同意，交接安排清楚。"), (data.GetProperty("leaveType").GetString(), data.GetProperty("managerOpinion").GetString()));

        // 定义：多版本，草稿、发布、停用与归档都有
        var definitions = await ListAsync(server, "/api/workflow-definitions:list", tokens["admin"]);
        Assert.Equal(
            ["demo-expense v1 Published", "demo-expense v2 Draft", "demo-leave v1 Published", "demo-leave-form v1 Published", "demo-onboarding v1 Published", "demo-overtime v1 Archived", "demo-procurement v1 Published", "demo-seal v1 Disabled", "demo-seal v2 Published", "demo-seal v3 Draft", $"{PermissionRequestStore.BusinessCode} v1 Published"],
            definitions.Select(static d => $"{d.GetProperty("name").GetString()} v{d.GetProperty("version").GetInt32()} {d.GetProperty("status").GetString()}").Order(StringComparer.Ordinal));

        // 统计：发起、完成、进行中、撤回与终止、故障与办理次数；发起与进行中含三条待审批的授权申请
        var range = $"from={Uri.EscapeDataString(clock.GetUtcNow().AddDays(-30).ToString("O"))}&to={Uri.EscapeDataString(clock.GetUtcNow().AddDays(1).ToString("O"))}";
        var (statistics, report) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/workflow-instances:statistics?{range}", token: tokens["admin"]));
        Assert.Equal(HttpStatusCode.OK, statistics.StatusCode);
        var summary = report.GetProperty("summary");
        Assert.Equal((43L, 14L, 25L, 3L, 1L), (summary.GetProperty("started").GetInt64(), summary.GetProperty("completed").GetInt64(), summary.GetProperty("running").GetInt64(), summary.GetProperty("canceled").GetInt64(), summary.GetProperty("faulted").GetInt64()));
        Assert.True(summary.GetProperty("handled").GetInt32() > 0);
        Assert.NotEmpty(report.GetProperty("approvers").EnumerateArray());
        Assert.True(summary.GetProperty("averageSeconds").GetInt64() > 3600);
        Assert.All(report.GetProperty("nodes").EnumerateArray(), static n => Assert.True(n.GetProperty("averageSeconds").GetInt64() > 0));

        // 常用意见与审批代理
        Assert.Equal(4, (await GetItemsAsync(server, "/api/my-workflow-opinions", tokens["admin"])).Count);
        Assert.Equal(3, (await GetItemsAsync(server, "/api/my-workflow-opinions", tokens["lead"])).Count);
        Assert.Equal(["Ended", "Pending"], Statuses(await GetItemsAsync(server, "/api/my-workflow-delegations", tokens["admin"])));
        Assert.Equal(["Ended"], Statuses(await GetItemsAsync(server, "/api/my-workflow-delegations", tokens["manager"])));
        Assert.Equal(["Pending"], Statuses(await GetItemsAsync(server, "/api/my-workflow-delegations", tokens["hr"])));

        // 再跑一遍种子：实例、定义、意见与代理都不重复
        await server.RunSeedersAsync();
        Assert.Equal(40, DemoFlows(await ListAsync(server, "/api/workflow-instances:list", tokens["admin"])).Count);
        Assert.Equal(definitions.Count, (await ListAsync(server, "/api/workflow-definitions:list", tokens["admin"])).Count);
        Assert.Equal(4, (await GetItemsAsync(server, "/api/my-workflow-opinions", tokens["admin"])).Count);
        Assert.Equal(2, (await GetItemsAsync(server, "/api/my-workflow-delegations", tokens["admin"])).Count);

        // 到时：采购停在总经理审批的那条按超时关闭，入职等过 60 秒逐件起采购子流程
        clock.Set(clock.GetUtcNow().AddMinutes(3));
        await server.Services.GetRequiredService<DueBookmarkPoller>().PollOnceAsync(100, CancellationToken.None);
        var after = await ListAsync(server, "/api/workflow-instances:list", tokens["admin"]);
        var timedOut = after.Single(static i => i.GetProperty("correlationId").GetString() == "CG-0005");
        Assert.Equal(("Completed", "timeout"), (timedOut.GetProperty("status").GetString(), timedOut.GetProperty("outcome").GetString()));
        // 子流程带着父实例的业务键
        var onboarding = after.Single(static i => i.GetProperty("correlationId").GetString() == "RZ-0004" && Parent(i) is null).GetProperty("id").GetString();
        var children = after.Where(i => Parent(i) == onboarding).ToList();
        Assert.Equal(3, children.Count);
        Assert.All(children, static c => Assert.Equal(("demo-procurement", "Running"), (c.GetProperty("definitionName").GetString(), c.GetProperty("status").GetString())));
    }

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string path, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, """{"page":{"index":1,"size":200}}""", token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return json.GetProperty("items").EnumerateArray().ToList();
    }

    private static async Task<List<JsonElement>> GetItemsAsync(BasicAppTestServer server, string path, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, path, token: token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return json.GetProperty("items").EnumerateArray().ToList();
    }

    private static Task<List<string>> PendingKeysAsync(BasicAppTestServer server, string userName)
        => SettingsTestHost.InvokeAsync(server, "demo", async ctx =>
        {
            var id = (await ctx.Services.GetRequiredService<IUserDirectory>().SearchActiveInSideAsync("demo", userName, 1, ctx.CancellationToken)).Single().Id;
            var pending = (await ctx.Services.GetRequiredService<IWorkflowTaskService>().QueryAsync(new UserTaskQuery { AssigneeId = WorkflowIds.ToEngineUser(id), Take = UserTaskQuery.MaxTake }, ctx.CancellationToken)).ValueOrThrow().Items;
            return pending.Select(static t => t.CorrelationId!).Distinct().Order(StringComparer.Ordinal).ToList();
        });

    private static List<JsonElement> DemoFlows(List<JsonElement> items)
        => [.. items.Where(static i => i.GetProperty("definitionName").GetString() != PermissionRequestStore.BusinessCode)];

    private static List<string> Keys(List<JsonElement> items, string? status = null, string? outcome = null)
        => items
            .Where(i => status is null || i.GetProperty("status").GetString() == status)
            .Where(i => outcome is null || i.GetProperty("outcome").GetString() == outcome)
            .Select(static i => i.GetProperty("correlationId").GetString()!)
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();

    private static string? Parent(JsonElement instance)
        => instance.TryGetProperty("parentInstanceId", out var parent) && parent.ValueKind == JsonValueKind.String ? parent.GetString() : null;

    private static List<string> Statuses(List<JsonElement> delegations)
        => delegations.Select(static d => d.GetProperty("status").GetString()!).Distinct().Order(StringComparer.Ordinal).ToList();

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("The condition was not met in time.");
    }
}
