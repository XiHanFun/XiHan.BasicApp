// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Plugins;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 插件的审批业务：示例插件 CrmPlugin 的折扣申请走完宿主的审批
/// </summary>
/// <remarks>
/// 方案 E5.3：提交时插件回调宿主发起审批，发起人是提交的用户；审批详情的单据取插件、单据组件是插件的脚本模块；办理到结论、撤回到中止都回写插件
/// </remarks>
public sealed class PluginApprovalTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-plugin-approval-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task DiscountRequest_IsApprovedThroughTheHost_AndWrittenBackToThePlugin()
    {
        var completions = new ConcurrentQueue<MessageDelivery>();
        var (server, platform, contoso) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Configuration.AddInMemoryCollection(
            [
                new("BasicApp:Files:LocalRootPath", Path.Combine(_root, "files")),
                new("BasicApp:Plugins:CacheDirectory", Path.Combine(_root, "cache")),
                .. CrmPluginPackage.Trust,
            ]);
            builder.Services.AddSingleton(completions).AddMessageHandler<CompletionRecorder>(Topics.WorkflowApprovalCompleted);
        });
        await using var _ = server;
        var (installed, installedBody) = await PluginsTests.InstallAsync(server, platform, await PluginsTests.UploadAsync(server, platform, CrmPluginPackage.Build()), CrmPluginPackage.Grants);
        Assert.True(installed.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, installedBody.GetRawText());
        var id = installedBody.GetProperty("plugin").GetProperty("id").GetString()!;
        var (enabled, enabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:enable", JsonSerializer.Serialize(new { ids = new[] { id } }), platform));
        Assert.True(enabled.StatusCode == HttpStatusCode.OK, enabledBody.GetRawText());

        // 套餐：租户用插件的折扣申请要它的码，插件主体在租户里回调发起审批要回调码
        var enterprise = await EditionsTests.EditionIdAsync(server, platform, "enterprise");
        var (_, edition) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/editions/{enterprise}", token: platform));
        var permissions = edition.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()!).Concat([CrmPluginPackage.DiscountsRead, CrmPluginPackage.DiscountsCreate, PluginsPermissions.PluginApprovalsStart]).Distinct().ToArray();
        var (set, setBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/editions/{enterprise}:set-permissions", JsonSerializer.Serialize(new { permissions }), platform));
        Assert.True(set.StatusCode == HttpStatusCode.OK, setBody.GetRawText());

        // 审批业务进业务目录，单据组件随插件页面描述给前端
        var (_, types) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/workflow-definitions:business-types", token: contoso));
        var business = types.GetProperty("items").EnumerateArray().Single(static t => t.GetProperty("code").GetString() == CrmPluginPackage.DiscountBusiness);
        const string Component = "plugins/crm/approvals/discount/index";
        Assert.Equal(("crm.discounts.business_name", Component), (business.GetProperty("nameKey").GetString(), business.GetProperty("formComponent").GetString()));
        Assert.Equal(["approved", "rejected"], business.GetProperty("outcomes").EnumerateArray().Select(static o => o.GetString()!));
        var (_, views) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/plugin-views", token: contoso));
        var form = Assert.Single(views.GetProperty("plugins")[0].GetProperty("forms").EnumerateArray());
        Assert.Equal((CrmPluginPackage.DiscountBusiness, Component, "/api/plugins/crm/1.0.0/" + CrmPluginPackage.DiscountFormModule), (form.GetProperty("code").GetString(), form.GetProperty("component").GetString(), form.GetProperty("script").GetString()));

        // 提交：插件先校验，再回调宿主以提交人的名义发起审批（缺省定义首次发起时建并发布）
        var (rejected, problem) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/crm-discounts", """{"customer":"Contoso","percent":80}""", contoso));
        Assert.Equal((HttpStatusCode.BadRequest, "CRM_VALIDATION_002"), (rejected.StatusCode, problem.GetProperty("code").GetString()));
        var (submitted, discount) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/crm-discounts", """{"customer":"Contoso","percent":15}""", contoso));
        Assert.True(submitted.StatusCode == HttpStatusCode.Created, discount.GetRawText());
        Assert.Equal("pending", discount.GetProperty("status").GetString());
        var discountId = discount.GetProperty("id").GetString()!;

        // 发起人是提交的用户，不是插件主体：它出现在用户「我发起的」里，单据 ID 是关联 ID
        var (_, me) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: contoso));
        var started = Assert.Single(await ListAsync(server, "approvals", contoso, "list-started"));
        Assert.Equal(("Contoso 15%", "crm.discounts.business_name", discountId), (started.GetProperty("title").GetString(), started.GetProperty("businessNameKey").GetString(), started.GetProperty("correlationId").GetString()));
        var instanceId = started.GetProperty("id").GetString()!;

        // 审批详情：单据取插件的 approval-data，单据组件是插件的脚本模块
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/approvals/{instanceId}", token: contoso));
        Assert.Equal(me.GetProperty("user").GetProperty("id").GetString(), detail.GetProperty("starterId").GetString());
        var document = detail.GetProperty("business");
        Assert.Equal((CrmPluginPackage.DiscountBusiness, Component, discountId), (document.GetProperty("code").GetString(), document.GetProperty("formComponent").GetString(), document.GetProperty("businessId").GetString()));
        var data = JsonElement.Parse(document.GetProperty("data").GetString()!);
        Assert.Equal(("Contoso", 15), (data.GetProperty("customer").GetString(), data.GetProperty("percent").GetInt32()));

        // 管理员办理同意：结束节点回调插件的 approval-outcome，单据随之通过
        var todo = Assert.Single(await ListAsync(server, "tasks", contoso, "list"));
        var (completed, completedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tasks/{todo.GetProperty("id").GetString()}:complete", """{"outcome":"approved"}""", contoso));
        Assert.True(completed.StatusCode == HttpStatusCode.OK, completedBody.GetRawText());
        Assert.Equal("approved", await StatusAsync(server, contoso, discountId));

        // 公开事件：Workflow 把审批业务的顶层实例走到结论转发出去，信封带审批所在的租户
        for (var attempt = 0; attempt < 150 && completions.IsEmpty; attempt++)
        {
            await Task.Delay(100, TestContext.Current.CancellationToken);
        }

        var completion = JsonDocument.Parse(Assert.Single(completions).Envelope.Data).RootElement;
        Assert.Equal((CrmPluginPackage.DiscountBusiness, discountId, instanceId, "approved"), (completion.GetProperty("businessCode").GetString(), completion.GetProperty("businessId").GetString(), completion.GetProperty("instanceId").GetString(), completion.GetProperty("outcome").GetString()));
        Assert.Equal(me.GetProperty("user").GetProperty("id").GetString(), completion.GetProperty("starterId").GetString());

        // 发起人在审批中心撤回：中止回写插件的 approval-aborted，单据置为已撤回
        var (_, second) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/crm-discounts", """{"customer":"Fabrikam","percent":5}""", contoso));
        var secondId = second.GetProperty("id").GetString()!;
        var pending = (await ListAsync(server, "approvals", contoso, "list-started")).Single(static a => a.GetProperty("title").GetString() == "Fabrikam 5%");
        var (withdrawn, withdrawnBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/approvals/{pending.GetProperty("id").GetString()}:withdraw", "{}", contoso));
        Assert.True(withdrawn.StatusCode == HttpStatusCode.OK, withdrawnBody.GetRawText());
        Assert.Equal("withdrawn", await StatusAsync(server, contoso, secondId));

        // 停用：业务从业务目录撤回
        var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:disable", JsonSerializer.Serialize(new { ids = new[] { id } }), platform));
        Assert.True(disabled.StatusCode == HttpStatusCode.OK, disabledBody.GetRawText());
        var (_, after) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/workflow-definitions:business-types", token: contoso));
        Assert.DoesNotContain(after.GetProperty("items").EnumerateArray(), static t => t.GetProperty("code").GetString() == CrmPluginPackage.DiscountBusiness);
    }

    [Fact]
    public async Task ApprovalCallback_PublishedOverHttp_FailsTheLoad()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection(
        [
            new("BasicApp:Files:LocalRootPath", Path.Combine(_root, "files")),
            new("BasicApp:Plugins:CacheDirectory", Path.Combine(_root, "cache")),
            .. CrmPluginPackage.Trust,
        ]));
        await using var _ = server;

        // 单据数据指向发布到 HTTP、要权限码的列表操作：调用方能自己调它（结论回写同理可以伪造），安装看不到操作的发布方式，加载之后才拒
        var package = CrmPluginPackage.Build(static d => d["extends"]!.AsArray().Single(static e => (string?)e!["point"] == "workflow.business")!["operations"]!["data"] = "crm-customers.list");
        var (installed, installedBody) = await PluginsTests.InstallAsync(server, platform, await PluginsTests.UploadAsync(server, platform, package), CrmPluginPackage.Grants);
        Assert.True(installed.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, installedBody.GetRawText());
        var id = installedBody.GetProperty("plugin").GetProperty("id").GetString()!;
        await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:enable", JsonSerializer.Serialize(new { ids = new[] { id } }), platform));
        var (_, status) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/plugins/{id}:status", token: platform));
        Assert.Equal((false, PluginsErrors.ApprovalOperationPublished), (status.GetProperty("isLoaded").GetBoolean(), status.GetProperty("errorCode").GetString()));
    }

    /// <summary>
    /// 记下审批结束的公开事件
    /// </summary>
    private sealed class CompletionRecorder(ConcurrentQueue<MessageDelivery> received) : IMessageHandler
    {
        /// <inheritdoc />
        public ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
        {
            received.Enqueue(delivery);
            return ValueTask.FromResult(Result.Success());
        }
    }

    /// <summary>
    /// 插件里一张折扣申请的状态
    /// </summary>
    private static async Task<string?> StatusAsync(BasicAppTestServer server, string token, string id)
    {
        var (_, list) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/crm-discounts", token: token));
        return list.GetProperty("items").EnumerateArray().Single(d => d.GetProperty("id").GetString() == id).GetProperty("status").GetString();
    }

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string resource, string token, string suffix)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/{resource}:{suffix}", """{"page":{"index":1,"size":50}}""", token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, json.GetRawText());
        return json.GetProperty("items").EnumerateArray().ToList();
    }
}
