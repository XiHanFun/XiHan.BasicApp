// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Plugins.Domain.Packages;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 真插件进程的全程：示例插件 CrmPlugin
/// </summary>
/// <remarks>
/// 方案 E1 的退出条件：安装 → 启用 → HTTP 调用 → 租户隔离 → 套餐门控 → 分组文档出现插件 → 停用后路由与分组都撤回 → 卸载清理；插件的失败按握手的消息目录翻译，页面描述带调用方语言的前端文案
/// </remarks>
public sealed class PluginEndToEndTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-plugin-e2e-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task SamplePlugin_ServesTenants_FollowsTheEdition_JoinsTheDocs_AndLeavesWithoutATrace()
    {
        var (server, platform, contoso) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection(
        [
            new("BasicApp:Files:LocalRootPath", Path.Combine(_root, "files")),
            new("BasicApp:Plugins:CacheDirectory", Path.Combine(_root, "cache")),
            .. CrmPluginPackage.Trust,
        ]));
        await using var _ = server;

        // 安装：示例插件带脚本要批准 ui:script，审批业务要回调宿主的管道能力与发起审批的回调码，装好是停用的；启用即在本节点起插件进程
        var fileId = await PluginsTests.UploadAsync(server, platform, CrmPluginPackage.Build());
        var (installed, installedBody) = await PluginsTests.InstallAsync(server, platform, fileId, CrmPluginPackage.Grants);
        Assert.True(installed.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, installedBody.GetRawText());
        var id = installedBody.GetProperty("plugin").GetProperty("id").GetString()!;
        var (enabled, enabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:enable", JsonSerializer.Serialize(new { ids = new[] { id } }), platform));
        Assert.True(enabled.StatusCode == HttpStatusCode.OK, enabledBody.GetRawText());
        var (_, status) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/plugins/{id}:status", token: platform));
        Assert.True(status.GetProperty("isLoaded").GetBoolean(), status.GetRawText());
        Assert.Equal("Ready", status.GetProperty("state").GetString());

        // 套餐门控：插件码缺省不在任何套餐里，租户管理员（全部权限）也调不了
        Assert.Equal(HttpStatusCode.Forbidden, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/crm-customers", token: contoso))).Response.StatusCode);
        var enterprise = await EditionsTests.EditionIdAsync(server, platform, "enterprise");
        string[] plugin = [CrmPluginPackage.Read, CrmPluginPackage.Create, CrmPluginPackage.Update, CrmPluginPackage.Delete, CrmPluginPackage.DiscountsRead];
        await SetEditionAsync(server, platform, enterprise, add: plugin);

        // HTTP 调用：经宿主的完整管道转交插件进程
        var (created, customer) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/crm-customers", """{"name":"Ada","email":"ada@contoso.test"}""", contoso));
        Assert.True(created.StatusCode == HttpStatusCode.Created, customer.GetRawText());
        var customerId = customer.GetProperty("id").GetString()!;
        var (updated, renamed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/crm-customers/{customerId}", """{"name":"Ada Lovelace","email":"ada@contoso.test"}""", contoso));
        Assert.True(updated.StatusCode == HttpStatusCode.OK, renamed.GetRawText());
        var (listed, list) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/crm-customers", token: contoso));
        Assert.True(listed.StatusCode == HttpStatusCode.OK, list.GetRawText());
        Assert.Equal(["Ada Lovelace"], list.GetProperty("items").EnumerateArray().Select(static c => c.GetProperty("name").GetString()!));

        // 插件的失败按握手带来的消息目录翻译成调用方的语言
        var (rejected, problem) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/crm-customers", """{"name":"  "}""", contoso, acceptLanguage: "zh-CN"));
        Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        Assert.Equal(("CRM_VALIDATION_001", "客户名称不能为空。"), (problem.GetProperty("code").GetString(), problem.GetProperty("detail").GetString()));

        // 租户隔离：另一个租户看不到、也删不掉 contoso 的客户
        var fabrikam = await TenantAsync(server, platform, "fabrikam", enterprise);
        var (_, empty) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/crm-customers", token: fabrikam));
        Assert.Empty(empty.GetProperty("items").EnumerateArray());
        var (missing, missingBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/crm-customers/{customerId}", token: fabrikam));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("CRM_NOTFOUND_001", missingBody.GetProperty("code").GetString());

        // 插件页面：带视图描述与插件操作的路由，前端据此渲染
        var (viewed, views) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/plugin-views", token: contoso));
        Assert.True(viewed.StatusCode == HttpStatusCode.OK, views.GetRawText());
        var crm = Assert.Single(views.GetProperty("plugins").EnumerateArray());
        Assert.Equal((CrmPluginPackage.Name, CrmPluginPackage.ManifestId, "1.0.0"), (crm.GetProperty("name").GetString(), crm.GetProperty("manifestId").GetString(), crm.GetProperty("version").GetString()));
        Assert.Equal(PluginInspector.PluginApi, crm.GetProperty("pluginApi").GetString());
        var pages = crm.GetProperty("pages").EnumerateArray().ToList();
        Assert.Equal(["crm.customers", "crm.board", "crm.discounts"], pages.Select(static p => p.GetProperty("code").GetString()!));
        var page = pages[0];
        Assert.Equal(("crm.customers", "plugins/crm/customers/index", "schema"), (page.GetProperty("code").GetString(), page.GetProperty("component").GetString(), page.GetProperty("viewKind").GetString()));
        Assert.Equal("crm-customers.list", JsonElement.Parse(page.GetProperty("viewJson").GetString()!).GetProperty("list").GetString());
        var board = pages[1];
        Assert.Equal(("crm.board", "plugins/crm/board/index", "script", "/api/plugins/crm/1.0.0/web/board.js"), (board.GetProperty("code").GetString(), board.GetProperty("component").GetString(), board.GetProperty("viewKind").GetString(), board.GetProperty("script").GetString()));
        using (var module = await server.Client.GetAsync(board.GetProperty("script").GetString()))
        {
            Assert.Equal(HttpStatusCode.OK, module.StatusCode);
            Assert.Equal("text/javascript", module.Content.Headers.ContentType?.MediaType);
        }

        Assert.Equal(
            ["crm-activities.list GET /api/crm-activities", "crm-customers.create POST /api/crm-customers", "crm-customers.delete DELETE /api/crm-customers/{id}", "crm-customers.list GET /api/crm-customers", "crm-customers.update PUT /api/crm-customers/{id}", "crm-discounts.create POST /api/crm-discounts", "crm-discounts.list GET /api/crm-discounts"],
            crm.GetProperty("operations").EnumerateArray().Select(static o => $"{o.GetProperty("id").GetString()} {o.GetProperty("method").GetString()} {o.GetProperty("path").GetString()}"));
        Assert.Equal(("Customers", "Name"), (crm.GetProperty("texts").GetProperty("crm.customers.title").GetString(), crm.GetProperty("texts").GetProperty("crm.customers.name").GetString()));
        var (_, chinese) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/plugin-views", token: contoso, acceptLanguage: "zh-CN"));
        Assert.Equal("客户", chinese.GetProperty("plugins")[0].GetProperty("texts").GetProperty("crm.customers.title").GetString());

        // 工作台小组件：标题与说明取插件握手的消息目录、按调用方的语言；取数经插件的操作，按调用方的租户
        var (_, widgets) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/workbench:widgets", token: contoso, acceptLanguage: "zh-CN"));
        var widget = widgets.GetProperty("items").EnumerateArray().Single(static w => w.GetProperty("key").GetString() == CrmPluginPackage.Widget);
        Assert.Equal(("List", "最近的客户", "lucide:contact", 4), (widget.GetProperty("kind").GetString(), widget.GetProperty("title").GetString(), widget.GetProperty("icon").GetString(), widget.GetProperty("span").GetInt32()));
        Assert.Contains("示例客户管理插件", widget.GetProperty("description").GetString(), StringComparison.Ordinal);
        var builtIn = widgets.GetProperty("items").EnumerateArray().First(static w => w.GetProperty("key").GetString() != CrmPluginPackage.Widget);
        Assert.Equal(JsonValueKind.Null, builtIn.GetProperty("title").ValueKind);
        var (counted, count) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/workbench:widget-data?key={CrmPluginPackage.Widget}&days=30&offset=480", token: contoso));
        Assert.True(counted.StatusCode == HttpStatusCode.OK, count.GetRawText());
        Assert.Equal(1, count.GetProperty("value").GetInt64());
        var recent = Assert.Single(count.GetProperty("items").EnumerateArray());
        Assert.Equal((customerId, "Ada Lovelace", "ada@contoso.test", "/plugins/crm/customers"), (recent.GetProperty("id").GetString(), recent.GetProperty("title").GetString(), recent.GetProperty("kind").GetString(), recent.GetProperty("link").GetString()));

        // 最近的客户按加进来的先后倒着排，与名称无关；改名不算新加
        var (_, second) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/crm-customers", """{"name":"Aaron","email":"aaron@contoso.test"}""", contoso));
        async Task<List<string?>> RecentAsync()
        {
            var (_, data) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/workbench:widget-data?key={CrmPluginPackage.Widget}&days=30&offset=480", token: contoso));
            return data.GetProperty("items").EnumerateArray().Select(static i => i.GetProperty("title").GetString()).ToList();
        }

        Assert.Equal(["Aaron", "Ada Lovelace"], await RecentAsync());
        await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/crm-customers/{customerId}", """{"name":"Ada","email":"ada@contoso.test"}""", contoso));
        Assert.Equal(["Aaron", "Ada"], await RecentAsync());
        var (removed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/crm-customers/{second.GetProperty("id").GetString()}", token: contoso));
        Assert.True(removed.IsSuccessStatusCode);
        var (_, none) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/workbench:widget-data?key={CrmPluginPackage.Widget}&days=30&offset=480", token: fabrikam));
        Assert.Equal(0, none.GetProperty("value").GetInt64());

        // 打印数据源：插件的「客户卡片」进数据源目录，模板可以绑它
        var (_, sources) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/print-data-sources", token: platform));
        var card = sources.GetProperty("items").EnumerateArray().Single(static s => s.GetProperty("code").GetString() == CrmPluginPackage.PrintDataSource);
        Assert.Equal("客户卡片", card.GetProperty("name").GetString());
        Assert.Equal(["name", "email", "code"], card.GetProperty("fields").EnumerateArray().Select(static f => f.GetProperty("key").GetString()!));
        var (bound, boundBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/print-templates", JsonSerializer.Serialize(new { templateCode = "crm.customer-card", templateName = "客户卡片", templateJson = """{"schemaVersion":1,"name":"客户卡片","pages":[{"id":"page-1","paper":"A4","elements":[]}]}""", dataSourceCode = CrmPluginPackage.PrintDataSource }), platform));
        Assert.True(bound.StatusCode == HttpStatusCode.Created, boundBody.GetRawText());

        // 权限目录：插件资源的显示名同样取握手带来的消息目录（资源标签），授权穿梭框按它分段
        var (_, catalog) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/permissions?side=tenant", token: platform, acceptLanguage: "zh-CN"));
        var crmRead = catalog.GetProperty("items").EnumerateArray().Single(static i => i.GetProperty("code").GetString() == CrmPluginPackage.Read);
        Assert.Equal(("crm-customers", "客户"), (crmRead.GetProperty("resource").GetString(), crmRead.GetProperty("resourceName").GetString()));

        // 接口文档：插件一组，全量文档的 x-tagGroups 里有它，分组文档只有它的操作；标题取插件的消息目录
        var (_, full) = await DocumentAsync(server, "/openapi.json");
        var group = Assert.Single(full.GetProperty("x-tagGroups").EnumerateArray(), static g => g.GetProperty("name").GetString() == "CRM");
        Assert.Equal(["crm-activities", "crm-customers", "crm-discounts"], group.GetProperty("tags").EnumerateArray().Select(static t => t.GetString()!));
        var (grouped, document) = await DocumentAsync(server, "/openapi/crm.json");
        Assert.Equal(HttpStatusCode.OK, grouped.StatusCode);
        Assert.Equal("CRM", document.GetProperty("info").GetProperty("title").GetString());
        Assert.Equal(["/api/crm-activities", "/api/crm-customers", "/api/crm-customers/{id}", "/api/crm-discounts"], document.GetProperty("paths").EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal));

        // 套餐收回插件码：租户立即用不了，小组件随之看不到
        await SetEditionAsync(server, platform, enterprise, remove: plugin);
        Assert.Equal(HttpStatusCode.Forbidden, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/crm-customers", token: contoso))).Response.StatusCode);
        var (_, gated) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/workbench:widgets", token: contoso));
        Assert.DoesNotContain(gated.GetProperty("items").EnumerateArray(), static w => w.GetProperty("key").GetString() == CrmPluginPackage.Widget);
        Assert.Equal(HttpStatusCode.Forbidden, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/workbench:widget-data?key={CrmPluginPackage.Widget}", token: contoso))).Response.StatusCode);

        // 停用：路由、分组文档与插件页面一起撤回
        var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:disable", JsonSerializer.Serialize(new { ids = new[] { id } }), platform));
        Assert.True(disabled.StatusCode == HttpStatusCode.OK, disabledBody.GetRawText());
        Assert.Equal(HttpStatusCode.NotFound, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/crm-customers", token: contoso))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DocumentAsync(server, "/openapi/crm.json")).Response.StatusCode);
        Assert.DoesNotContain((await DocumentAsync(server, "/openapi.json")).Body.GetProperty("x-tagGroups").EnumerateArray(), static g => g.GetProperty("name").GetString() == "CRM");
        var (_, hidden) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/plugin-views", token: contoso));
        Assert.Empty(hidden.GetProperty("plugins").EnumerateArray());
        var (_, withdrawn) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/print-data-sources", token: platform));
        Assert.DoesNotContain(withdrawn.GetProperty("items").EnumerateArray(), static s => s.GetProperty("code").GetString() == CrmPluginPackage.PrintDataSource);

        // 卸载：安装记录与包都不在，同一个包可以再装
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/plugins?ids={id}", token: platform));
        Assert.True(deleted.StatusCode == HttpStatusCode.OK && deletedBody.GetProperty("failed").GetArrayLength() == 0, deletedBody.GetRawText());
        Assert.Equal(HttpStatusCode.NotFound, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/plugins/{id}", token: platform))).Response.StatusCode);
        var (again, againBody) = await PluginsTests.InstallAsync(server, platform, await PluginsTests.UploadAsync(server, platform, CrmPluginPackage.Build()), CrmPluginPackage.Grants);
        Assert.True(again.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, againBody.GetRawText());
    }

    /// <summary>
    /// 给套餐加上或去掉一批权限码
    /// </summary>
    private static async Task SetEditionAsync(BasicAppTestServer server, string platform, string edition, string[]? add = null, string[]? remove = null)
    {
        var (_, current) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/editions/{edition}", token: platform));
        var permissions = current.GetProperty("permissions").EnumerateArray().Select(static p => p.GetString()!).Except(remove ?? []).Concat(add ?? []).Distinct().ToArray();
        var (set, setBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/editions/{edition}:set-permissions", JsonSerializer.Serialize(new { permissions }), platform));
        Assert.True(set.StatusCode == HttpStatusCode.OK, setBody.GetRawText());
    }

    /// <summary>
    /// 开通一个租户并以它的管理员登录
    /// </summary>
    private static async Task<string> TenantAsync(BasicAppTestServer server, string platform, string tenantId, string edition)
    {
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", JsonSerializer.Serialize(new { tenantId, name = tenantId, editionId = edition }), platform));
        Assert.True(created.StatusCode == HttpStatusCode.Created, createdBody.GetRawText());
        var (initialized, initializedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{createdBody.GetProperty("id").GetString()}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", platform));
        Assert.True(initialized.StatusCode == HttpStatusCode.OK, initializedBody.GetRawText());
        return (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", tenantId)).GetProperty("accessToken").GetString()!;
    }

    /// <summary>
    /// 取一份英文的接口文档
    /// </summary>
    private static Task<(HttpResponseMessage Response, JsonElement Body)> DocumentAsync(BasicAppTestServer server, string path)
        => server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, path, acceptLanguage: "en-US"));
}
