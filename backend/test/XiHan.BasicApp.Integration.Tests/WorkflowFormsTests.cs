// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证流程绑定表单、发起中心与按节点字段权限办理
/// </summary>
/// <remarks>
/// 定义的表单绑定在建草稿、改草稿与发布时核对，没写版本即补成最新的已发布版本；绑定了表单的流程只能从发起中心填表发起，
/// 可发起范围之外的人看不见、发不起；办理时只收本节点可写的字段并写回单据与流程变量；审批表单按待办节点或参与关系给字段权限；
/// 文件字段的附件由能填这个字段的人上传、随单据提交留下，能看这个字段的人才打得开；退回给发起人后按开始节点的权限重新提交；复制与导入按自己一侧重新核对绑定；各侧的模板与流程互不可见；表单模块关掉时设计器与发起中心为空、绑定被拒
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

    /// <summary>
    /// 带附件的报销单
    /// </summary>
    /// <remarks>
    /// 事由必填，发票最多两个、只收 PDF 与图片，合同一个，明细子表里各带一个凭证
    /// </remarks>
    private const string ExpenseSchema = """
        {"schemaVersion":1,"settings":{},"children":[
          {"id":"n-reason","type":"field","kind":"text","key":"reason","basic":{"label":"Reason"},"validation":[{"kind":"required"}]},
          {"id":"n-invoices","type":"field","kind":"file","key":"invoices","basic":{"label":"Invoices"},"data":{"maxFiles":2,"accept":".pdf, image/*"}},
          {"id":"n-contract","type":"field","kind":"file","key":"contract","basic":{"label":"Contract"}},
          {"id":"n-items","type":"container","kind":"subtable","key":"items","basic":{"title":"Items"},"regions":[{"children":[
            {"id":"n-item","type":"field","kind":"text","key":"item","basic":{"label":"Item"}},
            {"id":"n-proof","type":"field","kind":"file","key":"proof","basic":{"label":"Proof"}}
          ]}]}
        ]}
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

    internal static async Task<JsonElement> TemplateAsync(BasicAppTestServer server, string token, string code = "leave", string schema = FormValuesTests.LeaveSchema)
    {
        var (created, template) = await SendAsync(server, HttpMethod.Post, "/api/form-templates", Json(new { templateCode = code, templateName = "Leave", draftSchema = schema }), token);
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

    // 往流程表单的一个文件字段上传，target 是 name=…&version=… 或 taskId=…
    private static async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(BasicAppTestServer server, string token, string target, string field, string name = "invoice.pdf", string contentType = "application/pdf", string content = "%PDF-1.4")
    {
        var request = BasicAppTestServer.Request(HttpMethod.Post, $"/api/workflow-forms/attachments?{target}&field={field}", token: token);
        var bytes = new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(content));
        bytes.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content = new MultipartFormDataContent { { bytes, "file", name } };
        var (response, body) = await server.SendAsync(request);
        return (response.StatusCode, body);
    }

    // 上传成功的文件 ID
    private static async Task<string> UploadedAsync(BasicAppTestServer server, string token, string target, string field, string name = "invoice.pdf")
    {
        var (status, body) = await UploadAsync(server, token, target, field, name);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return body.GetProperty("fileId").GetString()!;
    }

    // 文件是不是还带着有效期、等着提交
    private static Task<bool> IsPendingAsync(BasicAppTestServer server, string fileId)
        => SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var file = (await ctx.Services.GetRequiredService<FileService>().FindAsync("platform", Guid.Parse(fileId), ctx.CancellationToken)).ValueOrThrow();
            Assert.Equal(file.IsTemporary, file.ExpiresAt is not null);
            return file.IsTemporary;
        });

    // 表单里的一个附件，只有 ID 有意义，其余照前端的样子带上
    private static JsonObject Attached(string fileId, string name = "invoice.pdf") => new() { ["id"] = fileId, ["name"] = name, ["size"] = 8, ["type"] = "application/pdf" };

    // 报销流程：发起人不能填合同，办理人只能填合同、看不到明细
    private static string ExpenseDefinition(string assignee, params string[] starters) => Edit(Definition.Replace("ASSIGNEE", assignee, StringComparison.Ordinal), d =>
    {
        d["properties"]!["form"]!["template"] = "expense";
        d["properties"]!["starters"]!["users"] = new JsonArray([.. starters.Select(static s => (JsonNode)s)]);
        NodeOf(d, "start")["properties"]!["FormFields"] = new JsonObject { ["contract"] = "Hidden" };
        NodeOf(d, "approve")["properties"]!["FormFields"] = new JsonObject { ["contract"] = "Write", ["items"] = "Hidden" };
    });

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
    public async Task Attachments_AreUploadedByWhoeverFillsTheField_AndKeptWhenTheFormIsSubmitted()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        var (alice, aliceToken) = await UserAsync(server, platform, "alice");
        var (_, bobToken) = await UserAsync(server, platform, "bob");
        await TemplateAsync(server, platform, "expense", ExpenseSchema);
        await PublishAsync(server, platform, ExpenseDefinition(alice, me, alice));
        var version = (await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, platform)).Body.GetProperty("version").GetInt32();
        var launch = $"name=tests-leave&version={version}";

        // 能发起这个流程的人才能传，只收开始节点可写的文件字段，类型按字段的「允许的类型」
        foreach (var (token, field, name, type, status, code) in new[]
        {
            (bobToken, "invoices", "invoice.pdf", "application/pdf", HttpStatusCode.Forbidden, "WORKFLOW_DENIED_121"),
            (platform, "contract", "contract.pdf", "application/pdf", HttpStatusCode.Forbidden, "FORMS_DENIED_001"),
            (platform, "reason", "invoice.pdf", "application/pdf", HttpStatusCode.BadRequest, "FORMS_VALIDATION_002"),
            (platform, "items.item", "invoice.pdf", "application/pdf", HttpStatusCode.BadRequest, "FORMS_VALIDATION_002"),
            (platform, "invoices", "invoice.txt", "text/plain", HttpStatusCode.BadRequest, "FORMS_VALIDATION_003"),
        })
        {
            var (refused, refusedBody) = await UploadAsync(server, token, launch, field, name, type);
            Assert.True(refused == status, refusedBody.ToString());
            Assert.Equal(code, refusedBody.GetProperty("code").GetString());
        }

        var (nowhere, nowhereBody) = await UploadAsync(server, platform, "name=missing&version=1", "invoices");
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_121"), (nowhere, nowhereBody.GetProperty("code").GetString()));

        // 传完先带着有效期；普通上传的文件与别人传的都不能塞进自己的单据
        var invoice = await UploadedAsync(server, platform, launch, "invoices");
        var proof = await UploadedAsync(server, platform, launch, "items.proof", "proof.pdf");
        var alices = await UploadedAsync(server, aliceToken, launch, "invoices");
        Assert.True(await IsPendingAsync(server, invoice));
        async Task<(HttpStatusCode Status, JsonElement Body)> StartAsync(JsonObject data)
            => await SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", Json(new { name = "tests-leave", version, data = data.ToJsonString() }), platform);
        foreach (var (invoices, code) in new (JsonArray, string)[]
        {
            ([Attached(alices)], "FORMS_VALIDATION_005"),
            ([Attached(Guid.NewGuid().ToString())], "FORMS_VALIDATION_005"),
            (["invoice.pdf"], "FORMS_VALIDATION_003"),
            ([new JsonObject { ["name"] = "invoice.pdf" }], "FORMS_VALIDATION_003"),
            ([Attached(invoice), Attached(invoice), Attached(invoice)], "FORMS_VALIDATION_003"),
        })
        {
            var (rejected, rejectedBody) = await StartAsync(new JsonObject { ["reason"] = "Taxi", ["invoices"] = invoices });
            Assert.True(rejected == HttpStatusCode.BadRequest, rejectedBody.ToString());
            Assert.Equal(code, rejectedBody.GetProperty("code").GetString());
        }

        // 发起没成，附件仍等着提交
        Assert.Equal("FORMS_VALIDATION_003", (await StartAsync(new JsonObject { ["invoices"] = new JsonArray(Attached(invoice)) })).Body.GetProperty("code").GetString());
        Assert.True(await IsPendingAsync(server, invoice));

        // 发起成功即留下；名称、大小与类型以文件记录为准，不信提交的
        var (started, instance) = await StartAsync(new JsonObject
        {
            ["reason"] = "Taxi",
            ["invoices"] = new JsonArray(new JsonObject { ["id"] = invoice, ["name"] = "forged.exe", ["url"] = "https://example.com/forged" }),
            ["items"] = new JsonArray(new JsonObject { ["item"] = "Ride", ["proof"] = new JsonArray(Attached(proof, "proof.pdf")) }),
        });
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        Assert.False(await IsPendingAsync(server, invoice));
        Assert.False(await IsPendingAsync(server, proof));
        var instanceId = instance.GetProperty("id").GetString();
        async Task<JsonObject> FormAsync(string token)
            => Data((await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:get-form", null, token)).Body.GetProperty("form").GetProperty("data").GetString()!);
        var stored = (await FormAsync(platform))["invoices"]!.AsArray();
        Assert.True(JsonNode.DeepEquals(new JsonArray(Attached(invoice)), stored), stored.ToJsonString());

        // 能看这个字段的人才换得到地址，隐藏的字段里的与单据里没有的是同一个找不到，不相干的人看不了单据
        async Task<(HttpStatusCode Status, JsonElement Body)> OpenAsync(string token, string fileId)
            => await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instanceId}:presign-attachment?fileId={fileId}", null, token);
        foreach (var (token, fileId) in new[] { (platform, invoice), (platform, proof), (aliceToken, invoice) })
        {
            var (opened, openedBody) = await OpenAsync(token, fileId);
            Assert.True(opened == HttpStatusCode.OK, openedBody.ToString());
            Assert.Equal("%PDF-1.4", await server.Client.GetStringAsync(openedBody.GetProperty("url").GetString()));
        }

        foreach (var (token, fileId, status, code) in new[]
        {
            (aliceToken, proof, HttpStatusCode.NotFound, "FORMS_NOTFOUND_004"),
            (platform, alices, HttpStatusCode.NotFound, "FORMS_NOTFOUND_004"),
            (bobToken, invoice, HttpStatusCode.Forbidden, "WORKFLOW_DENIED_101"),
        })
        {
            var (refused, refusedBody) = await OpenAsync(token, fileId);
            Assert.True(refused == status, refusedBody.ToString());
            Assert.Equal(code, refusedBody.GetProperty("code").GetString());
        }

        // 办理时凭自己的待办传，只收本节点可写的字段
        var taskId = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", aliceToken)).Body.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        Assert.Equal("FORMS_DENIED_001", (await UploadAsync(server, aliceToken, $"taskId={taskId}", "invoices")).Body.GetProperty("code").GetString());
        Assert.Equal("WORKFLOW_NOTFOUND_103", (await UploadAsync(server, platform, $"taskId={taskId}", "contract")).Body.GetProperty("code").GetString());
        var contract = await UploadedAsync(server, aliceToken, $"taskId={taskId}", "contract", "contract.pdf");
        async Task<(HttpStatusCode Status, JsonElement Body)> CompleteAsync(JsonObject data)
            => await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:complete", Json(new { outcome = "approved", variables = data.ToJsonString() }), aliceToken);

        // 看不到的凭证挪进自己能填的字段、改动不可写的发票都不行
        Assert.Equal("FORMS_VALIDATION_005", (await CompleteAsync(new JsonObject { ["contract"] = new JsonArray(Attached(proof)) })).Body.GetProperty("code").GetString());
        Assert.Equal("FORMS_DENIED_001", (await CompleteAsync(new JsonObject { ["invoices"] = new JsonArray() })).Body.GetProperty("code").GetString());
        var (completed, completedBody) = await CompleteAsync(new JsonObject { ["contract"] = new JsonArray(Attached(contract)), ["invoices"] = new JsonArray(Attached(invoice)) });
        Assert.True(completed == HttpStatusCode.OK, completedBody.ToString());
        Assert.False(await IsPendingAsync(server, contract));
        Assert.Equal("contract.pdf", (string?)(await FormAsync(aliceToken))["contract"]![0]!["name"]);
    }

    [Fact]
    public async Task Attachments_AreReplacedWhenResubmitted_WithoutDeletingTheOldOnes()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var me = await MeAsync(server, platform);
        var (alice, aliceToken) = await UserAsync(server, platform, "alice");
        await TemplateAsync(server, platform, "expense", ExpenseSchema);
        await PublishAsync(server, platform, ExpenseDefinition(alice, me));
        var version = (await SendAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-leave", null, platform)).Body.GetProperty("version").GetInt32();
        var first = await UploadedAsync(server, platform, $"name=tests-leave&version={version}", "items.proof", "first.pdf");
        var second = await UploadedAsync(server, platform, $"name=tests-leave&version={version}", "items.proof", "second.pdf");
        static JsonObject Row(string item, params JsonNode[] proof) => new() { ["item"] = item, ["proof"] = new JsonArray(proof) };
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", Json(new
        {
            name = "tests-leave",
            version,
            data = new JsonObject { ["reason"] = "Taxi", ["items"] = new JsonArray(Row("One", Attached(first)), Row("Two", Attached(second))) }.ToJsonString(),
        }), platform);
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        var taskId = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", aliceToken)).Body.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:return", Json(new { toStarter = true, comment = "one more" }), aliceToken)).Status);

        // 删掉第一行、留下第二行原来的凭证，再加一行新传的
        var resubmitId = Assert.Single((await SendAsync(server, HttpMethod.Post, "/api/tasks:list", """{"page":{"index":1,"size":50}}""", platform)).Body.GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        var third = await UploadedAsync(server, platform, $"taskId={resubmitId}", "items.proof", "third.pdf");
        var (resubmitted, resubmittedBody) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{resubmitId}:resubmit", Json(new
        {
            variables = new JsonObject { ["items"] = new JsonArray(Row("Two", Attached(second)), Row("Three", Attached(third))) }.ToJsonString(),
        }), platform);
        Assert.True(resubmitted == HttpStatusCode.OK, resubmittedBody.ToString());
        var path = $"/api/approvals/{instance.GetProperty("id").GetString()}";
        var rows = Data((await SendAsync(server, HttpMethod.Get, $"{path}:get-form", null, platform)).Body.GetProperty("form").GetProperty("data").GetString()!)["items"]!.AsArray();
        Assert.Equal(["second.pdf", "third.pdf"], rows.Select(static r => (string?)r!["proof"]![0]!["name"]));

        // 拿掉的附件从单据里打不开了，文件不删
        Assert.Equal("FORMS_NOTFOUND_004", (await SendAsync(server, HttpMethod.Get, $"{path}:presign-attachment?fileId={first}", null, platform)).Body.GetProperty("code").GetString());
        Assert.False(await IsPendingAsync(server, first));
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
        Assert.Equal(HttpStatusCode.NotFound, (await UploadAsync(server, platform, "name=tests-leave&version=1", "invoices")).Status);
        var (bound, boundBody) = await DraftAsync(server, platform, Definition.Replace("ASSIGNEE", me, StringComparison.Ordinal).Replace("STARTER", me, StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.BadRequest, bound);
        Assert.Equal("WORKFLOW_VALIDATION_121", boundBody.GetProperty("code").GetString());
    }
}
