// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证外部主体的主账号自己管理子账号
/// </summary>
/// <remarks>
/// 夹具登记包 <c>crm</c> 的五个权限码（只有 <c>crm.reports.read</c> 不对外开放），租户 <c>contoso</c> 里建主体 <c>acme</c>，主账号 <c>alice</c> 直接持有管理子账号的四个码与两个订单码：
/// 只有主账号用得上，动不了主体以外的账号；权限以主账号自己的为上限，角色带来的与明确禁止的不动，没变的授予保留有效期；
/// 数量上限、套餐席位、登录名重复与约束规则都让整个新建不成立；写操作要近期登录，模仿态里不能写
/// </remarks>
public sealed class SubAccountTests : IDisposable
{
    private const string OrdersRead = "crm.orders.read";
    private const string OrdersRefund = "crm.orders.refund";
    private const string OrdersExport = "crm.orders.export";
    private const string OrdersPrint = "crm.orders.print";
    private const string ReportsRead = "crm.reports.read";
    private const string Password = "User@123456";
    private static readonly string[] _management = [AccessCodes.Create, AccessCodes.Read, AccessCodes.Reset, AccessCodes.Update];
    private static readonly string[] _elsewhere = ["192.0.2.0/24"];
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    /// <summary>
    /// 管理子账号的四个权限码
    /// </summary>
    private static class AccessCodes
    {
        public const string Read = "access.sub-accounts.read";
        public const string Create = "access.sub-accounts.create";
        public const string Update = "access.sub-accounts.update";
        public const string Reset = "access.sub-accounts.reset-credentials";
    }

    /// <summary>
    /// 备好的主体与两侧令牌
    /// </summary>
    private sealed record Fixture(BasicAppTestServer Server, string Platform, string Admin, string PartyId, string AliceId, string Alice);

    private static string? Code(JsonElement body) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty("code", out var code) ? code.GetString() : null;

    private static string Id(JsonElement body) => body.GetProperty("id").GetString()!;

    private static List<string?> Strings(JsonElement body, string property) => body.GetProperty(property).EnumerateArray().Select(static p => p.GetString()).ToList();

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, json);
    }

    /// <summary>
    /// 发请求并要求成功
    /// </summary>
    private static async Task<JsonElement> OkAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token)
    {
        var (status, json) = await SendAsync(server, method, path, body, token);
        Assert.True(status is HttpStatusCode.OK or HttpStatusCode.Created, $"{path}: {status} {json}");
        return json;
    }

    private static async Task<string> TokenAsync(BasicAppTestServer server, string userName, string password = Password, string? tenant = "contoso")
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<string> UserAsync(BasicAppTestServer server, string token, string userName)
        => Id(await OkAsync(server, HttpMethod.Post, "/api/users", new { userName, displayName = userName, password = Password }, token));

    /// <summary>
    /// 建一个主体并挂入账号，第一个成为主账号
    /// </summary>
    private static async Task<string> PartyAsync(BasicAppTestServer server, string token, string code, params string[] userIds)
    {
        var id = Id(await OkAsync(server, HttpMethod.Post, "/api/external-parties", new { code, name = code, category = "partner" }, token));
        await OkAsync(server, HttpMethod.Post, $"/api/external-parties/{id}:attach-accounts", new { userIds }, token);
        return id;
    }

    private static async Task GrantAsync(BasicAppTestServer server, string token, string userId, params string[] permissions)
        => Assert.Empty((await OkAsync(server, HttpMethod.Post, "/api/user-grants:grant", new { userId, permissions }, token)).GetProperty("failed").EnumerateArray());

    private static async Task<List<string?>> PermissionsOfAsync(BasicAppTestServer server, string token) => Strings(await OkAsync(server, HttpMethod.Get, "/api/auth:permissions", null, token), "permissions");

    /// <summary>
    /// 主账号新建一个子账号
    /// </summary>
    private static Task<(HttpStatusCode Status, JsonElement Body)> CreateAsync(Fixture f, string userName, params string[] permissions)
        => SendAsync(f.Server, HttpMethod.Post, "/api/sub-accounts", new { userName, displayName = userName, password = Password, permissions }, f.Alice);

    private static async Task<string> CreatedAsync(Fixture f, string userName, params string[] permissions)
    {
        var (status, body) = await CreateAsync(f, userName, permissions);
        Assert.True(status == HttpStatusCode.Created, body.ToString());
        return Id(body);
    }

    /// <summary>
    /// 主账号改子账号的权限
    /// </summary>
    private static Task<(HttpStatusCode Status, JsonElement Body)> SaveAsync(Fixture f, string id, params string[] permissions)
        => SendAsync(f.Server, HttpMethod.Put, $"/api/sub-accounts/{id}", new { displayName = "Renamed", permissions }, f.Alice);

    private static async Task<List<string?>> NamesAsync(Fixture f)
        => (await OkAsync(f.Server, HttpMethod.Post, "/api/sub-accounts:list", new { sorts = new[] { new { field = "userName" } } }, f.Alice)).GetProperty("items").EnumerateArray().Select(static u => u.GetProperty("userName").GetString()).ToList();

    private async Task<Fixture> StartAsync(ManualClock? clock = null)
    {
        var (server, platform, admin) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddPermissionCatalog("crm", [
                new PermissionDescriptor(OrdersRead, "Read orders", PermissionScope.Both, external: true),
                new PermissionDescriptor(OrdersRefund, "Refund orders", PermissionScope.Both, external: true),
                new PermissionDescriptor(OrdersExport, "Export orders", PermissionScope.Both, external: true),
                new PermissionDescriptor(OrdersPrint, "Print orders", PermissionScope.Both, external: true),
                new PermissionDescriptor(ReportsRead, "Read reports", PermissionScope.Both),
            ]);
            if (clock is not null)
            {
                builder.Services.AddSingleton<TimeProvider>(clock);
            }
        });
        var dict = (await OkAsync(server, HttpMethod.Post, "/api/dicts:list", new { filters = new[] { new { field = "code", @operator = "eq", value = ExternalAccounts.CategoryDict } } }, platform)).GetProperty("items")[0];
        await OkAsync(server, HttpMethod.Post, "/api/dict-items", new { dictId = Id(dict), code = "partner", name = "Partner" }, platform);
        var alice = await UserAsync(server, admin, "alice");
        var party = await PartyAsync(server, admin, "acme", alice);
        await GrantAsync(server, admin, alice, [.. _management, OrdersRead, OrdersRefund]);
        return new Fixture(server, platform, admin, party, alice, await TokenAsync(server, "alice"));
    }

    [Fact]
    public async Task OnlyTheMaster_ManagesTheAccountsOfItsOwnParty()
    {
        var f = await StartAsync();
        await using var running = f.Server;
        var server = f.Server;
        // 子账号与主账号挂同一个角色，角色里就有这四个码
        var role = Id(await OkAsync(server, HttpMethod.Post, "/api/roles", new { code = "partner", name = "Partner" }, f.Admin));
        await OkAsync(server, HttpMethod.Post, $"/api/roles/{role}:grant", new { permissions = _management }, f.Admin);
        var bob = await CreatedAsync(f, "bob", OrdersRead);
        await OkAsync(server, HttpMethod.Post, $"/api/roles/{role}:assign", new { userIds = new[] { f.AliceId, bob } }, f.Admin);
        var bobToken = await TokenAsync(server, "bob");

        // 主账号有四个码与菜单；子账号与持有 * 的员工都没有，接口同样拒绝
        var mine = await OkAsync(server, HttpMethod.Get, "/api/auth:permissions", null, f.Alice);
        Assert.Equal([.. _management, OrdersRead, OrdersRefund], Strings(mine, "permissions").Order(StringComparer.Ordinal));
        Assert.Contains("access.sub-accounts", Strings(mine, "pages"));
        Assert.Equal([OrdersRead], await PermissionsOfAsync(server, bobToken));
        foreach (var other in new[] { bobToken, f.Admin, f.Platform })
        {
            var theirs = await OkAsync(server, HttpMethod.Get, "/api/auth:permissions", null, other);
            Assert.Empty(Strings(theirs, "permissions").Intersect(_management));
            Assert.DoesNotContain("access.sub-accounts", Strings(theirs, "pages"));
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, "/api/sub-accounts:list", new { }, other)).Status);
        }

        // 主账号自己、别的主体的账号、员工，一律按不存在回答；列表里只有自己的子账号
        var gary = await UserAsync(server, f.Admin, "gary");
        var hugo = await UserAsync(server, f.Admin, "hugo");
        await PartyAsync(server, f.Admin, "globex", gary, hugo);
        var staff = await UserAsync(server, f.Admin, "staff");
        foreach (var id in new[] { f.AliceId, gary, hugo, staff })
        {
            foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
            {
                (HttpMethod.Get, $"/api/sub-accounts/{id}", null),
                (HttpMethod.Put, $"/api/sub-accounts/{id}", new { displayName = "Taken", permissions = Array.Empty<string>() }),
                (HttpMethod.Post, $"/api/sub-accounts/{id}:set-status", new { isEnabled = false }),
                (HttpMethod.Post, $"/api/sub-accounts/{id}:reset-password", new { newPassword = "Taken@123456" }),
                (HttpMethod.Post, $"/api/sub-accounts/{id}:reset-two-factor", null),
            })
            {
                var (status, answer) = await SendAsync(server, method, path, body, f.Alice);
                Assert.True((status, Code(answer)) == (HttpStatusCode.NotFound, "ACCESS_NOTFOUND_015"), $"{path}: {status} {answer}");
            }
        }

        // 主账号自己被收成仅本人，照样看得到子账号
        await OkAsync(server, HttpMethod.Post, "/api/user-data-scopes:set", new { userId = f.AliceId, dataScope = "SelfOnly" }, f.Admin);
        Assert.Equal(["bob"], await NamesAsync(f));

        // 主账号换成 bob：四个码跟着主账号走
        await OkAsync(server, HttpMethod.Post, $"/api/external-parties/{f.PartyId}:set-master", new { userId = bob }, f.Admin);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, "/api/sub-accounts:list", new { }, f.Alice)).Status);
        Assert.Equal(["alice"], (await OkAsync(server, HttpMethod.Post, "/api/sub-accounts:list", new { }, await TokenAsync(server, "bob"))).GetProperty("items").EnumerateArray().Select(static u => u.GetProperty("userName").GetString()));
    }

    [Fact]
    public async Task Permissions_StayWithinTheMasters_AndLeaveTheAdministratorsSettingsAlone()
    {
        var f = await StartAsync();
        await using var running = f.Server;
        var server = f.Server;

        // 能勾的是主账号自己持有的，管理子账号的四个除外；别人委托给主账号的不算
        var dora = await UserAsync(server, f.Admin, "dora");
        await GrantAsync(server, f.Admin, dora, OrdersPrint);
        await OkAsync(server, HttpMethod.Post, "/api/delegations", new { delegatorId = dora, delegateeId = f.AliceId, permission = OrdersPrint, expiresAt = DateTimeOffset.UtcNow.AddHours(1) }, f.Admin);
        Assert.Contains(OrdersPrint, await PermissionsOfAsync(server, f.Alice));
        var grantable = await OkAsync(server, HttpMethod.Get, "/api/sub-accounts:grantable-permissions", null, f.Alice);
        Assert.Equal([OrdersRead, OrdersRefund], grantable.GetProperty("items").EnumerateArray().Select(static p => p.GetProperty("code").GetString()));

        // 勾了范围外的，账号也不建
        foreach (var code in new[] { OrdersExport, OrdersPrint, ReportsRead, AccessCodes.Read, "*" })
        {
            var (status, body) = await CreateAsync(f, "bob", OrdersRead, code);
            Assert.True((status, Code(body)) == (HttpStatusCode.BadRequest, "ACCESS_VALIDATION_066"), $"{code}: {status} {body}");
        }

        Assert.Empty(await NamesAsync(f));

        // 新建：直接授给账号，不超过主账号；管理员给的有效期在主账号改别的权限时保留
        var bob = await CreatedAsync(f, "bob", OrdersRead);
        var bobToken = await TokenAsync(server, "bob");
        Assert.Equal([OrdersRead], await PermissionsOfAsync(server, bobToken));
        var until = DateTimeOffset.UtcNow.AddDays(30);
        await OkAsync(server, HttpMethod.Post, "/api/user-grants:grant", new { userId = bob, permissions = new[] { OrdersRead }, expiresAt = until, reason = "trial" }, f.Admin);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(f, bob, OrdersRead, OrdersRefund)).Status);
        var kept = (await OkAsync(server, HttpMethod.Get, $"/api/user-grants?userId={bob}", null, f.Admin)).GetProperty("grants").EnumerateArray().ToDictionary(static g => g.GetProperty("permission").GetString()!);
        Assert.Equal([OrdersRead, OrdersRefund], kept.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("trial", kept[OrdersRead].GetProperty("reason").GetString());
        Assert.NotEqual(JsonValueKind.Null, kept[OrdersRead].GetProperty("expiresAt").ValueKind);
        Assert.Equal([OrdersRead, OrdersRefund], (await PermissionsOfAsync(server, bobToken)).Order(StringComparer.Ordinal));

        // 去掉的立即收回
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(f, bob, OrdersRead)).Status);
        Assert.Equal([OrdersRead], await PermissionsOfAsync(server, bobToken));

        // 角色带来的只显示、不改动，没勾也留着；管理员明确禁止的不能勾
        var role = Id(await OkAsync(server, HttpMethod.Post, "/api/roles", new { code = "refunder", name = "Refunder" }, f.Admin));
        await OkAsync(server, HttpMethod.Post, $"/api/roles/{role}:grant", new { permissions = new[] { OrdersRefund } }, f.Admin);
        await OkAsync(server, HttpMethod.Post, $"/api/roles/{role}:assign", new { userIds = new[] { bob } }, f.Admin);
        await OkAsync(server, HttpMethod.Post, "/api/user-grants:deny", new { userId = bob, permissions = new[] { OrdersRead } }, f.Admin);
        var detail = await OkAsync(server, HttpMethod.Get, $"/api/sub-accounts/{bob}", null, f.Alice);
        Assert.Empty(Strings(detail, "permissions"));
        Assert.Equal([OrdersRefund], Strings(detail, "inheritedPermissions"));
        Assert.Equal([OrdersRead], Strings(detail, "deniedPermissions"));
        Assert.Equal((HttpStatusCode.BadRequest, "ACCESS_VALIDATION_066"), await AnswerAsync(SaveAsync(f, bob, OrdersRead)));
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(f, bob)).Status);
        // 角色在下次登录时进会话
        Assert.Equal([OrdersRefund], await PermissionsOfAsync(server, await TokenAsync(server, "bob")));
        Assert.Equal("Deny", Assert.Single((await OkAsync(server, HttpMethod.Get, $"/api/user-grants?userId={bob}", null, f.Admin)).GetProperty("grants").EnumerateArray()).GetProperty("action").GetString());

        // 主账号少了权限，子账号同时失去，列表里的权限数跟着变；下次保存顺手撤掉，主账号再得到时子账号不会悄悄恢复
        var carol = await CreatedAsync(f, "carol", OrdersRead, OrdersRefund);
        var carolToken = await TokenAsync(server, "carol");
        await OkAsync(server, HttpMethod.Post, "/api/user-grants:revoke", new { userId = f.AliceId, permissions = new[] { OrdersRefund } }, f.Admin);
        Assert.Equal([OrdersRead], await PermissionsOfAsync(server, carolToken));
        var row = (await OkAsync(server, HttpMethod.Post, "/api/sub-accounts:list", new { keyword = "carol" }, f.Alice)).GetProperty("items").EnumerateArray().Single();
        Assert.Equal(1, row.GetProperty("permissionCount").GetInt32());
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(f, carol, OrdersRead)).Status);
        await GrantAsync(server, f.Admin, f.AliceId, OrdersRefund);
        Assert.Equal([OrdersRead], await PermissionsOfAsync(server, carolToken));
    }

    /// <summary>
    /// 状态码与错误码
    /// </summary>
    private static async Task<(HttpStatusCode Status, string? Code)> AnswerAsync(Task<(HttpStatusCode Status, JsonElement Body)> sending)
    {
        var (status, body) = await sending;
        return (status, Code(body));
    }

    [Fact]
    public async Task ConstraintRules_RejectTheWholeSave()
    {
        var f = await StartAsync();
        await using var running = f.Server;
        var server = f.Server;
        // 主账号先有了退款与导出，之后才立规则：两个权限不能同时直接授给一个人，触犯时要审批
        await GrantAsync(server, f.Admin, f.AliceId, OrdersExport);
        var targets = new[] { new { targetId = OrdersRefund }, new { targetId = OrdersExport } };
        await OkAsync(server, HttpMethod.Post, "/api/constraint-rules", new { code = "refund-export", name = "Refund vs export", type = "MutualExclusion", targetType = "Permission", violationAction = "RequireApproval", items = targets }, f.Admin);

        // 新建时两个都勾：说明是哪个权限、哪条规则，账号不建，也不转审批
        var (rejected, rejectedBody) = await CreateAsync(f, "bob", OrdersRefund, OrdersExport);
        Assert.Equal((HttpStatusCode.Conflict, "ACCESS_CONFLICT_022"), (rejected, Code(rejectedBody)));
        Assert.Contains("Export orders", rejectedBody.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Contains("Refund vs export", rejectedBody.GetProperty("detail").GetString(), StringComparison.Ordinal);
        Assert.Empty(await NamesAsync(f));

        // 把一个换成另一个：先撤后授，不会被拦
        var bob = await CreatedAsync(f, "bob", OrdersRefund);
        Assert.Equal(HttpStatusCode.OK, (await SaveAsync(f, bob, OrdersExport)).Status);

        // 修改时两个都勾：整个保存不成立，姓名与原来的权限都没动
        await OkAsync(server, HttpMethod.Put, $"/api/sub-accounts/{bob}", new { displayName = "Bob", permissions = new[] { OrdersExport } }, f.Alice);
        Assert.Equal((HttpStatusCode.Conflict, "ACCESS_CONFLICT_022"), await AnswerAsync(SaveAsync(f, bob, OrdersExport, OrdersRefund, OrdersRead)));
        var detail = await OkAsync(server, HttpMethod.Get, $"/api/sub-accounts/{bob}", null, f.Alice);
        Assert.Equal("Bob", detail.GetProperty("account").GetProperty("displayName").GetString());
        Assert.Equal([OrdersExport], Strings(detail, "permissions"));
    }

    [Fact]
    public async Task Accounts_AreLimited_AndFollowTheUserManagementRules()
    {
        var f = await StartAsync();
        await using var running = f.Server;
        var server = f.Server;

        // 参数：写错的保存不了；上限 2 个，停用的也算
        Assert.Equal(HttpStatusCode.BadRequest, (await SettingsTestHost.SetBuiltInConfigAsync(server, f.Platform, SubAccountSettings.ConfigKey, """{"maxPerParty":-1}""")).Status);
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, f.Platform, SubAccountSettings.ConfigKey, """{"maxPerParty":2}""")).Status);
        var bob = await CreatedAsync(f, "bob", OrdersRead);
        Assert.Equal((HttpStatusCode.Conflict, "IDENTITY_CONFLICT_001"), await AnswerAsync(CreateAsync(f, "bob", OrdersRead)));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, "/api/sub-accounts", new { userName = "weak", displayName = "Weak", password = "1", permissions = Array.Empty<string>() }, f.Alice)).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, "/api/sub-accounts", new { userName = "blank", displayName = "  ", password = Password, permissions = Array.Empty<string>() }, f.Alice)).Status);
        var (created, carolBody) = await SendAsync(server, HttpMethod.Post, "/api/sub-accounts", new { userName = "carol", displayName = " Carol ", password = Password, permissions = Array.Empty<string>(), loginIpAllowList = _elsewhere, remark = "night shift" }, f.Alice);
        Assert.True(created == HttpStatusCode.Created, carolBody.ToString());
        Assert.Equal(("Carol", "night shift", "Active", false), (carolBody.GetProperty("displayName").GetString(), carolBody.GetProperty("remark").GetString(), carolBody.GetProperty("status").GetString(), carolBody.GetProperty("twoFactorEnabled").GetBoolean()));
        Assert.Equal(_elsewhere, Strings(carolBody, "loginIpAllowList"));
        await OkAsync(server, HttpMethod.Post, $"/api/sub-accounts/{Id(carolBody)}:set-status", new { isEnabled = false }, f.Alice);
        Assert.Equal((HttpStatusCode.Conflict, "ACCESS_CONFLICT_021"), await AnswerAsync(CreateAsync(f, "dave", OrdersRead)));
        Assert.Equal(["bob", "carol"], await NamesAsync(f));
        var disabled = (await OkAsync(server, HttpMethod.Post, "/api/sub-accounts:list", new { filters = new[] { new { field = "status", @operator = "eq", value = "Disabled" } } }, f.Alice)).GetProperty("items").EnumerateArray();
        Assert.Equal("carol", Assert.Single(disabled).GetProperty("userName").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, "/api/sub-accounts:list", new { sorts = new[] { new { field = "remark" } } }, f.Alice)).Status);

        // 新账号只看得到自己
        Assert.Equal("SelfOnly", (await OkAsync(server, HttpMethod.Get, $"/api/user-data-scopes?userId={bob}", null, f.Admin)).GetProperty("dataScope").GetString());

        // 重置密码与停用都让旧会话当场失效
        var first = await TokenAsync(server, "bob");
        await OkAsync(server, HttpMethod.Post, $"/api/sub-accounts/{bob}:reset-password", new { newPassword = "Fresh@123456" }, f.Alice);
        Assert.Equal("IDENTITY_DENIED_001", (await AnswerAsync(SendAsync(server, HttpMethod.Get, "/api/auth:permissions", null, first))).Code);
        var second = await TokenAsync(server, "bob", "Fresh@123456");
        await OkAsync(server, HttpMethod.Post, $"/api/sub-accounts/{bob}:reset-two-factor", null, f.Alice);
        Assert.Equal("IDENTITY_DENIED_001", (await AnswerAsync(SendAsync(server, HttpMethod.Get, "/api/auth:permissions", null, second))).Code);
        var third = await TokenAsync(server, "bob", "Fresh@123456");
        Assert.Equal("Disabled", (await OkAsync(server, HttpMethod.Post, $"/api/sub-accounts/{bob}:set-status", new { isEnabled = false }, f.Alice)).GetProperty("status").GetString());
        Assert.Equal("IDENTITY_DENIED_001", (await AnswerAsync(SendAsync(server, HttpMethod.Get, "/api/auth:permissions", null, third))).Code);
        Assert.Equal("Active", (await OkAsync(server, HttpMethod.Post, $"/api/sub-accounts/{bob}:set-status", new { isEnabled = true }, f.Alice)).GetProperty("status").GetString());
        await TokenAsync(server, "bob", "Fresh@123456");

        // 管理员锁定的，主账号启停都不行
        await OkAsync(server, HttpMethod.Post, "/api/users:lock", new { ids = new[] { bob } }, f.Admin);
        foreach (var isEnabled in new[] { true, false })
        {
            Assert.Equal((HttpStatusCode.Conflict, "ACCESS_CONFLICT_023"), await AnswerAsync(SendAsync(server, HttpMethod.Post, $"/api/sub-accounts/{bob}:set-status", new { isEnabled }, f.Alice)));
        }

        // 套餐席位满了：主账号也开不了，账号不留下
        Assert.Equal(HttpStatusCode.OK, (await SettingsTestHost.SetBuiltInConfigAsync(server, f.Platform, SubAccountSettings.ConfigKey, """{"maxPerParty":10}""")).Status);
        var contoso = (await OkAsync(server, HttpMethod.Post, "/api/tenants:list", new { keyword = "contoso" }, f.Platform)).GetProperty("items")[0];
        await OkAsync(server, HttpMethod.Put, $"/api/tenants/{Id(contoso)}", new { name = "Contoso", userLimit = 4 }, f.Platform);
        Assert.Equal((HttpStatusCode.Conflict, "TENANCY_CONFLICT_009"), await AnswerAsync(CreateAsync(f, "dave", OrdersRead)));
        Assert.Equal(["bob", "carol"], await NamesAsync(f));
    }

    [Fact]
    public async Task Writes_NeedARecentLogin_AndAreRefusedWhileImpersonating()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow.AddSeconds(-400));
        var f = await StartAsync(clock);
        await using var running = f.Server;
        var server = f.Server;
        var bob = await CreatedAsync(f, "bob", OrdersRead);

        // 登录过了五分钟：看照常，写要先二次验证
        clock.Set(DateTimeOffset.UtcNow);
        Assert.Equal(["bob"], await NamesAsync(f));
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Post, "/api/sub-accounts", new { userName = "carol", displayName = "Carol", password = Password, permissions = Array.Empty<string>() }),
            (HttpMethod.Put, $"/api/sub-accounts/{bob}", new { displayName = "Bob", permissions = Array.Empty<string>() }),
            (HttpMethod.Post, $"/api/sub-accounts/{bob}:set-status", new { isEnabled = false }),
            (HttpMethod.Post, $"/api/sub-accounts/{bob}:reset-password", new { newPassword = "Fresh@123456" }),
            (HttpMethod.Post, $"/api/sub-accounts/{bob}:reset-two-factor", null),
        })
        {
            Assert.Equal((HttpStatusCode.Unauthorized, "SECURITY_DENIED_007"), await AnswerAsync(SendAsync(server, method, path, body, f.Alice)));
        }

        // 权限受限的员工没有这四个码，也模仿得了主账号；模仿态里看得到，写不了
        var helper = await UserAsync(server, await TokenAsync(server, "admin", "Admin@123456"), "helper");
        var admin = await TokenAsync(server, "admin", "Admin@123456");
        await GrantAsync(server, admin, helper, "identity.impersonation.start", OrdersRead, OrdersRefund);
        var started = await OkAsync(server, HttpMethod.Post, "/api/impersonation:start", new { targetUserId = f.AliceId }, await TokenAsync(server, "helper"));
        var acting = started.GetProperty("accessToken").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, "/api/sub-accounts:list", new { }, acting)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, "/api/sub-accounts", new { userName = "carol", displayName = "Carol", password = Password, permissions = Array.Empty<string>() }, acting)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, $"/api/sub-accounts/{bob}:reset-password", new { newPassword = "Fresh@123456" }, acting)).Status);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Put, $"/api/sub-accounts/{bob}", new { displayName = "Bob", permissions = Array.Empty<string>() }, acting)).Status);
    }

    [Fact]
    public async Task PlatformParties_WorkTheSame()
    {
        var f = await StartAsync();
        await using var running = f.Server;
        var server = f.Server;
        var petra = await UserAsync(server, f.Platform, "petra");
        await PartyAsync(server, f.Platform, "vendor", petra);
        await GrantAsync(server, f.Platform, petra, [.. _management, OrdersRead]);
        var token = await TokenAsync(server, "petra", tenant: null);

        // 平台一侧没有用户级数据范围，其余同租户
        var quinn = Id(await OkAsync(server, HttpMethod.Post, "/api/sub-accounts", new { userName = "quinn", displayName = "Quinn", password = Password, permissions = new[] { OrdersRead } }, token));
        Assert.Equal([OrdersRead], await PermissionsOfAsync(server, await TokenAsync(server, "quinn", tenant: null)));
        await OkAsync(server, HttpMethod.Put, $"/api/sub-accounts/{quinn}", new { displayName = "Quinn", permissions = Array.Empty<string>() }, token);
        Assert.Empty(await PermissionsOfAsync(server, await TokenAsync(server, "quinn", tenant: null)));
        // 两侧的主账号互相碰不到
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(server, HttpMethod.Get, $"/api/sub-accounts/{quinn}", null, f.Alice)).Status);
    }
}
