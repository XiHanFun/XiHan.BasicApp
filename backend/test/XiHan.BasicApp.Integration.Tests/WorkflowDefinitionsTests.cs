// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Workflow.Seeds;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 工作流的定义、实例与选人（N3 第三批之三）
/// </summary>
/// <remarks>
/// 定义的生命周期（建草稿、改、发布、新版本、停用、归档、删草稿）与发布前的业务校验；复制、导出与导入；平台与租户两个分区互不可见；实例的发起、详情（节点历史与等待）
/// 与控制；选人目录；组织类受理人在演示数据上的解析；四个演示流程只首写；模块开关
/// </remarks>
public sealed class WorkflowDefinitionsTests : IDisposable
{
    private const string Approval = """
        {
          "id": "x", "name": "NAME", "displayName": "Approval", "category": "Tests",
          "variables": [{ "name": "amount", "required": false, "defaultValue": 7 }],
          "nodes": [
            { "id": "start", "activityType": "Start" },
            { "id": "approve", "activityType": "UserTask", "properties": { "AssigneeRules": [{ "type": "User", "values": ["ASSIGNEE"] }], "Title": "Approve {{ amount }}" } },
            { "id": "approved", "activityType": "End", "properties": { "Outcome": "approved" } },
            { "id": "rejected", "activityType": "End", "properties": { "Outcome": "OUTCOME" } }
          ],
          "transitions": [
            { "id": "t1", "sourceNodeId": "start", "targetNodeId": "approve" },
            { "id": "t2", "sourceNodeId": "approve", "targetNodeId": "approved", "condition": "outcome == 'approved'" },
            { "id": "t3", "sourceNodeId": "approve", "targetNodeId": "rejected", "isDefault": true }
          ]
        }
        """;

    /// <summary>
    /// 导出文件里不该出现的字段：由目标一侧的目录分配
    /// </summary>
    private static readonly string[] _systemFields = ["id", "version", "status", "tenantId", "createdAt", "publishedAt"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Definitions_Lifecycle_BusinessGuard_AndPartitions()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddWorkflowBusiness<TestBusiness>());
        await using var running = server;

        // 建草稿：文档不合法即框架的 WORKFLOW_VALIDATION_001
        Assert.Equal("WORKFLOW_VALIDATION_001", (await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = "[1]" }), platform)).Body.GetProperty("code").GetString());
        var (created, draft) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = Doc("tests-approval", "someone", "rejected") }), platform);
        Assert.Equal(HttpStatusCode.Created, created);
        Assert.Equal(("tests-approval", 1, "Draft", "Tests"), (draft.GetProperty("name").GetString(), draft.GetProperty("version").GetInt32(), draft.GetProperty("status").GetString(), draft.GetProperty("category").GetString()));
        var id = draft.GetProperty("id").GetString()!;

        // 改草稿：显示名改了，名字沿用已存的
        var renamed = Doc("other-name", "someone", "rejected").Replace("\"Approval\"", "\"Renamed\"", StringComparison.Ordinal);
        var (updated, updatedBody) = await SendAsync(server, HttpMethod.Put, $"/api/workflow-definitions/{id}", Json(new { document = renamed }), platform);
        Assert.Equal(HttpStatusCode.OK, updated);
        Assert.Equal(("tests-approval", "Renamed"), (updatedBody.GetProperty("name").GetString(), updatedBody.GetProperty("displayName").GetString()));

        // 发布：结构不合法时问题列在 details.errors
        var (_, broken) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = Doc("tests-broken", "someone", "rejected").Replace("\"targetNodeId\": \"approve\"", "\"targetNodeId\": \"nowhere\"", StringComparison.Ordinal) }), platform);
        var (invalid, invalidBody) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{broken.GetProperty("id").GetString()}:publish", "{}", platform);
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_001"), (invalid, invalidBody.GetProperty("code").GetString()));
        var (published, publishedBody) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{id}:publish", "{}", platform);
        Assert.Equal((HttpStatusCode.OK, "Published"), (published, publishedBody.GetProperty("status").GetString()));
        Assert.Equal("WORKFLOW_CONFLICT_002", (await SendAsync(server, HttpMethod.Put, $"/api/workflow-definitions/{id}", Json(new { document = renamed }), platform)).Body.GetProperty("code").GetString());

        // 审批业务：名字等于业务码的定义，结论不在业务允许的范围里、有终止节点都不能发布
        var (_, business) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = Doc(TestBusiness.Code, "someone", "maybe") }), platform);
        Assert.Equal(TestBusiness.NameKey, business.GetProperty("businessNameKey").GetString());
        Assert.Equal("WORKFLOW_VALIDATION_101", (await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{business.GetProperty("id").GetString()}:publish", "{}", platform)).Body.GetProperty("code").GetString());
        var terminate = Doc(TestBusiness.Code, "someone", "rejected").Replace("\"activityType\": \"End\", \"properties\": { \"Outcome\": \"rejected\" }", "\"activityType\": \"Terminate\"", StringComparison.Ordinal);
        var (_, terminating) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = terminate }), platform);
        Assert.Equal("WORKFLOW_VALIDATION_102", (await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{terminating.GetProperty("id").GetString()}:publish", "{}", platform)).Body.GetProperty("code").GetString());
        var types = (await SendAsync(server, HttpMethod.Get, "/api/workflow-definitions:business-types", null, platform)).Body.GetProperty("items");
        // 各包登记的审批业务按业务码排：Access 的授权申请与测试的业务
        Assert.Equal(["permission-request", TestBusiness.Code], types.EnumerateArray().Select(static t => t.GetProperty("code").GetString()).ToList());
        var type = types.EnumerateArray().Single(static t => t.GetProperty("code").GetString() == TestBusiness.Code);
        Assert.Equal((TestBusiness.Code, "tests/form/index"), (type.GetProperty("code").GetString(), type.GetProperty("formComponent").GetString()));
        var activities = (await SendAsync(server, HttpMethod.Get, "/api/workflow-definitions:activity-types", null, platform)).Body.GetProperty("items").EnumerateArray().Select(static a => a.GetProperty("type").GetString()).ToList();
        Assert.Equal(16, activities.Count);
        Assert.DoesNotContain("Script", activities);
        Assert.DoesNotContain("EventGateway", activities);
        Assert.DoesNotContain("ExternalTask", activities);

        // 新版本、停用、归档、删草稿（只删草稿）；列表按名字、关键字、状态过滤
        var (_, second) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:new-version", Json(new { name = "tests-approval" }), platform);
        Assert.Equal(2, second.GetProperty("version").GetInt32());
        var listed = await ListAsync(server, "workflow-definitions", platform, """{"filters":[{"field":"name","operator":"eq","value":"tests-approval"}]}""");
        Assert.Equal([2, 1], listed.Select(static d => d.GetProperty("version").GetInt32()).ToList());
        Assert.Single(await ListAsync(server, "workflow-definitions", platform, """{"keyword":"renamed","filters":[{"field":"status","operator":"eq","value":"Published"}]}"""));
        Assert.Equal("WORKFLOW_VALIDATION_104", (await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:list", """{"filters":[{"field":"version","operator":"eq","value":"1"}]}""", platform)).Body.GetProperty("code").GetString());

        // 排序支持多列、方向照请求，创建时间区间含两端；不支持的列 WORKFLOW_VALIDATION_104，同一列给两次是框架的 WORKFLOW_VALIDATION_002
        var ascending = await ListAsync(server, "workflow-definitions", platform, """{"filters":[{"field":"name","operator":"eq","value":"tests-approval"}],"sorts":[{"field":"version"}]}""");
        Assert.Equal([1, 2], ascending.Select(static d => d.GetProperty("version").GetInt32()).ToList());
        var all = await ListAsync(server, "workflow-definitions", platform);
        Assert.Equal(all.Count, (await ListAsync(server, "workflow-definitions", platform, """{"page":{"index":1,"size":200},"filters":[{"field":"createdAt","operator":"ge","value":"2000-01-01T00:00:00Z"},{"field":"createdAt","operator":"le","value":"2999-01-01T00:00:00Z"}]}""")).Count);
        Assert.Empty(await ListAsync(server, "workflow-definitions", platform, """{"filters":[{"field":"createdAt","operator":"ge","value":"2999-01-01T00:00:00Z"}]}"""));
        Assert.Empty(await ListAsync(server, "workflow-definitions", platform, """{"filters":[{"field":"createdAt","operator":"le","value":"2000-01-01T00:00:00Z"}]}"""));
        var secondary = await ListAsync(server, "workflow-definitions", platform, """{"filters":[{"field":"name","operator":"eq","value":"tests-approval"}],"sorts":[{"field":"name"},{"field":"version"}]}""");
        Assert.Equal([1, 2], secondary.Select(static d => d.GetProperty("version").GetInt32()).ToList());
        Assert.Equal("WORKFLOW_VALIDATION_002", (await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:list", """{"sorts":[{"field":"version"},{"field":"version","descending":true}]}""", platform)).Body.GetProperty("code").GetString());
        Assert.Equal("WORKFLOW_VALIDATION_104", (await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:list", """{"sorts":[{"field":"category"}]}""", platform)).Body.GetProperty("code").GetString());
        var deleted = (await SendAsync(server, HttpMethod.Delete, $"/api/workflow-definitions?ids={id}&ids={second.GetProperty("id").GetString()}", null, platform)).Body;
        Assert.Equal([second.GetProperty("id").GetString()], deleted.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal("WORKFLOW_CONFLICT_002", deleted.GetProperty("failed")[0].GetProperty("code").GetString());
        Assert.Empty((await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:disable", Json(new { ids = new[] { id } }), platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Empty((await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:archive", Json(new { ids = new[] { id } }), platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Equal("Archived", (await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions/{id}", null, platform)).Body.GetProperty("status").GetString());

        // 状态按生命周期排：草稿在前、已归档在后，按名字排正好相反
        var byStatus = await ListAsync(server, "workflow-definitions", platform, """{"page":{"index":1,"size":200},"sorts":[{"field":"status"}]}""");
        Assert.Equal(("Draft", "Archived"), (byStatus[0].GetProperty("status").GetString(), byStatus[^1].GetProperty("status").GetString()));

        // 分区：租户看不到平台的定义，平台看不到租户的
        Assert.Empty(await ListAsync(server, "workflow-definitions", tenant));
        Assert.Equal("WORKFLOW_NOTFOUND_101", (await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions/{id}", null, tenant)).Body.GetProperty("code").GetString());
        var (_, own) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = Doc("tests-approval", "someone", "rejected") }), tenant);
        Assert.Equal(1, own.GetProperty("version").GetInt32());
        Assert.DoesNotContain(await ListAsync(server, "workflow-definitions", platform), d => d.GetProperty("id").GetString() == own.GetProperty("id").GetString());
    }

    [Fact]
    public async Task Definitions_CopyExportAndImport_StayInTheCallersSide()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (_, source) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = Doc("tests-source", "someone", "rejected") }), platform);
        var sourceId = source.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{sourceId}:publish", "{}", platform)).Status);

        // 复制：任何状态都能复制成新名字的版本 1 草稿，节点原样带过去；显示名不填沿用原来的
        var (copied, copy) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{sourceId}:copy", Json(new { name = "tests-copy", displayName = " Copied " }), platform);
        Assert.True(copied is HttpStatusCode.OK or HttpStatusCode.Created, copy.ToString());
        Assert.Equal(("tests-copy", 1, "Draft", "Copied", "Tests"), (copy.GetProperty("name").GetString(), copy.GetProperty("version").GetInt32(), copy.GetProperty("status").GetString(), copy.GetProperty("displayName").GetString(), copy.GetProperty("category").GetString()));
        Assert.Equal(["start", "approve", "approved", "rejected"], JsonElement.Parse(copy.GetProperty("document").GetString()!).GetProperty("nodes").EnumerateArray().Select(static n => n.GetProperty("id").GetString()).ToList());
        var copyId = copy.GetProperty("id").GetString()!;
        Assert.Equal("Approval", (await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{sourceId}:copy", Json(new { name = "tests-copy-2" }), platform)).Body.GetProperty("displayName").GetString());

        // 名字已占用（任何状态）、定义不存在、名字不合文法
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_135"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{copyId}:copy", Json(new { name = "tests-source" }), platform)));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_101"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{Guid.NewGuid()}:copy", Json(new { name = "tests-ghost" }), platform)));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{sourceId}:copy", Json(new { name = "Bad Name" }), platform)).Status);

        // 导出：一个定义按名字与版本起文件名，多个按时间；文件里去掉了目录分配的字段
        var (exportedOne, one) = await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions:export?ids={sourceId}", null, platform);
        Assert.Equal((HttpStatusCode.OK, "tests-source-v1.json", 1), (exportedOne, one.GetProperty("fileName").GetString(), one.GetProperty("count").GetInt32()));
        var (_, both) = await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions:export?ids={sourceId}&ids={copyId}", null, platform);
        Assert.StartsWith("workflow-definitions-", both.GetProperty("fileName").GetString(), StringComparison.Ordinal);
        var content = both.GetProperty("content").GetString()!;
        var package = JsonElement.Parse(content);
        Assert.Equal(("xihan.workflow-definitions", 1), (package.GetProperty("format").GetString(), package.GetProperty("revision").GetInt32()));
        var exported = package.GetProperty("definitions").EnumerateArray().ToList();
        Assert.Equal(["tests-source", "tests-copy"], exported.Select(static d => d.GetProperty("name").GetString()).ToList());
        Assert.All(exported, static d => Assert.All(_systemFields, field => Assert.False(d.TryGetProperty(field, out _), field)));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_101"), Code(await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions:export?ids={sourceId}&ids={Guid.NewGuid()}", null, platform)));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_101"), Code(await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions:export?ids={sourceId}", null, tenant)));

        // 导入到租户：建在租户一侧、都是草稿、从版本 1 起，平台一侧不受影响
        var (imported, intoTenant) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content }), tenant);
        Assert.Equal(HttpStatusCode.OK, imported);
        Assert.Empty(intoTenant.GetProperty("failed").EnumerateArray());
        Assert.Equal([(0, "tests-source", 1), (1, "tests-copy", 1)], intoTenant.GetProperty("succeeded").EnumerateArray().Select(static s => (s.GetProperty("index").GetInt32(), s.GetProperty("name").GetString(), s.GetProperty("version").GetInt32())).ToList());
        var tenantDefinitions = await ListAsync(server, "workflow-definitions", tenant);
        Assert.Equal(2, tenantDefinitions.Count);
        Assert.All(tenantDefinitions, static d => Assert.Equal("Draft", d.GetProperty("status").GetString()));
        Assert.Equal(3, (await ListAsync(server, "workflow-definitions", platform)).Count);

        // 导入回平台：同名的接着编版本；文件里手写的 ID、状态与租户不认，单个不合法的只让它这一项失败
        var mixed = JsonNode.Parse(content)!.AsObject();
        var definitions = mixed["definitions"]!.AsArray();
        definitions[0]!["tenantId"] = "someone-else";
        definitions[0]!["status"] = "Published";
        definitions[0]!["id"] = "forged";
        definitions.Add(JsonNode.Parse(Doc("Bad Name", "someone", "rejected")));
        var (_, intoPlatform) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content = mixed.ToJsonString() }), platform);
        Assert.Equal([("tests-source", 2), ("tests-copy", 2)], intoPlatform.GetProperty("succeeded").EnumerateArray().Select(static s => (s.GetProperty("name").GetString(), s.GetProperty("version").GetInt32())).ToList());
        var failure = Assert.Single(intoPlatform.GetProperty("failed").EnumerateArray());
        Assert.Equal((2, "Bad Name", "WORKFLOW_VALIDATION_001"), (failure.GetProperty("index").GetInt32(), failure.GetProperty("name").GetString(), failure.GetProperty("code").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(failure.GetProperty("message").GetString()));
        var reimported = (await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions/{intoPlatform.GetProperty("succeeded")[0].GetProperty("id").GetString()}", null, platform)).Body;
        Assert.Equal(("tests-source", 2, "Draft"), (reimported.GetProperty("name").GetString(), reimported.GetProperty("version").GetInt32(), reimported.GetProperty("status").GetString()));

        // 文件不认识、修订号不同、定义个数不对
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_137"), Code(await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content = "[]" }), platform)));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_137"), Code(await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content = content.Replace("\"revision\": 1", "\"revision\": 2", StringComparison.Ordinal) }), platform)));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_137"), Code(await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content = """{"format":"other","revision":1,"definitions":[]}""" }), platform)));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_138"), Code(await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content = """{"format":"xihan.workflow-definitions","revision":1,"definitions":[]}""" }), platform)));

        // 权限：复制与导入归新建权限，导出归读取权限
        var (created, user) = await SendAsync(server, HttpMethod.Post, "/api/users", """{"userName":"plain","displayName":"Plain","password":"Pass@123456"}""", platform);
        Assert.Equal(HttpStatusCode.Created, created);
        Assert.NotNull(user.GetProperty("id").GetString());
        var plain = (await AuthFlowTests.LoginAsync(server, "plain", "Pass@123456")).GetProperty("accessToken").GetString()!;
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{sourceId}:copy", Json(new { name = "tests-plain" }), plain)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions:export?ids={sourceId}", null, plain)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content }), plain)).Status);
    }

    [Fact]
    public async Task Instances_StartInspectAndControl()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("user").GetProperty("id").GetString()!;
        var (_, draft) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = Doc("tests-approval", me, "rejected") }), platform);
        await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draft.GetProperty("id").GetString()}:publish", "{}", platform);

        Assert.Equal("WORKFLOW_VALIDATION_103", (await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name = "tests-approval", variables = "[1]" }), platform)).Body.GetProperty("code").GetString());
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name = "tests-approval", displayName = "First", correlationId = "doc-1", variables = """{"amount":42}""" }), platform);
        Assert.Equal(HttpStatusCode.OK, started);
        Assert.Equal(("Running", "First", me, "doc-1"), (instance.GetProperty("status").GetString(), instance.GetProperty("title").GetString(), instance.GetProperty("starterId").GetString(), instance.GetProperty("correlationId").GetString()));
        var id = instance.GetProperty("id").GetString()!;

        // 详情：变量、节点历史、等着用户任务的等待、所用的定义
        var detail = (await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{id}", null, platform)).Body;
        Assert.Equal(42, JsonElement.Parse(detail.GetProperty("variables").GetString()!).GetProperty("amount").GetInt32());
        Assert.Contains(detail.GetProperty("nodes").EnumerateArray(), n => n.GetProperty("nodeId").GetString() == "approve");
        var wait = Assert.Single(detail.GetProperty("waits").EnumerateArray());
        Assert.Equal(("approve", "UserTask", me), (wait.GetProperty("nodeId").GetString(), wait.GetProperty("kind").GetString(), wait.GetProperty("key").GetString()));
        Assert.Contains("tests-approval", detail.GetProperty("document").GetString(), StringComparison.Ordinal);

        // 列表：关键字匹配实例标题与关联 ID（按字面，_ 不是通配符），关联 ID 筛选可多个
        Assert.Single(await ListAsync(server, "workflow-instances", platform, """{"keyword":"first"}"""));
        Assert.Single(await ListAsync(server, "workflow-instances", platform, """{"keyword":"doc-1"}"""));
        Assert.Empty(await ListAsync(server, "workflow-instances", platform, """{"keyword":"doc_1"}"""));
        Assert.Single(await ListAsync(server, "workflow-instances", platform, """{"filters":[{"field":"correlationId","operator":"in","value":"doc-1,doc-2"},{"field":"status","operator":"eq","value":"Running"}]}"""));

        // 控制：挂起、恢复、取消；已结束的再取消算成功，不存在的逐项失败
        Assert.Empty((await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:suspend", Json(new { ids = new[] { id }, reason = "hold" }), platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Equal("Suspended", (await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{id}", null, platform)).Body.GetProperty("instance").GetProperty("status").GetString());
        Assert.Empty((await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:resume", Json(new { ids = new[] { id } }), platform)).Body.GetProperty("failed").EnumerateArray());
        var missing = Guid.NewGuid();
        var canceled = (await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:cancel", Json(new { ids = new[] { Guid.Parse(id), missing }, reason = "tests" }), platform)).Body;
        Assert.Equal([id], canceled.GetProperty("succeeded").EnumerateArray().Select(static e => e.GetString()).ToList());
        Assert.Equal("WORKFLOW_NOTFOUND_002", canceled.GetProperty("failed")[0].GetProperty("code").GetString());
        var after = (await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{id}", null, platform)).Body;
        Assert.Equal(("Canceled", "tests"), (after.GetProperty("instance").GetProperty("status").GetString(), after.GetProperty("cancellationReason").GetString()));
        Assert.Empty(after.GetProperty("waits").EnumerateArray());
        Assert.Equal("WORKFLOW_NOTFOUND_102", (await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{missing}", null, platform)).Body.GetProperty("code").GetString());

        // 排序支持多列、方向照请求（不给即创建时间降序），状态按生命周期（运行中在已取消之前）；不支持的列 WORKFLOW_VALIDATION_104，同一列给两次是框架的 WORKFLOW_VALIDATION_002
        await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name = "tests-approval", displayName = "Second", correlationId = "doc-2" }), platform);
        Assert.Equal(["Second", "First"], Titles(await ListAsync(server, "workflow-instances", platform)));
        Assert.Equal(["First", "Second"], Titles(await ListAsync(server, "workflow-instances", platform, """{"sorts":[{"field":"createdAt"}]}""")));
        Assert.Equal(["First", "Second"], Titles(await ListAsync(server, "workflow-instances", platform, """{"sorts":[{"field":"title"}]}""")));
        Assert.Equal(["Second", "First"], Titles(await ListAsync(server, "workflow-instances", platform, """{"sorts":[{"field":"title","descending":true}]}""")));
        Assert.Equal(["Second", "First"], Titles(await ListAsync(server, "workflow-instances", platform, """{"sorts":[{"field":"status"}]}""")));
        Assert.Equal(["Second", "First"], Titles(await ListAsync(server, "workflow-instances", platform, """{"sorts":[{"field":"definitionName"},{"field":"title","descending":true}]}""")));
        Assert.Equal(["First", "Second"], Titles(await ListAsync(server, "workflow-instances", platform, """{"sorts":[{"field":"definitionName"},{"field":"title"}]}""")));
        Assert.Equal("WORKFLOW_VALIDATION_002", (await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:list", """{"sorts":[{"field":"title"},{"field":"title","descending":true}]}""", platform)).Body.GetProperty("code").GetString());
        Assert.Equal("WORKFLOW_VALIDATION_104", (await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:list", """{"sorts":[{"field":"correlationId"}]}""", platform)).Body.GetProperty("code").GetString());

        // 信号：没有在等的实例时恢复数为 0
        Assert.Equal(0, (await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:signal", Json(new { name = "go" }), platform)).Body.GetProperty("resumed").GetInt32());
    }

    [Fact]
    public async Task DemoData_SeedsTheDefinitionsOnce_AndOrganizationAssigneesFollowTheRules()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = (await AuthFlowTests.LoginAsync(server, "admin", "Demo@123456", "demo")).GetProperty("accessToken").GetString()!;
        // 五个演示流程各发布第 1 版；演示版本种子另建用章申请三个版本、归档的加班申请与报销的第 2 版草稿；内置的授权申请流程随演示数据里第一次发起授权申请登记
        var definitions = (await ListAsync(server, "workflow-definitions", admin)).Select(static d => $"{d.GetProperty("name").GetString()} v{d.GetProperty("version").GetInt32()} {d.GetProperty("status").GetString()}").ToList();
        Assert.All(WorkflowDemoSeeder.Names, name => Assert.Contains($"{name} v1 Published", definitions));
        Assert.Equal(
            ["demo-expense v1 Published", "demo-expense v2 Draft", "demo-leave v1 Published", "demo-leave-form v1 Published", "demo-onboarding v1 Published", "demo-overtime v1 Archived", "demo-procurement v1 Published", "demo-seal v1 Disabled", "demo-seal v2 Published", "demo-seal v3 Draft", $"{PermissionRequestStore.BusinessCode} v1 Published"],
            definitions.Order(StringComparer.Ordinal));

        // 发起中心：绑定表单的演示流程填演示模板「请假申请单」，主管意见在开始节点隐藏；管理员填好即可发起
        var launch = Assert.Single((await SendAsync(server, HttpMethod.Get, "/api/workflow-launches", null, admin)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal(("demo-leave-form", "demo.leave-form"), (launch.GetProperty("name").GetString(), launch.GetProperty("templateCode").GetString()));
        var form = (await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=demo-leave-form", null, admin)).Body;
        Assert.Equal("Hidden", form.GetProperty("access").GetProperty("fields").GetProperty("managerOpinion").GetString());
        var launched = await SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", Json(new { name = "demo-leave-form", version = 1, data = """{"leaveType":"annual","startDate":"2026-12-21","days":2,"reason":"回家探亲"}""" }), admin);
        Assert.Equal(HttpStatusCode.OK, launched.Status);

        // 选人：本租户的在用账号、角色、岗位与部门
        // 关键字匹配登录名或显示名：演示账号的显示名都以「演示」开头
        var demo = Uri.EscapeDataString("演示");
        var users = (await SendAsync(server, HttpMethod.Get, $"/api/workflow-assignees:users?keyword={demo}", null, admin)).Body.GetProperty("items").EnumerateArray().Select(static u => u.GetProperty("userName").GetString()).ToList();
        Assert.Equal(["admin", "hr", "lead", "manager"], users);
        Assert.Equal(2, (await SendAsync(server, HttpMethod.Get, $"/api/workflow-assignees:users?keyword={demo}&limit=2", null, admin)).Body.GetProperty("items").GetArrayLength());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Get, "/api/workflow-assignees:users?limit=201", null, admin)).Status);
        Assert.Contains((await SendAsync(server, HttpMethod.Get, "/api/workflow-assignees:roles", null, admin)).Body.GetProperty("items").EnumerateArray(), static r => r.GetProperty("code").GetString() == "hr_specialist");
        Assert.Equal(DemoRoster.Positions.Where(static p => p.Active).OrderBy(static p => p.Order).Select(static p => p.Code), (await SendAsync(server, HttpMethod.Get, "/api/workflow-assignees:positions", null, admin)).Body.GetProperty("items").EnumerateArray().Select(static p => p.GetProperty("code").GetString()));
        Assert.Equal(DemoRoster.Departments.Count, (await SendAsync(server, HttpMethod.Get, "/api/workflow-assignees:departments", null, admin)).Body.GetProperty("items").GetArrayLength());

        // 受理人解析：lead 发起报销 → 研发部负责人 manager；请假 → manager、admin 依次；采购 → 会签 admin + manager 与总部负责人 admin；入职 → 人事专员 hr 与 yangqing
        var people = await SettingsTestHost.InvokeAsync(server, "demo", async ctx =>
            (await ctx.Services.GetRequiredService<XiHan.BasicApp.Contracts.Users.IUserDirectory>().SearchActiveInSideAsync("demo", null, 50, ctx.CancellationToken)).ToDictionary(static u => u.UserName, static u => u.Id.ToString()));
        async Task<List<string>> FirstTaskAssigneesAsync(string name, string starter, string variables)
            => await SettingsTestHost.InvokeAsync(server, "demo", async ctx =>
            {
                var instance = (await ctx.Services.GetRequiredService<IWorkflowEngine>().StartAsync(new WorkflowStartRequest { Name = new WorkflowName(name), StarterId = people[starter], Variables = System.Text.Json.Nodes.JsonNode.Parse(variables)!.AsObject() }, ctx.CancellationToken)).ValueOrThrow();
                var pending = (await ctx.Services.GetRequiredService<IWorkflowTaskService>().QueryAsync(new UserTaskQuery { InstanceId = instance.Id, Take = UserTaskQuery.MaxTake }, ctx.CancellationToken)).ValueOrThrow().Items;
                return pending.Select(t => people.First(p => p.Value == t.AssigneeId).Key).Distinct().Order(StringComparer.Ordinal).ToList();
            });

        Assert.Equal(["manager"], await FirstTaskAssigneesAsync("demo-expense", "lead", """{"amount":12000}"""));
        Assert.Equal(["manager"], await FirstTaskAssigneesAsync("demo-leave", "lead", """{"days":5}"""));
        Assert.Equal(["admin", "manager"], await FirstTaskAssigneesAsync("demo-procurement", "lead", "{}"));
        Assert.Equal(["hr", "yangqing"], await FirstTaskAssigneesAsync("demo-onboarding", "admin", """{"employeeName":"Newcomer"}"""));
        Assert.Equal(["manager"], await FirstTaskAssigneesAsync("demo-leave-form", "lead", """{"days":2,"reason":"回家探亲"}"""));

        // 发起人自己是负责人时往上数一级；整条链上都是自己时没有受理人，按策略自动通过（报销走到大额判断后由总经理审批）
        Assert.Equal(["admin"], await FirstTaskAssigneesAsync("demo-expense", "manager", """{"amount":20000}"""));
        Assert.Equal(["admin"], await FirstTaskAssigneesAsync("demo-expense", "admin", """{"amount":20000}"""));

        // 请假（表单）由管理员自己发起时排除自己后没有上级，兜底转给管理员
        Assert.Equal(["admin"], await FirstTaskAssigneesAsync("demo-leave-form", "admin", """{"days":2,"reason":"回家探亲"}"""));
    }

    [Fact]
    public async Task Module_CanBeTurnedOff()
    {
        await using (var off = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Workflow:Enabled", "false")]))
        {
            await off.SeedDefaultsAsync();
            await off.RunSeedersAsync();
            var token = (await AuthFlowTests.LoginAsync(off, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
            var (_, permissions) = await off.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: token));
            Assert.DoesNotContain(permissions.GetProperty("pages").EnumerateArray(), static p => p.GetString()!.StartsWith("workflow.", StringComparison.Ordinal));
            Assert.DoesNotContain(permissions.GetProperty("permissions").EnumerateArray(), static p => p.GetString()!.StartsWith("workflow.", StringComparison.Ordinal));
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(off, HttpMethod.Post, "/api/workflow-definitions:list", "{}", token)).Status);
            var (openApi, _) = await off.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/openapi.json"));
            Assert.Equal(HttpStatusCode.OK, openApi.StatusCode);
        }

        await Assert.ThrowsAsync<ArgumentException>(async () => await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Workflow:Enabled", "maybe")]));
        await using var on = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await on.SeedDefaultsAsync();
        await on.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(on, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, body) = await on.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(["workflow.approvals", "workflow.definitions", "workflow.instances", "workflow.launch", "workflow.statistics"], body.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()!).Where(static p => p.StartsWith("workflow.", StringComparison.Ordinal)).Order(StringComparer.Ordinal).ToList());
        var page = MenuTrees.Find(body.GetProperty("menus"), "workflow.definitions");
        Assert.Equal(("/workflow/definitions", "workflow/definitions/index"), (page.GetProperty("route").GetString(), page.GetProperty("component").GetString()));
    }

    [Fact]
    public async Task Diagnostics_LastError_AndStatusNames_FollowTheCallersLocale()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;

        // 发布不合法：Problem Details 的字段级 errors 键是节点与连线的路径，值按调用方的语言（框架 ADR-0106）
        var broken = Doc("tests-broken", "someone", "rejected").Replace("\"targetNodeId\": \"approve\"", "\"targetNodeId\": \"nowhere\"", StringComparison.Ordinal);
        var (_, draft) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = broken }), platform);
        var (invalid, problem) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/workflow-definitions/{draft.GetProperty("id").GetString()}:publish", "{}", platform, "zh-CN"));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_001"), (invalid.StatusCode, problem.GetProperty("code").GetString()));
        Assert.Matches(@"^工作流定义有 \d+ 处问题。$", problem.GetProperty("detail").GetString()!);
        Assert.Equal("转移 't1' 的目标节点 'nowhere' 不存在。", problem.GetProperty("errors").GetProperty("transitions[0].targetNodeId")[0].GetString());

        // 活动类型目录：显示名与分类展示名按调用方的语言，分类标识照旧
        var (_, activities) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/workflow-definitions:activity-types", token: platform, acceptLanguage: "zh-CN"));
        var userTask = activities.GetProperty("items").EnumerateArray().Single(static a => a.GetProperty("type").GetString() == "UserTask");
        Assert.Equal(("用户任务", "Human", "人工"), (userTask.GetProperty("displayName").GetString(), userTask.GetProperty("category").GetString(), userTask.GetProperty("categoryName").GetString()));

        // lastError：出错继续的节点把故障记进变量，详情按调用方的语言给出；节点状态带展示名
        const string continuing = """
            {
              "id": "x", "name": "tests-continue", "displayName": "Continue",
              "nodes": [
                { "id": "start", "activityType": "Start" },
                { "id": "each", "activityType": "ForEach", "continueOnError": true, "properties": { "Items": "3", "DefinitionName": "tests-continue" } },
                { "id": "errored", "activityType": "End", "properties": { "Outcome": "errored" } },
                { "id": "fine", "activityType": "End", "properties": { "Outcome": "fine" } }
              ],
              "transitions": [
                { "id": "t1", "sourceNodeId": "start", "targetNodeId": "each" },
                { "id": "t2", "sourceNodeId": "each", "targetNodeId": "errored", "condition": "outcome == 'error' && lastError.code != null" },
                { "id": "t3", "sourceNodeId": "each", "targetNodeId": "fine", "isDefault": true }
              ]
            }
            """;
        var (_, continueDraft) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document = continuing }), platform);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{continueDraft.GetProperty("id").GetString()}:publish", "{}", platform)).Status);
        var (_, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name = "tests-continue" }), platform);
        Assert.Equal(("Completed", "errored"), (instance.GetProperty("status").GetString(), instance.GetProperty("outcome").GetString()));
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/workflow-instances/{instance.GetProperty("id").GetString()}", token: platform, acceptLanguage: "zh-CN"));
        Assert.Equal("活动属性 'Items' 的求值结果必须是数组。", detail.GetProperty("lastError").GetString());
        var start = detail.GetProperty("nodes").EnumerateArray().Single(static n => n.GetProperty("nodeId").GetString() == "start");
        Assert.Equal(("Completed", "已完成"), (start.GetProperty("status").GetString(), start.GetProperty("statusName").GetString()));
        var (_, english) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/workflow-instances/{instance.GetProperty("id").GetString()}", token: platform, acceptLanguage: "en-US"));
        Assert.Equal("Activity property 'Items' must evaluate to an array.", english.GetProperty("lastError").GetString());
    }

    private static string Doc(string name, string assignee, string rejectedOutcome)
        => Approval.Replace("NAME", name, StringComparison.Ordinal).Replace("ASSIGNEE", assignee, StringComparison.Ordinal).Replace("OUTCOME", rejectedOutcome, StringComparison.Ordinal);

    private static string Json<T>(T value) => JsonSerializer.Serialize(value);

    private static (HttpStatusCode Status, string? Code) Code((HttpStatusCode Status, JsonElement Body) response)
        => (response.Status, response.Body.ValueKind == JsonValueKind.Object && response.Body.TryGetProperty("code", out var code) ? code.GetString() : null);

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, token));
        return (response.StatusCode, json);
    }

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string resource, string token, string body = """{"page":{"index":1,"size":200}}""")
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/{resource}:list", body, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return json.GetProperty("items").EnumerateArray().ToList();
    }

    private static List<string?> Titles(List<JsonElement> instances) => instances.Select(static i => i.GetProperty("title").GetString()).ToList();

    /// <summary>
    /// 测试用的审批业务
    /// </summary>
    private sealed class TestBusiness : IWorkflowBusinessHandler
    {
        public const string Code = "tests-business";

        public const string NameKey = "tests.business.name";

        public WorkflowBusinessDescriptor Descriptor { get; } = new(Code, NameKey, "tests/form/index", [], [], null);

        public ValueTask<Result> OnTaskCompletingAsync(WorkflowBusinessTask task, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result> OnChangingAsync(WorkflowBusinessChange change, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result> OnOutcomeAsync(WorkflowBusinessOutcome outcome, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result> OnAbortedAsync(WorkflowBusinessAborted aborted, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result<string>> GetFormDataAsync(string businessId, InvocationContext context) => ValueTask.FromResult(Result.Success("{}"));
    }
}
