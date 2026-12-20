// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 测试自带的样板租户 <c>northwind</c>
/// </summary>
/// <remarks>
/// 正式种子只有平台账号、没有租户，要用「租户里的人」的用例从这里起手：企业版租户、租户管理员与几名成员，超管是它的运维支持成员
/// 部门、岗位与角色由 <see cref="AddOrganizationAsync"/> 另建，流程定义由 <see cref="AddWorkflowsAsync"/> 另建；全部走真实 HTTP 操作
/// </remarks>
public sealed class SampleTenant
{
    /// <summary>
    /// 租户标识
    /// </summary>
    public const string TenantId = "northwind";

    /// <summary>
    /// 租户名称
    /// </summary>
    public const string TenantName = "Northwind";

    /// <summary>
    /// 租户里每个账号的初始密码
    /// </summary>
    public const string Password = "Sample@123456";

    /// <summary>
    /// 部门编码，照排序号先后
    /// </summary>
    /// <remarks>
    /// <c>legacy</c> 已停用
    /// </remarks>
    public static readonly string[] Departments = ["hq", "rd", "hr", "mkt", "legacy"];

    /// <summary>
    /// 启用的岗位编码，照排序号先后
    /// </summary>
    /// <remarks>
    /// 另有一个停用的 <c>consultant</c>
    /// </remarks>
    public static readonly string[] Positions = ["gm", "manager", "engineer", "specialist"];

    /// <summary>
    /// 样板流程的名字，后面的流程引用前面的
    /// </summary>
    private static readonly string[] _workflows = ["sample-expense", "sample-leave", "sample-procurement", "sample-onboarding"];

    /// <summary>
    /// 租户管理员之外的成员
    /// </summary>
    private static readonly string[] _members = ["dev", "hana", "lead", "manager", "recruiter", "veteran"];

    /// <summary>
    /// 部门负责人，顺序与 <see cref="Departments"/> 一致
    /// </summary>
    private static readonly string[] _leaders = ["admin", "manager", "hana", "recruiter", "veteran"];

    /// <summary>
    /// 归属：谁在哪个部门任什么岗位
    /// </summary>
    /// <remarks>
    /// recruiter 兼着市场部，主部门是先加入的人事部
    /// </remarks>
    private static readonly (string User, string Department, string Position)[] _assignments =
    [
        ("admin", "hq", "gm"), ("manager", "rd", "manager"), ("lead", "rd", "engineer"), ("dev", "rd", "engineer"),
        ("hana", "hr", "specialist"), ("recruiter", "hr", "specialist"), ("recruiter", "mkt", "manager"), ("veteran", "legacy", "engineer"),
    ];

    /// <summary>
    /// 角色与成员
    /// </summary>
    private static readonly (string Code, string[] Members)[] _roles = [("employee", ["hana", "lead", "manager"]), ("hr-specialist", ["hana", "recruiter"]), ("intern", ["dev"])];

    private readonly BasicAppTestServer _server;

    private SampleTenant(BasicAppTestServer server, IReadOnlyDictionary<string, Guid> people)
    {
        _server = server;
        People = people;
    }

    /// <summary>
    /// 登录名到用户 ID，含租户管理员 <c>admin</c>
    /// </summary>
    public IReadOnlyDictionary<string, Guid> People { get; }

    /// <summary>
    /// 开通样板租户
    /// </summary>
    /// <remarks>
    /// 种子跑完之后调用。只用传入的平台令牌，不替任何人登录，按会话或登录次数断言的用例不受影响
    /// </remarks>
    /// <param name="server">测试宿主</param>
    /// <param name="platform">超管的访问令牌</param>
    /// <returns>开通好的租户</returns>
    public static async Task<SampleTenant> CreateAsync(BasicAppTestServer server, string platform)
    {
        var edition = await EditionsTests.EditionIdAsync(server, platform, "enterprise");
        var tenant = await PostAsync(server, "/api/tenants", new { tenantId = TenantId, name = TenantName, editionId = edition }, platform, HttpStatusCode.Created);
        var admin = await PostAsync(server, $"/api/tenants/{tenant.GetProperty("id").GetString()}:initialize-admin", new { userName = "admin", password = Password }, platform, HttpStatusCode.OK);
        var people = new Dictionary<string, Guid>(StringComparer.Ordinal) { ["admin"] = admin.GetProperty("id").GetGuid() };
        foreach (var name in _members)
        {
            var user = await PostAsync(server, "/api/users", new { userName = name, displayName = $"Northwind {name}", password = Password, homeTenantId = TenantId }, platform, HttpStatusCode.Created);
            people[name] = user.GetProperty("id").GetGuid();
        }

        // 超管以运维支持进这个租户：能切换进来，不算租户里的人
        var (_, me) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/auth:me", token: platform));
        await PostAsync(server, "/api/tenant-members", new { tenantId = TenantId, userId = me.GetProperty("user").GetProperty("id").GetString(), memberType = "Support" }, platform, HttpStatusCode.Created);
        return new SampleTenant(server, people);
    }

    /// <summary>
    /// 以租户里的某个账号登录
    /// </summary>
    /// <param name="server">测试宿主</param>
    /// <param name="userName">登录名</param>
    /// <returns>访问令牌</returns>
    public static async Task<string> LoginAsync(BasicAppTestServer server, string userName)
        => (await AuthFlowTests.LoginAsync(server, userName, Password, TenantId)).GetProperty("accessToken").GetString()!;

    /// <summary>
    /// 建部门、岗位、归属与角色
    /// </summary>
    /// <remarks>
    /// 总部 <c>hq</c>（admin，总经理）下有研发 <c>rd</c>（manager 负责，另有 lead、dev）、人事 <c>hr</c>（hana 负责，另有 recruiter）、市场 <c>mkt</c>（recruiter 兼任负责人）与停用的 <c>legacy</c>（veteran）
    /// 角色 <c>employee</c>（hana、lead、manager）、<c>hr-specialist</c>（hana、recruiter）与停用的 <c>intern</c>（dev）
    /// </remarks>
    /// <returns>租户管理员的访问令牌</returns>
    public async Task<string> AddOrganizationAsync()
    {
        var token = await LoginAsync(_server, "admin");
        var positions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (index, code) in Positions.Append("consultant").Index())
        {
            positions[code] = await CreateAsync("/api/positions", new { code, name = code, order = index * 10 }, token);
        }

        await PutAsync($"/api/positions/{positions["consultant"]}", new { name = "consultant", order = 40, status = "Disabled" }, token);

        var departments = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (index, code) in Departments.Index())
        {
            departments[code] = await CreateAsync("/api/departments", new { code, name = code, parentId = code == "hq" ? null : departments["hq"], leaderUserId = People[_leaders[index]], order = index * 10 }, token);
        }

        foreach (var (user, department, position) in _assignments)
        {
            await CreateAsync("/api/memberships", new { userId = People[user], departmentId = departments[department], positionId = positions[position] }, token);
        }

        // 成员与归属都建好了再停用部门：停用的部门不能加人
        await PutAsync($"/api/departments/{departments["legacy"]}", new { name = "legacy", leaderUserId = People["veteran"], order = 40, status = "Disabled" }, token);

        foreach (var (code, members) in _roles)
        {
            var role = await CreateAsync("/api/roles", new { code, name = code }, token);
            await PostAsync(_server, $"/api/roles/{role}:assign", new { userIds = members.Select(m => People[m]) }, token, HttpStatusCode.OK);
            if (code == "intern")
            {
                await PutAsync($"/api/roles/{role}", new { name = code, status = "Disabled" }, token);
            }
        }

        return token;
    }

    /// <summary>
    /// 登记并发布样板流程
    /// </summary>
    /// <remarks>
    /// 报销（直属上级，大额加总经理）、请假（逐级上级，长假加人事部）、采购（会签与负责人并行、节点超时）、入职（变量、等待、逐件起子流程）；
    /// 受理人用到部门、岗位与角色，先建组织
    /// </remarks>
    /// <param name="token">租户管理员的访问令牌</param>
    /// <returns>表示登记的任务</returns>
    public async Task AddWorkflowsAsync(string token)
    {
        foreach (var name in _workflows)
        {
            await using var stream = typeof(SampleTenant).Assembly.GetManifestResourceStream($"SampleWorkflows/{name}.json")
                ?? throw new InvalidOperationException($"The sample workflow '{name}' is not embedded.");
            using var reader = new StreamReader(stream);
            // 定义里指定到人的受理人写成 $user:登录名$，换成用户 ID
            var document = People.Aggregate(await reader.ReadToEndAsync(), static (text, person) => text.Replace($"$user:{person.Key}$", person.Value.ToString(), StringComparison.Ordinal));
            var draft = await CreateAsync("/api/workflow-definitions", new { document }, token);
            await PostAsync(_server, $"/api/workflow-definitions/{draft}:publish", new { }, token, HttpStatusCode.OK);
        }
    }

    /// <summary>
    /// 建一条资源
    /// </summary>
    /// <param name="path">集合路径</param>
    /// <param name="body">请求体</param>
    /// <param name="token">访问令牌</param>
    /// <returns>新资源的 ID</returns>
    private async Task<string> CreateAsync(string path, object body, string token)
        => (await PostAsync(_server, path, body, token, HttpStatusCode.Created)).GetProperty("id").GetString()!;

    /// <summary>
    /// 改一条资源
    /// </summary>
    /// <param name="path">资源路径</param>
    /// <param name="body">请求体</param>
    /// <param name="token">访问令牌</param>
    /// <returns>表示修改的任务</returns>
    private async Task PutAsync(string path, object body, string token)
    {
        var (response, _) = await _server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, path, JsonSerializer.Serialize(body), token));
        Assert.Equal((path, HttpStatusCode.OK), (path, response.StatusCode));
    }

    /// <summary>
    /// 发一次 POST 并核对状态码
    /// </summary>
    /// <param name="server">测试宿主</param>
    /// <param name="path">路径</param>
    /// <param name="body">请求体</param>
    /// <param name="token">访问令牌</param>
    /// <param name="expected">期望的状态码</param>
    /// <returns>响应体</returns>
    private static async Task<JsonElement> PostAsync(BasicAppTestServer server, string path, object body, string token, HttpStatusCode expected)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, JsonSerializer.Serialize(body), token));
        Assert.True(expected == response.StatusCode, $"{path} returned {(int)response.StatusCode}: {(json.ValueKind == JsonValueKind.Undefined ? string.Empty : json.GetRawText())}");
        return json;
    }
}
