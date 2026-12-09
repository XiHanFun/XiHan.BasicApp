// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证流程绑定表单、发起中心与按节点字段权限办理
/// </summary>
/// <remarks>
/// 定义的表单绑定在建草稿、改草稿与发布时核对，没写版本即补成最新的已发布版本；绑定了表单的流程只能从发起中心填表发起，
/// 可发起范围之外的人看不见、发不起；办理时只收本节点可写的字段并写回单据与流程变量；审批表单按待办节点或参与关系给字段权限；
/// 退回给发起人后按开始节点的权限重新提交；复制与导入按自己一侧重新核对绑定；各侧的模板与流程互不可见；表单模块关掉时设计器与发起中心为空、绑定被拒
/// </remarks>
public sealed class WorkflowFormsTests : IDisposable
{
    private const string Definition = """
        {
          "id": "x", "name": "tests-leave", "displayName": "Leave request", "category": "HR",
          "nodes": [
            { "id": "start", "activityType": "Start", "properties": { "FormFields": { "items": "Hidden" } } },
            { "id": "approve", "activityType": "UserTask", "displayName": "Manager review", "properties": { "AssigneeRules": [{ "type": "User", "values": ["ASSIGNEE"] }], "FormFields": { "days": "Write", "phone": "Hidden" } } },
            { "id": "approved", "activityType": "End", "properties": { "Outcome": "approved" } },
            { "id": "rejected", "activityType": "End", "properties": { "Outcome": "rejected" } }
          ],
          "transitions": [
            { "id": "t1", "sourceNodeId": "start", "targetNodeId": "approve" },
            { "id": "t2", "sourceNodeId": "approve", "targetNodeId": "approved", "condition": "outcome == 'approved'" },
            { "id": "t3", "sourceNodeId": "approve", "targetNodeId": "rejected", "isDefault": true }
          ],
          "properties": { "form": { "template": "leave" }, "starters": { "users": ["STARTER"] } }
        }
        """;

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, token));
        return (response.StatusCode, json);
    }

    private static string Json(object value) => JsonSerializer.Serialize(value);

    private static async Task<string> MeAsync(BasicAppTestServer server, string token)
        => (await SendAsync(server, HttpMethod.Get, "/api/auth:me", null, token)).Body.GetProperty("user").GetProperty("id").GetString()!;

    private static async Task<(string Id, string Token)> UserAsync(BasicAppTestServer server, string platform, string name)
    {
        var (created, user) = await SendAsync(server, HttpMethod.Post, "/api/users", Json(new { userName = name, displayName = name, password = "Pass@123456" }), platform);
        Assert.Equal(HttpStatusCode.Created, created);
        return (user.GetProperty("id").GetString()!, (await AuthFlowTests.LoginAsync(server, name, "Pass@123456")).GetProperty("accessToken").GetString()!);
    }

    internal static async Task<JsonElement> TemplateAsync(BasicAppTestServer server, string token, string code = "leave")
    {
        var (created, template) = await SendAsync(server, HttpMethod.Post, "/api/form-templates", Json(new { templateCode = code, templateName = "Leave", draftSchema = FormValuesTests.LeaveSchema }), token);
        Assert.True(created == HttpStatusCode.Created, template.ToString());
        var (published, body) = await SendAsync(server, HttpMethod.Post, $"/api/form-templates/{template.GetProperty("id").GetString()}:publish", Json(new { concurrencyStamp = template.GetProperty("concurrencyStamp").GetString() }), token);
        Assert.True(published == HttpStatusCode.OK, body.ToString());
        return body;
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> DraftAsync(BasicAppTestServer server, string token, string document)
        => SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document }), token);

    private static async Task PublishAsync(BasicAppTestServer server, string token, string document)
    {
        var (drafted, draft) = await DraftAsync(server, token, document);
        Assert.True(drafted == HttpStatusCode.Created, draft.ToString());
        var (published, body) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draft.GetProperty("id").GetString()}:publish", "{}", token);
        Assert.True(published == HttpStatusCode.OK, body.ToString());
    }

    private static string Edit(string document, Action<JsonObject> edit)
    {
        var json = JsonNode.Parse(document)!.AsObject();
        edit(json);
        return json.ToJsonString();
    }

    private static JsonObject NodeOf(JsonObject document, string id) => document["nodes"]!.AsArray().Select(static n => n!.AsObject()).Single(n => (string?)n["id"] == id);

    private static JsonObject Data(string text) => JsonNode.Parse(text)!.AsObject();

    [Fact]
    public async Task Definitions_BindPublishedForms_AndCheckTheFieldAccess()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        var document = Definition.Replace("ASSIGNEE", me, StringComparison.Ordinal).Replace("STARTER", me, StringComparison.Ordinal);

        // 模板还没有时绑不上；发布之后设计器能选到，带最新版本的字段
        var (missing, missingBody) = await DraftAsync(server, platform, document);
        Assert.Equal(HttpStatusCode.BadRequest, missing);
        Assert.Equal("WORKFLOW_VALIDATION_121", missingBody.GetProperty("code").GetString());
        var template = await TemplateAsync(server, platform);
        var (listed, listedBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-definitions:list-form-templates", null, platform);
        Assert.Equal(HttpStatusCode.OK, listed);
        Assert.True(listedBody.GetProperty("enabled").GetBoolean());
        var choice = Assert.Single(listedBody.GetProperty("items").EnumerateArray());
        Assert.Equal(("leave", 1, 7), (choice.GetProperty("code").GetString(), choice.GetProperty("version").GetInt32(), choice.GetProperty("fields").GetArrayLength()));

        // 没写版本即补成最新的已发布版本
        var (drafted, draft) = await DraftAsync(server, platform, document);
        Assert.True(drafted == HttpStatusCode.Created, draft.ToString());
        Assert.Equal(1, JsonNode.Parse(draft.GetProperty("document").GetString()!)!["properties"]!["form"]!["version"]!.GetValue<int>());

        // 写法、字段键、版本与可发起范围逐项核对
        foreach (var (broken, code) in new (string, string)[]
        {
            (Edit(document, d => d["properties"]!["form"] = "leave"), "WORKFLOW_VALIDATION_121"),
            (Edit(document, d => d["properties"]!["form"]!["version"] = 9), "WORKFLOW_VALIDATION_121"),
            (Edit(document, d => NodeOf(d, "approve")["properties"]!["FormFields"]!["salary"] = "Read"), "WORKFLOW_VALIDATION_121"),
            (Edit(document, d => NodeOf(d, "approve")["properties"]!["FormFields"]!["days"] = "write"), "WORKFLOW_VALIDATION_121"),
            (Edit(document, d => d["properties"]!.AsObject().Remove("form")), "WORKFLOW_VALIDATION_121"),
            (Edit(document, d => d["properties"]!["starters"]!["users"] = new JsonArray("someone")), "WORKFLOW_VALIDATION_122"),
        })
        {
            var (status, body) = await DraftAsync(server, platform, broken);
            Assert.True(status == HttpStatusCode.BadRequest, broken);
            Assert.Equal(code, body.GetProperty("code").GetString());
        }

        // 模板停用后发布不了；重新启用即可发布
        var (disabled, disabledBody) = await SendAsync(server, HttpMethod.Post, $"/api/form-templates/{template.GetProperty("id").GetString()}:set-status", Json(new { concurrencyStamp = template.GetProperty("concurrencyStamp").GetString(), status = "Disabled" }), platform);
        Assert.Equal(HttpStatusCode.OK, disabled);
        var (blocked, blockedBody) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draft.GetProperty("id").GetString()}:publish", "{}", platform);
        Assert.Equal(HttpStatusCode.BadRequest, blocked);
        Assert.Equal("WORKFLOW_VALIDATION_121", blockedBody.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/form-templates/{template.GetProperty("id").GetString()}:set-status", Json(new { concurrencyStamp = disabledBody.GetProperty("concurrencyStamp").GetString(), status = "Active" }), platform)).Status);
        var (published, publishedBody) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draft.GetProperty("id").GetString()}:publish", "{}", platform);
        Assert.True(published == HttpStatusCode.OK, publishedBody.ToString());

        // 绑定了表单的流程不能手填变量发起
        var (manual, manualBody) = await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name = "tests-leave" }), platform);
        Assert.Equal(HttpStatusCode.BadRequest, manual);
        Assert.Equal("WORKFLOW_VALIDATION_123", manualBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task LaunchCenter_StartsWithTheForm_AndTasksWriteOnlyTheirFields()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        var (alice, aliceToken) = await UserAsync(server, platform, "alice");
        var (_, bobToken) = await UserAsync(server, platform, "bob");
        await TemplateAsync(server, platform);
        await PublishAsync(server, platform, Definition.Replace("ASSIGNEE", alice, StringComparison.Ordinal).Replace("STARTER", me, StringComparison.Ordinal));

        // 发起中心只列可发起范围里的人能发的流程
        var (listed, listedBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-launches", null, platform);
        Assert.Equal(HttpStatusCode.OK, listed);
        var launch = Assert.Single(listedBody.GetProperty("items").EnumerateArray());
        Assert.Equal(("tests-leave", "Leave request", "leave"), (launch.GetProperty("name").GetString(), launch.GetProperty("title").GetString(), launch.GetProperty("templateCode").GetString()));
        Assert.Empty((await SendAsync(server, HttpMethod.Get, "/api/workflow-launches", null, bobToken)).Body.GetProperty("items").EnumerateArray());
        var (outsider, outsiderBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, bobToken);
        Assert.Equal(HttpStatusCode.Forbidden, outsider);
        Assert.Equal("WORKFLOW_DENIED_121", outsiderBody.GetProperty("code").GetString());

        // 发起表单：模板文档与开始节点的字段权限
        var (form, formBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, platform);
        Assert.Equal(HttpStatusCode.OK, form);
        Assert.Equal(FormValuesTests.LeaveSchema, formBody.GetProperty("schema").GetString());
        Assert.Equal(("Write", "Hidden"), (formBody.GetProperty("access").GetProperty("default").GetString(), formBody.GetProperty("access").GetProperty("fields").GetProperty("items").GetString()));
        var version = formBody.GetProperty("version").GetInt32();

        // 按开始节点的权限与模板规则校验：必填、隐藏的字段与不认识的字段
        async Task<(HttpStatusCode Status, JsonElement Body)> StartAsync(string token, string data)
            => await SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", Json(new { name = "tests-leave", version, data }), token);
        foreach (var (data, status, code) in new (string, HttpStatusCode, string)[]
        {
            ("""{"days":2}""", HttpStatusCode.BadRequest, "FORMS_VALIDATION_003"),
            ("""{"reason":"Family trip","days":2,"items":[{"item":"Hotel"}]}""", HttpStatusCode.Forbidden, "FORMS_DENIED_001"),
            ("""{"reason":"Family trip","days":2,"salary":1}""", HttpStatusCode.BadRequest, "FORMS_VALIDATION_002"),
            ("[]", HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_103"),
        })
        {
            var (rejected, rejectedBody) = await StartAsync(platform, data);
            Assert.True(rejected == status, rejectedBody.ToString());
            Assert.Equal(code, rejectedBody.GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await StartAsync(bobToken, """{"reason":"Family trip","days":2}""")).Status);
        var (started, instance) = await StartAsync(platform, """{"reason":"Family trip","days":2,"phone":"13800138000"}""");
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        var instanceId = instance.GetProperty("id").GetString();

        // 表单数据（含缺省值）作为流程变量
        var variables = Data((await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{instanceId}", null, platform)).Body.GetProperty("variables").GetString()!);
        Assert.Equal(("Family trip", 2m, "annual", "AUTO"), ((string?)variables["reason"], (decimal?)variables["days"], (string?)variables["leaveType"], (string?)variables["serial"]));

        // 办理人按自己节点的权限看：天数可写、手机号隐藏
        var (tasks, tasksBody) = await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", aliceToken);
        Assert.Equal(HttpStatusCode.OK, tasks);
        var taskId = Assert.Single(tasksBody.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        var (review, reviewBody) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:get-form", null, aliceToken);
        Assert.Equal(HttpStatusCode.OK, review);
        var reviewForm = reviewBody.GetProperty("form");
        Assert.Equal(taskId, reviewForm.GetProperty("taskId").GetString());
        Assert.Equal(("Read", "Write", "Hidden"), (reviewForm.GetProperty("access").GetProperty("default").GetString(), reviewForm.GetProperty("access").GetProperty("fields").GetProperty("days").GetString(), reviewForm.GetProperty("access").GetProperty("fields").GetProperty("phone").GetString()));
        var reviewData = Data(reviewForm.GetProperty("data").GetString()!);
        Assert.False(reviewData.ContainsKey("phone"));
        Assert.Equal("Family trip", (string?)reviewData["reason"]);

        // 只收本节点可写的字段，照模板规则校验
        async Task<(HttpStatusCode Status, JsonElement Body)> CompleteAsync(string data)
            => await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:complete", Json(new { outcome = "approved", variables = data }), aliceToken);
        Assert.Equal("FORMS_DENIED_001", (await CompleteAsync("""{"reason":"Changed"}""")).Body.GetProperty("code").GetString());
        Assert.Equal("FORMS_VALIDATION_003", (await CompleteAsync("""{"days":40}""")).Body.GetProperty("code").GetString());
        var (completed, completedBody) = await CompleteAsync("""{"days":3,"reason":"Family trip"}""");
        Assert.True(completed == HttpStatusCode.OK, completedBody.ToString());
        Assert.Equal("Completed", completedBody.GetProperty("instanceStatus").GetString());
        var after = Data((await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{instanceId}", null, platform)).Body.GetProperty("variables").GetString()!);
        Assert.Equal(3m, (decimal?)after["days"]);

        // 没有待办即只读：发起人按开始节点看（手机号可见），办理过的人仍看不到手机号，不相干的人看不了
        var (mine, mineBody) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:get-form", null, platform);
        Assert.Equal(HttpStatusCode.OK, mine);
        var mineForm = mineBody.GetProperty("form");
        Assert.Equal(JsonValueKind.Null, mineForm.GetProperty("taskId").ValueKind);
        Assert.Equal("Read", mineForm.GetProperty("access").GetProperty("default").GetString());
        var mineData = Data(mineForm.GetProperty("data").GetString()!);
        Assert.Equal(("13800138000", 3m), ((string?)mineData["phone"], (decimal?)mineData["days"]));
        var handled = Data((await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:get-form", null, aliceToken)).Body.GetProperty("form").GetProperty("data").GetString()!);
        Assert.False(handled.ContainsKey("phone"));
        var (stranger, strangerBody) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:get-form", null, bobToken);
        Assert.Equal(HttpStatusCode.Forbidden, stranger);
        Assert.Equal("WORKFLOW_DENIED_101", strangerBody.GetProperty("code").GetString());

        // 租户看不到平台的模板与流程
        Assert.Empty((await SendAsync(server, HttpMethod.Get, "/api/workflow-launches", null, tenant)).Body.GetProperty("items").EnumerateArray());
        var (elsewhere, elsewhereBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, tenant);
        Assert.Equal(HttpStatusCode.NotFound, elsewhere);
        Assert.Equal("WORKFLOW_NOTFOUND_121", elsewhereBody.GetProperty("code").GetString());
        Assert.Empty((await SendAsync(server, HttpMethod.Get, "/api/workflow-definitions:list-form-templates", null, tenant)).Body.GetProperty("items").EnumerateArray());
    }

    [Fact]
    public async Task Rejecting_DoesNotRequireTheNodesFields_ButApprovingDoes()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        await TemplateAsync(server, platform);
        // 事由在开始节点隐藏、由审批人填写：审批人同意要填好，驳回可以不填
        await PublishAsync(server, platform, Edit(Definition.Replace("ASSIGNEE", me, StringComparison.Ordinal).Replace("STARTER", me, StringComparison.Ordinal), d =>
        {
            NodeOf(d, "start")["properties"]!["FormFields"]!["reason"] = "Hidden";
            NodeOf(d, "approve")["properties"]!["FormFields"]!["reason"] = "Write";
        }));
        var version = (await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, platform)).Body.GetProperty("version").GetInt32();
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", Json(new { name = "tests-leave", version, data = """{"days":2}""" }), platform);
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        var taskId = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", platform)).Body.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();

        var (approving, approvingBody) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:complete", Json(new { outcome = "approved" }), platform);
        Assert.Equal(HttpStatusCode.BadRequest, approving);
        Assert.Equal("FORMS_VALIDATION_003", approvingBody.GetProperty("code").GetString());
        var (rejecting, rejectingBody) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:complete", Json(new { outcome = "rejected" }), platform);
        Assert.True(rejecting == HttpStatusCode.OK, rejectingBody.ToString());
        Assert.Equal("Completed", rejectingBody.GetProperty("instanceStatus").GetString());
    }

    [Fact]
    public async Task UnboundWorkflows_KeepTheirVariables_AndHaveNoForm()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        await PublishAsync(server, platform, Edit(Definition.Replace("ASSIGNEE", me, StringComparison.Ordinal), static d =>
        {
            d["properties"] = new JsonObject();
            foreach (var node in d["nodes"]!.AsArray())
            {
                node!["properties"]?.AsObject().Remove("FormFields");
            }
        }));

        // 没绑定表单的流程照旧手填变量发起、办理时附加变量原样交给引擎，不在发起中心里
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name = "tests-leave", variables = """{"anything":1}""" }), platform);
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        Assert.Empty((await SendAsync(server, HttpMethod.Get, "/api/workflow-launches", null, platform)).Body.GetProperty("items").EnumerateArray());
        var (tasks, tasksBody) = await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", platform);
        Assert.Equal(HttpStatusCode.OK, tasks);
        var taskId = Assert.Single(tasksBody.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        var (form, formBody) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance.GetProperty("id").GetString()}:get-form", null, platform);
        Assert.Equal(HttpStatusCode.OK, form);
        Assert.Equal((true, JsonValueKind.Null), (formBody.GetProperty("enabled").GetBoolean(), formBody.GetProperty("form").ValueKind));
        var (completed, completedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:complete", Json(new { outcome = "approved", variables = """{"note":"ok"}""" }), platform);
        Assert.True(completed == HttpStatusCode.OK, completedBody.ToString());
        var variables = Data((await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{instance.GetProperty("id").GetString()}", null, platform)).Body.GetProperty("variables").GetString()!);
        Assert.Equal(("ok", 1), ((string?)variables["note"], (int?)variables["anything"]));
    }

    [Fact]
    public async Task ReturnedToTheStarter_ResubmitsWithTheStartNodesFields()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        var (alice, aliceToken) = await UserAsync(server, platform, "alice");
        await TemplateAsync(server, platform);
        await PublishAsync(server, platform, Definition.Replace("ASSIGNEE", alice, StringComparison.Ordinal).Replace("STARTER", me, StringComparison.Ordinal));
        var version = (await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, platform)).Body.GetProperty("version").GetInt32();
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", Json(new { name = "tests-leave", version, data = """{"reason":"Family trip","days":2}""" }), platform);
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        var instanceId = instance.GetProperty("id").GetString();
        var taskId = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", aliceToken)).Body.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        var (returned, returnedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:return", Json(new { toStarter = true, comment = "one day is enough" }), aliceToken);
        Assert.True(returned == HttpStatusCode.OK, returnedBody.ToString());

        // 重新提交的待办在开始节点上：发起人按开始节点的权限改单据
        var resubmitId = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", platform)).Body.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        var form = (await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:get-form?taskId={resubmitId}", null, platform)).Body.GetProperty("form");
        Assert.Equal((resubmitId, "Write", "Hidden"), (form.GetProperty("taskId").GetString(), form.GetProperty("access").GetProperty("default").GetString(), form.GetProperty("access").GetProperty("fields").GetProperty("items").GetString()));

        // 只收开始节点可写的字段，照模板规则校验；通过后写回单据与流程变量，审批人看到改过的
        async Task<(HttpStatusCode Status, JsonElement Body)> ResubmitAsync(string data)
            => await SendAsync(server, HttpMethod.Post, $"/api/tasks/{resubmitId}:resubmit", Json(new { variables = data }), platform);
        Assert.Equal("FORMS_DENIED_001", (await ResubmitAsync("""{"items":[{"item":"Hotel"}]}""")).Body.GetProperty("code").GetString());
        Assert.Equal("FORMS_VALIDATION_003", (await ResubmitAsync("""{"days":40}""")).Body.GetProperty("code").GetString());
        var (resubmitted, resubmittedBody) = await ResubmitAsync("""{"days":1}""");
        Assert.True(resubmitted == HttpStatusCode.OK, resubmittedBody.ToString());
        var variables = Data((await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{instanceId}", null, platform)).Body.GetProperty("variables").GetString()!);
        Assert.Equal(1m, (decimal?)variables["days"]);
        var review = Data((await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:get-form", null, aliceToken)).Body.GetProperty("form").GetProperty("data").GetString()!);
        Assert.Equal(("Family trip", 1m), ((string?)review["reason"], (decimal?)review["days"]));
    }

    [Fact]
    public async Task CopiesAndImports_CheckTheFormBindingOnTheirSide()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        var template = await TemplateAsync(server, platform);
        var (drafted, draft) = await DraftAsync(server, platform, Definition.Replace("ASSIGNEE", me, StringComparison.Ordinal).Replace("STARTER", me, StringComparison.Ordinal));
        Assert.True(drafted == HttpStatusCode.Created, draft.ToString());
        var draftId = draft.GetProperty("id").GetString();

        // 复制带着表单绑定
        var (copied, copy) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draftId}:copy", Json(new { name = "tests-leave-copy" }), platform);
        Assert.True(copied is HttpStatusCode.OK or HttpStatusCode.Created, copy.ToString());
        Assert.Equal("leave", (string?)JsonNode.Parse(copy.GetProperty("document").GetString()!)!["properties"]!["form"]!["template"]);

        // 导入到租户：租户一侧没有这个模板，这一项失败；导回平台照常建成
        var content = (await SendAsync(server, HttpMethod.Get, $"/api/workflow-definitions:export?ids={draftId}", null, platform)).Body.GetProperty("content").GetString();
        var (_, intoTenant) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content }), tenant);
        Assert.Empty(intoTenant.GetProperty("succeeded").EnumerateArray());
        Assert.Equal("WORKFLOW_VALIDATION_121", Assert.Single(intoTenant.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        var (_, intoPlatform) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions:import", Json(new { content }), platform);
        Assert.Empty(intoPlatform.GetProperty("failed").EnumerateArray());
        Assert.Equal(("tests-leave", 2), (intoPlatform.GetProperty("succeeded")[0].GetProperty("name").GetString(), intoPlatform.GetProperty("succeeded")[0].GetProperty("version").GetInt32()));

        // 模板停用后复制不了
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/form-templates/{template.GetProperty("id").GetString()}:set-status", Json(new { concurrencyStamp = template.GetProperty("concurrencyStamp").GetString(), status = "Disabled" }), platform)).Status);
        var (blocked, blockedBody) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draftId}:copy", Json(new { name = "tests-leave-again" }), platform);
        Assert.Equal(HttpStatusCode.BadRequest, blocked);
        Assert.Equal("WORKFLOW_VALIDATION_121", blockedBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task FormsSwitchedOff_LeavesTheDesignerAndLaunchCenterEmpty_AndRejectsBindings()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Forms:Enabled", "false")]);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var platform = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var me = await MeAsync(server, platform);

        var (templates, templatesBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-definitions:list-form-templates", null, platform);
        Assert.Equal(HttpStatusCode.OK, templates);
        Assert.Equal((false, 0), (templatesBody.GetProperty("enabled").GetBoolean(), templatesBody.GetProperty("items").GetArrayLength()));
        var (launches, launchesBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-launches", null, platform);
        Assert.Equal(HttpStatusCode.OK, launches);
        Assert.False(launchesBody.GetProperty("enabled").GetBoolean());
        var (form, formBody) = await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, platform);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, form);
        Assert.Equal("WORKFLOW_UNAVAILABLE_121", formBody.GetProperty("code").GetString());
        var (bound, boundBody) = await DraftAsync(server, platform, Definition.Replace("ASSIGNEE", me, StringComparison.Ordinal).Replace("STARTER", me, StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, bound);
        Assert.Equal("WORKFLOW_VALIDATION_121", boundBody.GetProperty("code").GetString());
    }
}
