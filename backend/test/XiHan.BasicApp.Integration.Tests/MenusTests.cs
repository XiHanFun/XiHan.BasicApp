// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Access;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证菜单管理的页面节点、运营节点与按种类下发
/// </summary>
/// <remarks>
/// 页面节点来自页面登记（只调展示、改过即定制、种子不覆盖、可恢复），运营建目录与外链（目录可以一层层套、不能成环），<c>auth.permissions</c> 按种类下发（目录分组、外链、隐藏页面），
/// 删除只针对运营节点，租户主体碰不到；工作台模块可经 <c>BasicApp:Modules:Workbench:Enabled</c> 关掉
/// </remarks>
public sealed class MenusTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static List<string?> Codes(JsonElement items) => items.EnumerateArray().Select(static m => m.GetProperty("code").GetString()).ToList();

    private static JsonElement Node(JsonElement items, string code) => items.EnumerateArray().Single(m => m.GetProperty("code").GetString() == code);

    [Fact]
    public async Task Pages_CanBeCustomizedAndReset_OperatorNodes_ShapeTheMenu()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // 整棵树：两侧的页面节点都在（含租户侧的部门、岗位、我的订阅），工作台排在最前，其余页面按登记挂在内置目录下（三层：平台管理 › 系统权限 › 页面）
        var (list, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(
            "workbench.dashboard, "
            + "custom.ai-center[ai.providers, ai.assistants, ai.prompts, ai.knowledge-documents, ai.mcp-servers], "
            + "custom.workflow-center[workflow.launch, workflow.approvals, workflow.definitions, workflow.instances, forms.templates, workflow.statistics], "
            + "custom.integration-center[notification.email-configs, notification.sms-configs, custom.push-service[notification.bot-configs, notification.telegram-bots, notification.telegram-chat-bindings, notification.telegram-relay-rules], custom.open-api[openplatform.oauth-apps, auditing.open-api-logs, identity.api-credentials, openplatform.inbound-webhooks, openplatform.webhook-subscriptions, openplatform.webhook-deliveries]], "
            + "custom.message-center[notification.inbox, notification.notifications, notification.templates, notification.messages, chat.conversations, chat.audit], "
            + "custom.tenant-management[tenancy.tenants, tenancy.editions, tenancy.subscription], "
            + "custom.system-management["
            + "custom.system-permission[organization.departments, organization.positions, identity.users, access.sub-accounts, identity.external-parties, access.roles, access.permissions, access.delegations, access.policies, access.constraint-rules, access.field-security, access.menus, access.step-up-rules], "
            + "custom.system-settings[settings.configs, settings.dicts, settings.numbering-rules, settings.site], "
            + "custom.system-services[maintenance.jobs, maintenance.caches, maintenance.versions, maintenance.migrations, plugins.installed], "
            + "custom.system-monitor[maintenance.server, identity.online-users], "
            + "custom.system-logs[auditing.login-logs, auditing.access-logs, auditing.operation-logs, auditing.exception-logs, auditing.diff-logs, auditing.permission-change-logs, auditing.condition-hits, auditing.outbound-call-logs, auditing.traces], "
            + "custom.file-services[files.library, files.storage-configs, files.export-center], "
            + "custom.print-services[printing.print-templates], "
            + "custom.report-development[reporting.reports, reporting.report-center, reporting.screens], "
            + "custom.online-dev[codegeneration.code-gen]], "
            + "custom.plugin-apps, "
            + "custom.about[about.project, custom.about-docs, custom.about-github, custom.about-gitee]",
            MenuTrees.Outline(listBody.GetProperty("items")));
        var roles = MenuTrees.Find(listBody.GetProperty("items"), "access.roles");
        var rolesId = roles.GetProperty("id").GetString()!;
        var usersId = MenuTrees.Find(listBody.GetProperty("items"), "identity.users").GetProperty("id").GetString()!;
        Assert.False(roles.GetProperty("isCustomized").GetBoolean());
        var permissionDirectory = MenuTrees.Find(listBody.GetProperty("items"), "custom.system-permission");
        Assert.Equal("custom", permissionDirectory.GetProperty("package").GetString());
        Assert.Equal("menu.system_permission", permissionDirectory.GetProperty("titleKey").GetString());
        Assert.Equal(permissionDirectory.GetProperty("id").GetString(), roles.GetProperty("parentId").GetString());

        // 新建目录：编码存为 custom.<名>、重复冲突；上级须是目录（挂到页面下即拒绝）；页面不能新建
        var (directory, directoryBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Directory","code":"system","title":"System","icon":"lucide:settings","order":150}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, directory.StatusCode);
        Assert.Equal("custom.system", directoryBody.GetProperty("code").GetString());
        var directoryId = directoryBody.GetProperty("id").GetString()!;
        var (duplicate, duplicateBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Directory","code":"system","title":"Again"}""", superadmin));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("ACCESS_CONFLICT_003", duplicateBody.GetProperty("code").GetString());
        var (underPage, underPageBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Directory","code":"inner","title":"Inner","parentId":"{{rolesId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, underPage.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_006", underPageBody.GetProperty("code").GetString());
        var (page, pageBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Page","code":"fake","title":"Fake"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, page.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_008", pageBody.GetProperty("code").GetString());

        // 新建外链：挂在目录下；地址须是 http / https；权限码须在目录里
        var (link, linkBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Link","code":"docs","title":"Docs","externalUrl":"https://docs.xihanfun.com","parentId":"{{directoryId}}","order":10}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, link.StatusCode);
        var linkId = linkBody.GetProperty("id").GetString()!;
        var (badUrl, badUrlBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Link","code":"evil","title":"Evil","externalUrl":"javascript:alert(1)"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, badUrl.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_007", badUrlBody.GetProperty("code").GetString());
        var (badPermission, badPermissionBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Link","code":"gated","title":"Gated","externalUrl":"https://example.com","permission":"nope.things.read"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, badPermission.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_001", badPermissionBody.GetProperty("code").GetString());

        // 页面节点只调展示：改名、换图标、挪进目录、开缓存 → 标为已定制；给权限或外链即拒绝
        var (moved, movedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{rolesId}", $$"""{"title":"Roles & grants","icon":"lucide:shield-check","order":5,"parentId":"{{directoryId}}","isVisible":true,"keepAlive":true}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.True(movedBody.GetProperty("isCustomized").GetBoolean());
        Assert.Equal("access.roles.read", movedBody.GetProperty("permission").GetString());
        var (managed, managedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{rolesId}", """{"order":5,"permission":"identity.users.read"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, managed.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_008", managedBody.GetProperty("code").GetString());
        var (hidden, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{usersId}", """{"order":100,"isVisible":false}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);

        // auth.permissions：目录成组（子节点按排序）、外链带地址、隐藏页面照常下发并标 hidden（仍可直接访问），页面码不含运营节点
        var (permissions, permissionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);
        var menus = permissionsBody.GetProperty("menus");
        // 顶层按排序：工作台 0、AI 中心 100、没写上级的用户页 100（同序按编码）、运营建的 custom.system 150、流程中心 200 …
        Assert.Equal(["workbench.dashboard", "custom.ai-center", "identity.users", "custom.system", "custom.workflow-center", "custom.integration-center", "custom.message-center", "custom.tenant-management", "custom.system-management", "custom.about"], Codes(menus));
        Assert.True(MenuTrees.Find(menus, "identity.users").GetProperty("hidden").GetBoolean());
        Assert.Equal(["identity.external-parties", "access.permissions", "access.delegations", "access.policies", "access.constraint-rules", "access.field-security", "access.menus", "access.step-up-rules"], Codes(MenuTrees.Find(menus, "custom.system-permission").GetProperty("children")));
        var system = Node(menus, "custom.system");
        Assert.Equal("Directory", system.GetProperty("kind").GetString());
        Assert.Equal("System", system.GetProperty("title").GetString());
        Assert.Equal(["access.roles", "custom.docs"], Codes(system.GetProperty("children")));
        var movedNode = Node(system.GetProperty("children"), "access.roles");
        Assert.Equal("Roles & grants", movedNode.GetProperty("title").GetString());
        Assert.True(movedNode.GetProperty("keepAlive").GetBoolean());
        Assert.Equal("/access/roles", movedNode.GetProperty("route").GetString());
        var docs = Node(system.GetProperty("children"), "custom.docs");
        Assert.Equal("Link", docs.GetProperty("kind").GetString());
        Assert.Equal("https://docs.xihanfun.com", docs.GetProperty("externalUrl").GetString());
        Assert.Equal(string.Empty, docs.GetProperty("route").GetString());
        var pages = permissionsBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()).ToList();
        Assert.Contains("identity.users", pages);
        Assert.Contains("access.roles", pages);
        Assert.DoesNotContain("custom.system", pages);

        // 空目录不下发
        var (empty, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Directory","code":"empty","title":"Empty"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, empty.StatusCode);
        var (again, againBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.DoesNotContain("custom.empty", Codes(againBody.GetProperty("menus")));

        // 种子再跑：定制过的展示不被覆盖，运营节点不被删
        await server.RunSeedersAsync();
        var (afterSeed, afterSeedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/menus/{rolesId}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, afterSeed.StatusCode);
        Assert.Equal(directoryId, afterSeedBody.GetProperty("parentId").GetString());
        Assert.Equal("Roles & grants", afterSeedBody.GetProperty("title").GetString());
        Assert.Equal(5, afterSeedBody.GetProperty("order").GetInt32());
        var (linkAfterSeed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/menus/{linkId}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, linkAfterSeed.StatusCode);

        // 恢复默认：回到登记的值；运营节点没有默认值
        var (reset, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{rolesId}:reset", "{}", superadmin));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False(resetBody.GetProperty("isCustomized").GetBoolean());
        Assert.Equal(permissionDirectory.GetProperty("id").GetString(), resetBody.GetProperty("parentId").GetString());
        Assert.Equal(JsonValueKind.Null, resetBody.GetProperty("title").ValueKind);
        Assert.Equal("lucide:shield", resetBody.GetProperty("icon").GetString());
        Assert.Equal(200, resetBody.GetProperty("order").GetInt32());
        Assert.False(resetBody.GetProperty("keepAlive").GetBoolean());
        var (resetCustom, resetCustomBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{linkId}:reset", "{}", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, resetCustom.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_010", resetCustomBody.GetProperty("code").GetString());

        // 删除：页面节点、还有子节点的目录逐项拒绝，不存在 404；先删外链再删目录即可
        var (refused, refusedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/menus?ids={directoryId}&ids={rolesId}&ids={Guid.NewGuid()}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Empty(refusedBody.GetProperty("succeeded").EnumerateArray());
        Assert.Equal(["ACCESS_CONFLICT_005", "ACCESS_CONFLICT_004", "ACCESS_NOTFOUND_004"], refusedBody.GetProperty("failed").EnumerateArray().Select(static f => f.GetProperty("code").GetString()).ToList());
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/menus?ids={linkId}&ids={directoryId}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(2, deletedBody.GetProperty("succeeded").GetArrayLength());

        // 租户主体碰不到菜单管理（平台侧权限）
        var (tenantSide, tenantSideBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: TestTokens.Issue("alice", "acme", "admin")));
        Assert.Equal(HttpStatusCode.Forbidden, tenantSide.StatusCode);
        Assert.Equal("SECURITY_DENIED_004", tenantSideBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Directories_Nest_AndCannotMoveIntoTheirOwnSubtree()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var rolesId = MenuTrees.Find(listBody.GetProperty("items"), "access.roles").GetProperty("id").GetString()!;

        // 三层目录一层套一层，页面挂在最里层，外链挂在第二层
        var (outer, outerBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Directory","code":"outer","title":"Outer","order":150}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, outer.StatusCode);
        var outerId = outerBody.GetProperty("id").GetString()!;
        var (middle, middleBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Directory","code":"middle","title":"Middle","parentId":"{{outerId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, middle.StatusCode);
        Assert.Equal(outerId, middleBody.GetProperty("parentId").GetString());
        var middleId = middleBody.GetProperty("id").GetString()!;
        var (inner, innerBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Directory","code":"inner","title":"Inner","parentId":"{{middleId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, inner.StatusCode);
        var innerId = innerBody.GetProperty("id").GetString()!;
        var (link, linkBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Link","code":"handbook","title":"Handbook","externalUrl":"https://docs.xihanfun.com","parentId":"{{middleId}}","order":10}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, link.StatusCode);
        var linkId = linkBody.GetProperty("id").GetString()!;
        var (moved, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{rolesId}", $$"""{"order":200,"parentId":"{{innerId}}","isVisible":true}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);

        // 菜单管理页的整棵树与 auth.permissions 的菜单树都按层下发
        var (_, treeBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        Assert.Equal(["custom.middle"], Codes(Node(treeBody.GetProperty("items"), "custom.outer").GetProperty("children")));
        var (_, permissionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        var outerNode = Node(permissionsBody.GetProperty("menus"), "custom.outer");
        Assert.Equal(["custom.middle"], Codes(outerNode.GetProperty("children")));
        var middleNode = Node(outerNode.GetProperty("children"), "custom.middle");
        Assert.Equal("Directory", middleNode.GetProperty("kind").GetString());
        Assert.Equal(["custom.inner", "custom.handbook"], Codes(middleNode.GetProperty("children")));
        Assert.Equal(["access.roles"], Codes(Node(middleNode.GetProperty("children"), "custom.inner").GetProperty("children")));
        Assert.DoesNotContain("access.roles", Codes(permissionsBody.GetProperty("menus")));
        Assert.Contains("access.roles", permissionsBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));

        // 里外都没有可下发子节点的目录，连同只装着它的外层一并不下发
        var (hollow, hollowBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Directory","code":"hollow","title":"Hollow"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, hollow.StatusCode);
        var hollowId = hollowBody.GetProperty("id").GetString()!;
        var (hollowChild, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Directory","code":"hollow-child","title":"Hollow child","parentId":"{{hollowId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, hollowChild.StatusCode);
        var (_, afterHollow) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.DoesNotContain("custom.hollow", Codes(afterHollow.GetProperty("menus")));

        // 成环：目录不能挂到自己、自己的子目录或更深的下级目录下
        foreach (var target in new[] { outerId, middleId, innerId })
        {
            var (cycle, cycleBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{outerId}", $$"""{"title":"Outer","order":150,"parentId":"{{target}}","isVisible":true}""", superadmin));
            Assert.Equal(HttpStatusCode.BadRequest, cycle.StatusCode);
            Assert.Equal("ACCESS_VALIDATION_006", cycleBody.GetProperty("code").GetString());
        }

        // 上级须是目录：外链、不存在的节点都不行
        var (underLink, underLinkBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{innerId}", $$"""{"title":"Inner","order":0,"parentId":"{{linkId}}","isVisible":true}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, underLink.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_006", underLinkBody.GetProperty("code").GetString());
        var (underNothing, underNothingBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Directory","code":"orphan","title":"Orphan","parentId":"{{Guid.NewGuid()}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, underNothing.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_006", underNothingBody.GetProperty("code").GetString());

        // 子目录挪到顶层之后，原来的外层可以反过来挂到它下面；这时再把它挂回去就成环
        var (lifted, liftedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{middleId}", """{"title":"Middle","order":160,"isVisible":true}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, lifted.StatusCode);
        Assert.Equal(JsonValueKind.Null, liftedBody.GetProperty("parentId").ValueKind);
        var (swapped, swappedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{outerId}", $$"""{"title":"Outer","order":150,"parentId":"{{middleId}}","isVisible":true}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, swapped.StatusCode);
        Assert.Equal(middleId, swappedBody.GetProperty("parentId").GetString());
        var (back, backBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{middleId}", $$"""{"title":"Middle","order":160,"parentId":"{{outerId}}","isVisible":true}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, back.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_006", backBody.GetProperty("code").GetString());

        // 停用外层目录：整棵子树（里层目录、页面）都不下发
        var (disabled, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{middleId}:set-status", """{"status":"Disabled"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        var (_, afterDisable) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.DoesNotContain("custom.middle", Codes(afterDisable.GetProperty("menus")));
        Assert.DoesNotContain("access.roles", afterDisable.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));

        // 删除：还有子目录的目录拒绝，从里往外删即可
        var (refused, refusedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/menus?ids={hollowId}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, refused.StatusCode);
        Assert.Equal(["ACCESS_CONFLICT_005"], refusedBody.GetProperty("failed").EnumerateArray().Select(static f => f.GetProperty("code").GetString()).ToList());
    }

    [Fact]
    public async Task HelpCenter_IsWrittenOnce_AndTheOperatorsChangesStay()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // 目录、关于页、官方文档（内嵌）与两个外链：目录、内嵌与外链是运营节点（标题走文案键），关于页不要权限
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var directory = Node(listBody.GetProperty("items"), "custom.about");
        var directoryId = directory.GetProperty("id").GetString()!;
        Assert.Equal("Directory", directory.GetProperty("kind").GetString());
        Assert.Equal("custom", directory.GetProperty("package").GetString());
        Assert.Equal("menu.about", directory.GetProperty("titleKey").GetString());
        Assert.Equal(JsonValueKind.Null, directory.GetProperty("title").ValueKind);
        Assert.Equal("lucide:info", directory.GetProperty("icon").GetString());
        Assert.Equal(1100, directory.GetProperty("order").GetInt32());
        Assert.Equal(["about.project", "custom.about-docs", "custom.about-github", "custom.about-gitee"], Codes(directory.GetProperty("children")));
        var project = Node(directory.GetProperty("children"), "about.project");
        var projectId = project.GetProperty("id").GetString()!;
        Assert.Equal("Page", project.GetProperty("kind").GetString());
        Assert.Equal("/about/project", project.GetProperty("route").GetString());
        Assert.Equal("about/project/index", project.GetProperty("component").GetString());
        Assert.Equal("menu.about_project", project.GetProperty("titleKey").GetString());
        Assert.Equal(JsonValueKind.Null, project.GetProperty("permission").ValueKind);
        Assert.Equal(directoryId, project.GetProperty("parentId").GetString());
        var docs = Node(directory.GetProperty("children"), "custom.about-docs");
        var docsId = docs.GetProperty("id").GetString()!;
        Assert.Equal(("Embed", "/embed/about-docs", "https://basicapp.docs.xihanfun.com/"), (docs.GetProperty("kind").GetString(), docs.GetProperty("route").GetString(), docs.GetProperty("externalUrl").GetString()));
        Assert.Equal("https://github.com/XiHanFun/XiHan.BasicApp", Node(directory.GetProperty("children"), "custom.about-github").GetProperty("externalUrl").GetString());
        Assert.Equal("https://gitee.com/XiHanFun/XiHan.BasicApp", Node(directory.GetProperty("children"), "custom.about-gitee").GetProperty("externalUrl").GetString());

        // 两侧都下发：关于页不要权限，租户主体也看得见
        var (_, tenantBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: TestTokens.Issue("alice", "acme", "viewer")));
        var tenantDirectory = Node(tenantBody.GetProperty("menus"), "custom.about");
        Assert.Equal(["about.project", "custom.about-docs", "custom.about-github", "custom.about-gitee"], Codes(tenantDirectory.GetProperty("children")));
        Assert.Contains("about.project", tenantBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));

        // 运营改过的留着：目录改名（标题留空也行，走文案键），官方文档改地址，删掉的外链不补；关于页没定制时跟着登记的目录
        var (renamed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{directoryId}", """{"title":"Help","icon":"lucide:life-buoy","order":5}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, renamed.StatusCode);
        var (repointed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{docsId}", $$"""{"parentId":"{{directoryId}}","order":1120,"externalUrl":"https://example.com/docs"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, repointed.StatusCode);
        var githubId = Node(directory.GetProperty("children"), "custom.about-github").GetProperty("id").GetString()!;
        var (removed, removedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/menus?ids={githubId}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(1, removedBody.GetProperty("succeeded").GetArrayLength());

        await server.RunSeedersAsync();
        var (_, afterSeed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var seededDirectory = Node(afterSeed.GetProperty("items"), "custom.about");
        Assert.Equal("Help", seededDirectory.GetProperty("title").GetString());
        Assert.Equal("lucide:life-buoy", seededDirectory.GetProperty("icon").GetString());
        Assert.Equal(5, seededDirectory.GetProperty("order").GetInt32());
        Assert.Equal(["about.project", "custom.about-docs", "custom.about-gitee"], Codes(seededDirectory.GetProperty("children")));
        Assert.Equal("https://example.com/docs", Node(seededDirectory.GetProperty("children"), "custom.about-docs").GetProperty("externalUrl").GetString());

        // 标题留空即回到文案键；真正运营建的节点标题仍必填
        var (cleared, clearedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{directoryId}", """{"icon":"lucide:info","order":1100}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(JsonValueKind.Null, clearedBody.GetProperty("title").ValueKind);
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Directory","code":"plain","title":"Plain"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var (untitled, untitledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{createdBody.GetProperty("id").GetString()}", """{"order":0}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, untitled.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_009", untitledBody.GetProperty("code").GetString());

        // 关于页挪到顶层算定制，种子不挪回；恢复默认回到登记的目录
        var (moved, movedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{projectId}", """{"order":1110}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        Assert.Equal(JsonValueKind.Null, movedBody.GetProperty("parentId").ValueKind);
        await server.RunSeedersAsync();
        var (_, stayed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/menus/{projectId}", token: superadmin));
        Assert.Equal(JsonValueKind.Null, stayed.GetProperty("parentId").ValueKind);
        var (reset, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{projectId}:reset", "{}", superadmin));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.Equal(directoryId, resetBody.GetProperty("parentId").GetString());
    }

    [Fact]
    public async Task HelpCenter_ThePageStaysAtTheTopLevel_WhenTheDirectoryIsDeleted()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var directory = Node(listBody.GetProperty("items"), "custom.about");
        var children = directory.GetProperty("children");
        var projectId = Node(children, "about.project").GetProperty("id").GetString()!;

        // 目录下还有节点时删不掉：页面挪到顶层、官方文档与外链删掉，目录才删得掉
        var (moved, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{projectId}", """{"order":1110}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        string[] ids = [.. children.EnumerateArray().Where(static c => c.GetProperty("kind").GetString() != "Page").Select(static c => c.GetProperty("id").GetString()!), directory.GetProperty("id").GetString()!];
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/menus?{string.Join('&', ids.Select(static id => $"ids={id}"))}", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);
        Assert.Equal(4, deletedBody.GetProperty("succeeded").GetArrayLength());

        // 种子再跑不补；恢复默认时目录已不在，页面留在顶层
        await server.RunSeedersAsync();
        var (_, afterSeed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var codes = Codes(afterSeed.GetProperty("items"));
        Assert.DoesNotContain("custom.about", codes);
        Assert.Contains("about.project", codes);
        var (reset, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{projectId}:reset", "{}", superadmin));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.Equal(JsonValueKind.Null, resetBody.GetProperty("parentId").ValueKind);
    }

    [Fact]
    public async Task Status_DisabledNodes_AreNotDelivered_AndSurviveTheSeeder_UntilReset()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var roles = MenuTrees.Find(listBody.GetProperty("items"), "access.roles");
        var rolesId = roles.GetProperty("id").GetString()!;
        Assert.Equal("Active", roles.GetProperty("status").GetString());

        // 停用页面：标为已定制，菜单管理里照常列出，auth.permissions 的菜单树与页面码都不再有它
        var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{rolesId}:set-status", """{"status":"Disabled"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        Assert.Equal("Disabled", disabledBody.GetProperty("status").GetString());
        Assert.True(disabledBody.GetProperty("isCustomized").GetBoolean());
        var (_, afterDisable) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.DoesNotContain("access.roles", Codes(MenuTrees.Find(afterDisable.GetProperty("menus"), "custom.system-permission").GetProperty("children")));
        Assert.DoesNotContain("access.roles", afterDisable.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));
        var (_, stillListed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        Assert.Equal("Disabled", MenuTrees.Find(stillListed.GetProperty("items"), "access.roles").GetProperty("status").GetString());

        // 种子再跑不覆盖运营的停用
        await server.RunSeedersAsync();
        var (_, afterSeed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/menus/{rolesId}", token: superadmin));
        Assert.Equal("Disabled", afterSeed.GetProperty("status").GetString());

        // 恢复默认即重新启用
        var (reset, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{rolesId}:reset", "{}", superadmin));
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.Equal("Active", resetBody.GetProperty("status").GetString());
        Assert.False(resetBody.GetProperty("isCustomized").GetBoolean());
        var (_, afterReset) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Contains("access.roles", Codes(MenuTrees.Find(afterReset.GetProperty("menus"), "custom.system-permission").GetProperty("children")));

        // 新建时可直接停用；停用的目录连同子树不下发，启用即恢复；状态没变不算定制
        var (directory, directoryBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Directory","code":"ops","title":"Ops","status":"Disabled"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, directory.StatusCode);
        Assert.Equal("Disabled", directoryBody.GetProperty("status").GetString());
        var directoryId = directoryBody.GetProperty("id").GetString()!;
        var (link, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", $$"""{"kind":"Link","code":"ops-docs","title":"Docs","externalUrl":"https://docs.xihanfun.com","parentId":"{{directoryId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, link.StatusCode);
        var (_, whileDisabled) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.DoesNotContain("custom.ops", Codes(whileDisabled.GetProperty("menus")));
        Assert.DoesNotContain("custom.ops-docs", Codes(whileDisabled.GetProperty("menus")));
        var (enabled, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{directoryId}:set-status", """{"status":"Active"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        var (_, afterEnable) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(["custom.ops-docs"], Codes(Node(afterEnable.GetProperty("menus"), "custom.ops").GetProperty("children")));
        var (_, unchanged) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{rolesId}:set-status", """{"status":"Active"}""", superadmin));
        Assert.False(unchanged.GetProperty("isCustomized").GetBoolean());

        // 不存在的节点 404；租户主体碰不到
        var (missing, missingBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{Guid.NewGuid()}:set-status", """{"status":"Disabled"}""", superadmin));
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("ACCESS_NOTFOUND_004", missingBody.GetProperty("code").GetString());
        var (tenantSide, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{rolesId}:set-status", """{"status":"Disabled"}""", TestTokens.Issue("alice", "acme", "admin")));
        Assert.Equal(HttpStatusCode.Forbidden, tenantSide.StatusCode);
    }

    [Fact]
    public async Task Affix_DefaultsFromTheRegistration_IsKeptWhenCustomized_AndRestoredByReset()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // 工作台登记为固定，其余页面不固定；菜单树照此下发
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var dashboard = MenuTrees.Find(listBody.GetProperty("items"), "workbench.dashboard");
        var dashboardId = dashboard.GetProperty("id").GetString()!;
        Assert.True(dashboard.GetProperty("isAffix").GetBoolean());
        Assert.False(MenuTrees.Find(listBody.GetProperty("items"), "access.roles").GetProperty("isAffix").GetBoolean());
        var (_, delivered) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.True(MenuTrees.Find(delivered.GetProperty("menus"), "workbench.dashboard").GetProperty("affix").GetBoolean());

        // 运营取消固定即为定制，种子再跑不改回；恢复默认取回登记的固定
        var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{dashboardId}", """{"isAffix":false}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.False(updatedBody.GetProperty("isAffix").GetBoolean());
        Assert.True(updatedBody.GetProperty("isCustomized").GetBoolean());
        await server.RunSeedersAsync();
        var (_, afterSeed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/menus/{dashboardId}", token: superadmin));
        Assert.False(afterSeed.GetProperty("isAffix").GetBoolean());
        var (_, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{dashboardId}:reset", "{}", superadmin));
        Assert.True(resetBody.GetProperty("isAffix").GetBoolean());
        Assert.False(resetBody.GetProperty("isCustomized").GetBoolean());
    }

    [Fact]
    public async Task PageDefaults_ForVisibleKeepAliveAndStatus_ComeFromTheRegistration_AndTheOperatorsChangesStay()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddPageCatalog("demo",
        [
            new PageDescriptor("demo.quiet", "/demo/quiet", "demo.quiet.title", visible: false, keepAlive: true),
            new PageDescriptor("demo.off", "/demo/off", "demo.off.title", enabled: false),
        ]));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // 登记为隐藏、缓存的照此下发；登记为停用的不下发，菜单管理里照常列出，都不算定制
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var quiet = Node(listBody.GetProperty("items"), "demo.quiet");
        Assert.Equal((false, true, "Active", false), (quiet.GetProperty("isVisible").GetBoolean(), quiet.GetProperty("keepAlive").GetBoolean(), quiet.GetProperty("status").GetString(), quiet.GetProperty("isCustomized").GetBoolean()));
        var off = Node(listBody.GetProperty("items"), "demo.off");
        Assert.Equal((true, false, "Disabled", false), (off.GetProperty("isVisible").GetBoolean(), off.GetProperty("keepAlive").GetBoolean(), off.GetProperty("status").GetString(), off.GetProperty("isCustomized").GetBoolean()));
        var (_, delivered) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.True(Node(delivered.GetProperty("menus"), "demo.quiet").GetProperty("hidden").GetBoolean());
        Assert.DoesNotContain("demo.off", Codes(delivered.GetProperty("menus")));

        // 运营启用后种子再跑不改回；恢复默认取回登记的停用
        var offId = off.GetProperty("id").GetString()!;
        var (enabled, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{offId}:set-status", """{"status":"Active"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, enabled.StatusCode);
        await server.RunSeedersAsync();
        var (_, afterSeed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Contains("demo.off", Codes(afterSeed.GetProperty("menus")));
        var (_, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{offId}:reset", "{}", superadmin));
        Assert.Equal(("Disabled", false), (resetBody.GetProperty("status").GetString(), resetBody.GetProperty("isCustomized").GetBoolean()));
    }

    [Fact]
    public void BuiltInNodes_AreWrittenWithEveryFieldOfTheirDefinition()
    {
        var (id, parentId) = (Guid.NewGuid(), Guid.NewGuid());
        var row = MenuService.FromBuiltIn(id, new BuiltInMenu("custom.demo", MenuKind.Embed, "menu.demo", "lucide:box", 7, ParentCode: "custom.parent", ExternalUrl: "https://example.com", Permission: "access.roles.read", IsVisible: false, KeepAlive: true, IsAffix: true, Status: MenuStatus.Disabled, Badge: new MenuBadge("new", "brand", dot: true)), parentId);

        Assert.Equal((id, "custom.demo", MenuKind.Embed, "menu.demo", "lucide:box", 7), (row.Id, row.Code, row.Kind, row.TitleKey, row.Icon, row.Order));
        Assert.Equal((parentId, "https://example.com", "access.roles.read"), (row.ParentId, row.ExternalUrl, row.Permission));
        Assert.Equal((false, true, true, MenuStatus.Disabled), (row.IsVisible, row.KeepAlive, row.IsAffix, row.Status));
        Assert.Equal(("new", "brand", true), (row.Badge, row.BadgeType, row.BadgeDot));
        Assert.Equal(MenuService.EmbedRoute("custom.demo"), row.Route);
    }

    [Fact]
    public async Task EmbedNodes_GetAnEmbedRoute_NeedAUrl_AndReachTheMenuTree()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // 内嵌与外链一样必须给 http / https 地址
        foreach (var body in new[] { """{"kind":"Embed","code":"wiki","title":"Wiki"}""", """{"kind":"Embed","code":"wiki","title":"Wiki","externalUrl":"ftp://docs.xihanfun.com"}""" })
        {
            var (rejected, rejectedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", body, superadmin));
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
            Assert.Equal("ACCESS_VALIDATION_007", rejectedBody.GetProperty("code").GetString());
        }

        // 建好即有按编码生成的路由，建的时候就能固定；菜单树照此下发
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Embed","code":"wiki","title":"Wiki","externalUrl":"https://docs.xihanfun.com","isAffix":true}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = createdBody.GetProperty("id").GetString()!;
        Assert.Equal(("custom.wiki", "Embed", "/embed/wiki", "https://docs.xihanfun.com", true), (createdBody.GetProperty("code").GetString(), createdBody.GetProperty("kind").GetString(), createdBody.GetProperty("route").GetString(), createdBody.GetProperty("externalUrl").GetString(), createdBody.GetProperty("isAffix").GetBoolean()));
        var (_, delivered) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        var node = Node(delivered.GetProperty("menus"), "custom.wiki");
        Assert.Equal(("Embed", "/embed/wiki", "https://docs.xihanfun.com", true), (node.GetProperty("kind").GetString(), node.GetProperty("route").GetString(), node.GetProperty("externalUrl").GetString(), node.GetProperty("affix").GetBoolean()));
        Assert.DoesNotContain("custom.wiki", delivered.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));

        // 改地址照常校验，路由随编码不变
        var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{id}", """{"title":"Wiki","order":5,"externalUrl":"https://example.com/wiki"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(("https://example.com/wiki", "/embed/wiki"), (updatedBody.GetProperty("externalUrl").GetString(), updatedBody.GetProperty("route").GetString()));
        var (noUrl, noUrlBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{id}", """{"title":"Wiki","order":5}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, noUrl.StatusCode);
        Assert.Equal("ACCESS_VALIDATION_007", noUrlBody.GetProperty("code").GetString());
    }

    [Fact]
    public async Task BadgeDefaults_ComeFromTheRegistration_AndTheBuiltInNodes()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        // AI 中心是内置目录，首写带品牌色的 new；项目概览登记为成功色的圆点；菜单树照此下发
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var aiCenter = MenuTrees.Find(listBody.GetProperty("items"), "custom.ai-center");
        Assert.Equal(("new", "brand", false), (aiCenter.GetProperty("badge").GetString(), aiCenter.GetProperty("badgeType").GetString(), aiCenter.GetProperty("badgeDot").GetBoolean()));
        var about = MenuTrees.Find(listBody.GetProperty("items"), "about.project");
        var aboutId = about.GetProperty("id").GetString()!;
        Assert.Equal(JsonValueKind.Null, about.GetProperty("badge").ValueKind);
        Assert.Equal(("success", true), (about.GetProperty("badgeType").GetString(), about.GetProperty("badgeDot").GetBoolean()));
        var (_, delivered) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal("new", MenuTrees.Find(delivered.GetProperty("menus"), "custom.ai-center").GetProperty("badge").GetString());
        Assert.True(MenuTrees.Find(delivered.GetProperty("menus"), "about.project").GetProperty("badgeDot").GetBoolean());

        // 运营去掉圆点即为定制，种子再跑不改回；恢复默认取回登记的圆点
        var (updated, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{aboutId}", """{"order":1110,"badgeDot":false}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        await server.RunSeedersAsync();
        var (_, afterSeed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/menus/{aboutId}", token: superadmin));
        Assert.False(afterSeed.GetProperty("badgeDot").GetBoolean());
        var (_, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{aboutId}:reset", "{}", superadmin));
        Assert.Equal(("success", true), (resetBody.GetProperty("badgeType").GetString(), resetBody.GetProperty("badgeDot").GetBoolean()));
    }

    [Fact]
    public async Task Badges_ReachTheMenuTree_AreKeptByTheSeeder_AndClearedByReset()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (_, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/menus", token: superadmin));
        var roles = MenuTrees.Find(listBody.GetProperty("items"), "access.roles");
        var rolesId = roles.GetProperty("id").GetString()!;
        Assert.Equal(JsonValueKind.Null, roles.GetProperty("badge").ValueKind);
        Assert.False(roles.GetProperty("badgeDot").GetBoolean());

        // 页面节点：徽标是展示字段，改了标为已定制；首尾空白去掉
        var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{rolesId}", """{"order":200,"badge":" New ","badgeType":"success","badgeDot":false}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal("New", updatedBody.GetProperty("badge").GetString());
        Assert.Equal("success", updatedBody.GetProperty("badgeType").GetString());
        Assert.True(updatedBody.GetProperty("isCustomized").GetBoolean());
        var (_, delivered) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        var deliveredRoles = MenuTrees.Find(delivered.GetProperty("menus"), "access.roles");
        Assert.Equal("New", deliveredRoles.GetProperty("badge").GetString());
        Assert.Equal("success", deliveredRoles.GetProperty("badgeType").GetString());
        Assert.False(deliveredRoles.GetProperty("badgeDot").GetBoolean());

        // 语气只收组件库的 tone，超长的文字也拒绝
        var (badType, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{rolesId}", """{"order":200,"badgeType":"primary"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, badType.StatusCode);
        var (tooLong, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{rolesId}", $$"""{"order":200,"badge":"{{new string('x', 51)}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);

        // 种子再跑不覆盖，恢复默认才去掉
        await server.RunSeedersAsync();
        var (_, afterSeed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/menus/{rolesId}", token: superadmin));
        Assert.Equal("New", afterSeed.GetProperty("badge").GetString());
        var (_, resetBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/menus/{rolesId}:reset", "{}", superadmin));
        Assert.Equal(JsonValueKind.Null, resetBody.GetProperty("badge").ValueKind);
        Assert.Equal(JsonValueKind.Null, resetBody.GetProperty("badgeType").ValueKind);
        Assert.False(resetBody.GetProperty("badgeDot").GetBoolean());

        // 运营节点：新建与修改都能带徽标，圆点也下发
        var (link, linkBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/menus", """{"kind":"Link","code":"news","title":"News","externalUrl":"https://docs.xihanfun.com","badgeDot":true,"badgeType":"danger"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, link.StatusCode);
        Assert.True(linkBody.GetProperty("badgeDot").GetBoolean());
        var linkId = linkBody.GetProperty("id").GetString()!;
        var (_, withDot) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.True(Node(withDot.GetProperty("menus"), "custom.news").GetProperty("badgeDot").GetBoolean());
        var (linkUpdated, linkUpdatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/menus/{linkId}", """{"title":"News","externalUrl":"https://docs.xihanfun.com","badge":"3"}""", superadmin));
        Assert.Equal(HttpStatusCode.OK, linkUpdated.StatusCode);
        Assert.Equal("3", linkUpdatedBody.GetProperty("badge").GetString());
        Assert.False(linkUpdatedBody.GetProperty("badgeDot").GetBoolean());
        Assert.False(linkUpdatedBody.GetProperty("isCustomized").GetBoolean());
    }

    [Fact]
    public async Task WorkbenchModule_CanBeSwitchedOff()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Workbench:Enabled", "false")]);
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var (permissions, permissionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:permissions", token: superadmin));
        Assert.Equal(HttpStatusCode.OK, permissions.StatusCode);
        Assert.Equal("custom.ai-center", Codes(permissionsBody.GetProperty("menus"))[0]);
        Assert.Equal("ai.providers", permissionsBody.GetProperty("pages")[0].GetString());
        Assert.DoesNotContain("workbench.dashboard", permissionsBody.GetProperty("pages").EnumerateArray().Select(static p => p.GetString()));

        await Assert.ThrowsAsync<ArgumentException>(() => BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Modules:Workbench:Enabled", "maybe")]));
    }
}
