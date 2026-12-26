// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证表单字段从字典、用户与部门取选项
/// </summary>
/// <remarks>
/// 登录即可查，只给调用方一侧的；停用的不能再选，已经选过的照样带回名称；设计器能选的来源要有查看模板的权限；
/// 来源用不了的模板发布不了；提交时新选的值须在来源里且没有停用，单据里原来就有的不再核对；别的包登记的来源一样能用
/// </remarks>
public sealed class FormOptionsTests : IDisposable
{
    /// <summary>
    /// 从各种来源取选项的调岗单
    /// </summary>
    /// <remarks>
    /// 交接人可输入下拉、部门下拉、地区级联、抄送部门级联多选、正文可提及用户，明细子表里各带一个用户
    /// </remarks>
    private const string TransferSchema = """
        {"schemaVersion":1,"settings":{},"children":[
          {"id":"n-owner","type":"field","kind":"combobox","key":"owner","basic":{"label":"Owner"},"data":{"optionSource":"users"}},
          {"id":"n-dept","type":"field","kind":"select","key":"dept","basic":{"label":"Department"},"data":{"optionSource":"departments"}},
          {"id":"n-region","type":"field","kind":"cascader","key":"region","basic":{"label":"Region"},"data":{"optionSource":"dict:region"}},
          {"id":"n-copies","type":"field","kind":"cascader","key":"copies","basic":{"label":"Copies"},"data":{"optionSource":"departments","multiple":true}},
          {"id":"n-note","type":"field","kind":"mention","key":"note","basic":{"label":"Note"},"data":{"optionSource":"users"}},
          {"id":"n-items","type":"container","kind":"subtable","key":"items","basic":{"title":"Items"},"regions":[{"children":[
            {"id":"n-item","type":"field","kind":"text","key":"item","basic":{"label":"Item"}},
            {"id":"n-keeper","type":"field","kind":"select","key":"keepers","basic":{"label":"Keepers"},"data":{"optionSource":"users","multiple":true}}
          ]}]}
        ]}
        """;

    // 写错的来源名：没有这种来源、没有这本字典、少了参数、多了参数
    private static readonly string[] _brokenSources = ["customers", "dict:nowhere", "dict", "users:all"];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string? token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, json);
    }

    private static async Task<JsonElement> OkAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var (status, json) = await SendAsync(server, method, path, body, token);
        Assert.True(status == expected, $"{path}: {(int)status} {json}");
        return json;
    }

    // 查一个来源，结果写成「值|名称|上级|完整名称|停用」便于对照
    private static async Task<List<string>> OptionsAsync(BasicAppTestServer server, string token, string query)
        => (await OkAsync(server, HttpMethod.Get, $"/api/form-options?{query}", null, token)).GetProperty("items").EnumerateArray()
            .Select(static o => string.Join('|', o.GetProperty("value").GetString(), o.GetProperty("label").GetString(), o.GetProperty("parent").GetString(), o.GetProperty("path").GetString(), o.GetProperty("disabled").GetBoolean() ? "off" : string.Empty))
            .ToList();

    // 建一本字典：north（下有 harbin、停用的 oldtown）与 south
    private static async Task<string> RegionAsync(BasicAppTestServer server, string token, string code = "region", string name = "Region")
    {
        var dict = (await OkAsync(server, HttpMethod.Post, "/api/dicts", new { code, name }, token, HttpStatusCode.Created)).GetProperty("id").GetString()!;
        async Task<string> ItemAsync(string item, string label, string? parentId, int order)
            => (await OkAsync(server, HttpMethod.Post, "/api/dict-items", new { dictId = dict, code = item, name = label, parentId, order }, token, HttpStatusCode.Created)).GetProperty("id").GetString()!;
        var north = await ItemAsync("north", "North", null, 1);
        await ItemAsync("harbin", "Harbin", north, 1);
        var oldtown = await ItemAsync("oldtown", "Old town", north, 2);
        await ItemAsync("south", "South", null, 2);
        await OkAsync(server, HttpMethod.Put, $"/api/dict-items/{oldtown}", new { name = "Old town", parentId = north, order = 2, status = "Disabled" }, token);
        return dict;
    }

    [Fact]
    public async Task Options_ComeFromTheCallersSide_AndKeepTheNamesOfDisabledValues()
    {
        var (server, platform, contoso) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var sample = await SampleTenant.CreateAsync(server, platform);
        var admin = await sample.AddOrganizationAsync();
        await OkAsync(server, HttpMethod.Post, "/api/users:disable", new { ids = new[] { sample.People["veteran"] } }, admin);
        var region = await RegionAsync(server, admin);
        await RegionAsync(server, platform, "shared", "Shared");
        // 普通成员没有任何表单权限也能查；没登录的不行
        var dev = await SampleTenant.LoginAsync(server, "dev");
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(server, HttpMethod.Get, "/api/form-options?source=users", null, null)).Status);

        // 用户：本租户在用的，名称带登录名，不带联系方式；运维支持成员与别的租户的人都不在里面
        var people = sample.People;
        Assert.Equal(
            ["admin", "dev", "hana", "lead", "manager", "recruiter"],
            (await OptionsAsync(server, dev, "source=users")).Select(static o => o.Split('(', ')') is [_, var login, ..] ? login : "admin"));
        var hana = $"{people["hana"]}|Northwind hana (hana)|||";
        Assert.Equal([hana], await OptionsAsync(server, dev, "source=users&keyword=hana"));
        var raw = (await OkAsync(server, HttpMethod.Get, "/api/form-options?source=users&keyword=hana", null, dev)).GetProperty("items")[0];
        Assert.Equal(["disabled", "label", "parent", "path", "value"], raw.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal));
        // 停用的人带回名称并标成停用；别的租户的人与不是 ID 的值查不到
        var stranger = (await OkAsync(server, HttpMethod.Get, "/api/auth:me", null, contoso)).GetProperty("user").GetProperty("id").GetString();
        Assert.Equal(
            [hana, $"{people["veteran"]}|Northwind veteran (veteran)|||off"],
            await OptionsAsync(server, dev, $"source=users&keyword=hana&values={people["veteran"]}&values={people["hana"]}&values={stranger}&values=nobody"));

        // 部门：停用的不列出，按值才带回来；别的租户与平台没有这些部门
        Assert.Equal(["hq|hq|||", "rd|rd|hq|hq / rd|", "hr|hr|hq|hq / hr|", "mkt|mkt|hq|hq / mkt|"], await OptionsAsync(server, dev, "source=departments"));
        Assert.Equal(["mkt|mkt|hq|hq / mkt|", "legacy|legacy|hq|hq / legacy|off"], await OptionsAsync(server, dev, "source=departments&keyword=MKT&values=legacy&values=mkt"));
        Assert.Empty(await OptionsAsync(server, contoso, "source=departments&values=hq"));
        Assert.Empty(await OptionsAsync(server, platform, "source=departments"));

        // 字典：本租户的与平台的都能用，别的租户的看不到；停用的项同样只按值带回
        Assert.Equal(["north|North|||", "harbin|Harbin|north|North / Harbin|", "south|South|||"], await OptionsAsync(server, dev, "source=dict:region"));
        Assert.Equal(["harbin|Harbin|north|North / Harbin|", "oldtown|Old town|north|North / Old town|off"], await OptionsAsync(server, dev, "source=dict:region&keyword=harb&values=oldtown"));
        Assert.Equal(3, (await OptionsAsync(server, dev, "source=dict:shared")).Count);
        Assert.Empty(await OptionsAsync(server, contoso, "source=dict:region&values=north"));
        Assert.Empty(await OptionsAsync(server, platform, "source=dict:region&values=north"));

        // 整本字典停用后没有可选的，选过的名称还在；业务下拉照旧没有选项
        await OkAsync(server, HttpMethod.Put, $"/api/dicts/{region}", new { name = "Region", status = "Disabled" }, admin);
        Assert.Equal(["south|South|||off"], await OptionsAsync(server, dev, "source=dict:region&values=south"));
        Assert.Empty((await OkAsync(server, HttpMethod.Get, "/api/dicts:options?code=region", null, dev)).GetProperty("items").EnumerateArray());

        // 没有这种来源
        var (unknown, unknownBody) = await SendAsync(server, HttpMethod.Get, "/api/form-options?source=customers", null, dev);
        Assert.Equal((HttpStatusCode.BadRequest, "FORMS_VALIDATION_006"), (unknown, unknownBody.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task Templates_ListUsableSources_AndRefuseToPublishBrokenOnes()
    {
        var (server, platform, contoso) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddScoped<IFormOptionSource, ColorSource>());
        await using var running = server;
        var sample = await SampleTenant.CreateAsync(server, platform);
        var admin = await SampleTenant.LoginAsync(server, "admin");
        var region = await RegionAsync(server, admin);
        await RegionAsync(server, platform, "shared", "Shared");

        // 能选的来源：用户、部门、本侧与平台启用的字典、别的包登记的；平台一侧没有部门，别的租户看不到这个租户的字典
        async Task<List<string>> SourcesAsync(string token)
            => (await OkAsync(server, HttpMethod.Get, "/api/form-templates:list-option-sources", null, token)).GetProperty("items").EnumerateArray()
                .Select(static s => string.Join('|', s.GetProperty("source").GetString(), s.GetProperty("name").GetString(), s.GetProperty("group").GetString())).ToList();
        var own = await SourcesAsync(admin);
        Assert.Equal(["users", "departments"], own.Select(static s => s.Split('|')[0]).Where(static s => s is "users" or "departments"));
        Assert.Contains(own, static s => s.StartsWith("dict:region|Region|", StringComparison.Ordinal) && s.Length > "dict:region|Region|".Length);
        Assert.Contains(own, static s => s.StartsWith("dict:shared|Shared|", StringComparison.Ordinal));
        Assert.Contains("colors|Colors|", own);
        Assert.DoesNotContain(await SourcesAsync(contoso), static s => s.StartsWith("dict:region|", StringComparison.Ordinal));
        Assert.DoesNotContain(await SourcesAsync(platform), static s => s.StartsWith("departments|", StringComparison.Ordinal) || s.StartsWith("dict:region|", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Get, "/api/form-templates:list-option-sources", null, await SampleTenant.LoginAsync(server, "dev"))).Status);
        Assert.Equal(["red|Red|||"], await OptionsAsync(server, admin, "source=colors"));

        // 草稿随便存，发布时核对来源，子表里的字段也算
        async Task<(HttpStatusCode Status, JsonElement Body)> PublishAsync(string code, string schema)
        {
            var draft = await OkAsync(server, HttpMethod.Post, "/api/form-templates", new { templateCode = code, templateName = code, draftSchema = schema }, admin, HttpStatusCode.Created);
            return await SendAsync(server, HttpMethod.Post, $"/api/form-templates/{draft.GetProperty("id").GetString()}:publish", new { concurrencyStamp = draft.GetProperty("concurrencyStamp").GetString() }, admin);
        }

        foreach (var (index, broken) in _brokenSources.Index())
        {
            var (refused, refusedBody) = await PublishAsync($"broken-{index}", TransferSchema.Replace("\"optionSource\":\"users\",\"multiple\"", $"\"optionSource\":\"{broken}\",\"multiple\"", StringComparison.Ordinal));
            Assert.Equal((HttpStatusCode.BadRequest, "FORMS_VALIDATION_006"), (refused, refusedBody.GetProperty("code").GetString()));
            Assert.Contains("Keepers", refusedBody.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }

        var (published, publishedBody) = await PublishAsync("transfer", TransferSchema);
        Assert.True(published == HttpStatusCode.OK, publishedBody.ToString());
        // 停用的字典没得选，不让发布
        await OkAsync(server, HttpMethod.Put, $"/api/dicts/{region}", new { name = "Region", status = "Disabled" }, admin);
        Assert.Equal("FORMS_VALIDATION_006", (await PublishAsync("late", TransferSchema)).Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Submissions_OnlyTakeNewValuesFromTheSource()
    {
        var (server, platform, contoso) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var sample = await SampleTenant.CreateAsync(server, platform);
        var admin = await sample.AddOrganizationAsync();
        await RegionAsync(server, admin);
        await WorkflowFormsTests.TemplateAsync(server, admin, "transfer", TransferSchema);
        var (hana, lead, manager) = (sample.People["hana"], sample.People["lead"], sample.People["manager"]);
        var document = new JsonObject
        {
            ["id"] = "x",
            ["name"] = "tests-transfer",
            ["displayName"] = "Transfer",
            ["nodes"] = new JsonArray(
                new JsonObject { ["id"] = "start", ["activityType"] = "Start" },
                new JsonObject
                {
                    ["id"] = "approve",
                    ["activityType"] = "UserTask",
                    ["displayName"] = "Review",
                    ["properties"] = new JsonObject
                    {
                        ["AssigneeRules"] = new JsonArray(new JsonObject { ["type"] = "User", ["values"] = new JsonArray(manager.ToString()) }),
                        ["FormFields"] = new JsonObject { ["dept"] = "Write", ["owner"] = "Write", ["items"] = "Write", ["region"] = "Write" },
                    },
                },
                new JsonObject { ["id"] = "end", ["activityType"] = "End", ["properties"] = new JsonObject { ["Outcome"] = "approved" } }),
            ["transitions"] = new JsonArray(
                new JsonObject { ["id"] = "t1", ["sourceNodeId"] = "start", ["targetNodeId"] = "approve" },
                new JsonObject { ["id"] = "t2", ["sourceNodeId"] = "approve", ["targetNodeId"] = "end" }),
            ["properties"] = new JsonObject { ["form"] = new JsonObject { ["template"] = "transfer" }, ["starters"] = new JsonObject { ["users"] = new JsonArray(hana.ToString()) } },
        };
        var draft = (await OkAsync(server, HttpMethod.Post, "/api/workflow-definitions", new { document = document.ToJsonString() }, admin, HttpStatusCode.Created)).GetProperty("id").GetString();
        await OkAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draft}:publish", new { }, admin);

        var starter = await SampleTenant.LoginAsync(server, "hana");
        var version = (await OkAsync(server, HttpMethod.Get, "/api/workflow-launches:get-form?name=tests-transfer", null, starter)).GetProperty("version").GetInt32();
        Task<(HttpStatusCode Status, JsonElement Body)> StartAsync(string data)
            => SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", new { name = "tests-transfer", version, data }, starter);

        // 别的租户的人、停用的部门、没有的值、对不上的路径与停用的项都不收，报错指到字段
        var stranger = (await OkAsync(server, HttpMethod.Get, "/api/auth:me", null, contoso)).GetProperty("user").GetProperty("id").GetString();
        foreach (var (data, label) in new[]
        {
            ($$"""{"owner":"{{stranger}}"}""", "Owner"),
            ("""{"owner":"hana"}""", "Owner"),
            ("""{"dept":"legacy"}""", "Department"),
            ("""{"dept":"sales"}""", "Department"),
            ("""{"region":["south","harbin"]}""", "Region"),
            ("""{"region":["north","oldtown"]}""", "Region"),
            ("""{"copies":[["hq","rd"],["hq","legacy"]]}""", "Copies"),
            ("""{"copies":["rd"]}""", "Copies"),
            ($$"""{"items":[{"item":"Laptop","keepers":["{{lead}}"]},{"item":"Badge","keepers":["{{lead}}","{{stranger}}"]}]}""", "Items #2 · Keepers"),
        })
        {
            var (refused, refusedBody) = await StartAsync(data);
            Assert.True(refused == HttpStatusCode.BadRequest, $"{data}: {refusedBody}");
            Assert.Equal("FORMS_VALIDATION_003", refusedBody.GetProperty("code").GetString());
            Assert.Contains(label, refusedBody.GetProperty("detail").GetString(), StringComparison.Ordinal);
        }

        // 正文里提到谁不核对；没选的不算
        var (started, instance) = await StartAsync($$"""{"owner":"{{lead}}","dept":"rd","region":["north","harbin"],"copies":[["hq","rd"],["hq"]],"note":"Ask @nobody","items":[{"item":"Laptop","keepers":["{{lead}}"]},{"item":"Badge","keepers":[]}]}""");
        Assert.True(started == HttpStatusCode.OK, instance.ToString());

        // 填完之后人与部门停用了：办理人不改它们照样办得了，新选停用的不行
        await OkAsync(server, HttpMethod.Post, "/api/users:disable", new { ids = new[] { lead } }, admin);
        var headquarters = Assert.Single((await OkAsync(server, HttpMethod.Get, "/api/departments:tree", null, admin)).GetProperty("items").EnumerateArray());
        var research = headquarters.GetProperty("children").EnumerateArray().Select(static d => d.GetProperty("department")).Single(static d => d.GetProperty("code").GetString() == "rd").GetProperty("id").GetString();
        await OkAsync(server, HttpMethod.Put, $"/api/departments/{research}", new { name = "rd", leaderUserId = manager, order = 10, status = "Disabled" }, admin);
        var reviewer = await SampleTenant.LoginAsync(server, "manager");
        var taskId = Assert.Single((await OkAsync(server, HttpMethod.Post, "/api/tasks:list", new { page = new { index = 1, size = 50 } }, reviewer)).GetProperty("items").EnumerateArray()).GetProperty("id").GetString();
        Task<(HttpStatusCode Status, JsonElement Body)> CompleteAsync(string variables)
            => SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:complete", new { outcome = "approved", variables }, reviewer);
        Assert.Equal("FORMS_VALIDATION_003", (await CompleteAsync($$"""{"items":[{"item":"Laptop","keepers":["{{sample.People["veteran"]}}","{{stranger}}"]}]}""")).Body.GetProperty("code").GetString());
        Assert.Equal("FORMS_VALIDATION_003", (await CompleteAsync("""{"dept":"legacy"}""")).Body.GetProperty("code").GetString());
        // 子表里挪了行、删了行，原来选的停用的人还算原来就有的
        var (completed, completedBody) = await CompleteAsync($$"""{"owner":"{{lead}}","dept":"rd","region":["south"],"items":[{"item":"Badge","keepers":["{{hana}}"]},{"item":"Laptop","keepers":["{{lead}}"]}]}""");
        Assert.True(completed == HttpStatusCode.OK, completedBody.ToString());
    }

    /// <summary>
    /// 别的包登记的来源
    /// </summary>
    private sealed class ColorSource : IFormOptionSource
    {
        private static readonly FormOption[] _colors = [new("red", "Red"), new("grey", "Grey", Disabled: true)];

        public string Kind => "colors";

        public Task<IReadOnlyList<FormOptionSourceInfo>> SourcesAsync(InvocationContext context)
            => Task.FromResult<IReadOnlyList<FormOptionSourceInfo>>([new("colors", "Colors")]);

        public Task<IReadOnlyList<FormOption>> ListAsync(string argument, string? keyword, InvocationContext context)
            => Task.FromResult<IReadOnlyList<FormOption>>(_colors.Where(static c => !c.Disabled).ToList());

        public Task<IReadOnlyList<FormOption>> FindAsync(string argument, IReadOnlyCollection<string> values, InvocationContext context)
            => Task.FromResult<IReadOnlyList<FormOption>>(_colors.Where(c => values.Contains(c.Value)).ToList());
    }
}
