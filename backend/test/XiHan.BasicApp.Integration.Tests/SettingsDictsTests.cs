// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.Framework.Persistence.Abstractions.Queries;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证字典与字典项的约束、选项与删除守护
/// </summary>
/// <remarks>
/// 编码平台与租户之间也不重、树形项（同字典、无环）、缺省项唯一、元数据必须是 JSON、选项深度优先展平且停用项标出、
/// 停用字典没有选项也不能加项、删除的守护（有项的字典、有下级的项、另一侧的字典）、选项只要求已登录；
/// 各包登记的内建字典：种子对齐名称与登记的项、状态与运营另加的项归运营，内建字典与登记的项不能删；
/// 后端经 IDictItemReader 读平台字典的项（含附加值），改动即见，停用的字典与没有的编码都是空
/// </remarks>
public sealed class SettingsDictsTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<string> CreateItemAsync(BasicAppTestServer server, string token, string dictId, string code, string name, string? parentId = null, bool isDefault = false, int order = 0)
    {
        var parent = parentId is null ? "null" : $"\"{parentId}\"";
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items", $$"""{"dictId":"{{dictId}}","code":"{{code}}","name":"{{name}}","parentId":{{parent}},"isDefault":{{(isDefault ? "true" : "false")}},"order":{{order}}}""", token));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return body.GetProperty("id").GetString()!;
    }

    [Fact]
    public async Task Dicts_TreeItems_Options_AndGuards()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;

        // 平台字典；租户不能再用同一个编码（字典不覆盖）
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts", """{"code":"customer_level","name":"Customer level","category":"crm"}""", platform));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var levelId = createdBody.GetProperty("id").GetString()!;
        var (taken, takenBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts", """{"code":"customer_level","name":"Mine"}""", tenant));
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_002", takenBody.GetProperty("code").GetString());
        await CreateItemAsync(server, platform, levelId, "vip", "VIP", order: 1);
        await CreateItemAsync(server, platform, levelId, "normal", "Normal", isDefault: true, order: 2);

        // 租户字典：树形项，深度优先、同级按排序号
        var (region, regionBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts", """{"code":"region","name":"Region"}""", tenant));
        Assert.Equal(HttpStatusCode.Created, region.StatusCode);
        var regionId = regionBody.GetProperty("id").GetString()!;
        var east = await CreateItemAsync(server, tenant, regionId, "east", "East", isDefault: true, order: 1);
        var shanghai = await CreateItemAsync(server, tenant, regionId, "shanghai", "Shanghai", parentId: east, order: 2);
        await CreateItemAsync(server, tenant, regionId, "hangzhou", "Hangzhou", parentId: east, order: 1);
        var north = await CreateItemAsync(server, tenant, regionId, "north", "North", order: 2);
        var (platformTaken, platformTakenBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts", """{"code":"region","name":"Platform region"}""", platform));
        Assert.Equal(HttpStatusCode.Conflict, platformTaken.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_002", platformTakenBody.GetProperty("code").GetString());

        var (items, itemsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/dict-items:tree?dictId={regionId}", token: tenant));
        Assert.Equal(HttpStatusCode.OK, items.StatusCode);
        var rows = itemsBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["east", "hangzhou", "shanghai", "north"], rows.Select(static r => r.GetProperty("code").GetString()).ToList());
        Assert.Equal([0, 1, 1, 0], rows.Select(static r => r.GetProperty("depth").GetInt32()).ToList());

        // 分页列表：按 dictId 筛选、关键字匹配编码 / 名称 / 附加值、缺省按排序号再编码，层级照样给；不筛字典时两侧可见的项都在
        var (paged, pagedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items:list", $$$"""{"filters":[{"field":"dictId","operator":"eq","value":"{{{regionId}}}"}],"page":{"index":1,"size":3}}""", tenant));
        Assert.Equal(HttpStatusCode.OK, paged.StatusCode);
        Assert.Equal(4, pagedBody.GetProperty("total").GetInt64());
        Assert.Equal(["east", "hangzhou", "north"], pagedBody.GetProperty("items").EnumerateArray().Select(static r => r.GetProperty("code").GetString()).ToList());
        Assert.Equal([0, 1, 0], pagedBody.GetProperty("items").EnumerateArray().Select(static r => r.GetProperty("depth").GetInt32()).ToList());
        var (searched, searchedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items:list", $$"""{"filters":[{"field":"dictId","operator":"eq","value":"{{regionId}}"}],"keyword":"zhou"}""", tenant));
        Assert.Equal(HttpStatusCode.OK, searched.StatusCode);
        Assert.Equal(["hangzhou"], searchedBody.GetProperty("items").EnumerateArray().Select(static r => r.GetProperty("code").GetString()).ToList());
        var (bothSides, bothSidesBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items:list", """{"sorts":[{"field":"code"}]}""", tenant));
        Assert.Equal(HttpStatusCode.OK, bothSides.StatusCode);
        Assert.Equal(["east", "general", "hangzhou", "normal", "north", "operations", "security", "shanghai", "vip", "workflow"], bothSidesBody.GetProperty("items").EnumerateArray().Select(static r => r.GetProperty("code").GetString()).ToList());
        var (badFilter, badFilterBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items:list", """{"filters":[{"field":"metadata","operator":"eq","value":"x"}]}""", tenant));
        Assert.Equal(HttpStatusCode.BadRequest, badFilter.StatusCode);
        Assert.Equal("SETTINGS_VALIDATION_001", badFilterBody.GetProperty("code").GetString());

        // 上级不合法：不同字典、自己、自己的下级
        var (cycle, cycleBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/dict-items/{east}", $$"""{"name":"East","parentId":"{{shanghai}}","isDefault":true,"order":1}""", tenant));
        Assert.Equal(HttpStatusCode.BadRequest, cycle.StatusCode);
        Assert.Equal("SETTINGS_VALIDATION_004", cycleBody.GetProperty("code").GetString());
        var (metadata, metadataBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items", $$"""{"dictId":"{{regionId}}","code":"west","name":"West","metadata":"not json"}""", tenant));
        Assert.Equal(HttpStatusCode.BadRequest, metadata.StatusCode);
        Assert.Equal("SETTINGS_VALIDATION_003", metadataBody.GetProperty("code").GetString());
        var (duplicateItem, duplicateItemBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items", $$"""{"dictId":"{{regionId}}","code":"north","name":"North again"}""", tenant));
        Assert.Equal(HttpStatusCode.Conflict, duplicateItem.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_003", duplicateItemBody.GetProperty("code").GetString());

        // 缺省项唯一：设北为缺省，东即取消；停用项照常给出并标出
        var (switched, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/dict-items/{north}", """{"name":"North","isDefault":true,"order":2,"status":"Disabled"}""", tenant));
        Assert.Equal(HttpStatusCode.OK, switched.StatusCode);
        var viewer = TestTokens.Issue("bob", "contoso", "guest");
        var (options, optionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/dicts:options?code=region", token: tenant));
        Assert.Equal(HttpStatusCode.OK, options.StatusCode);
        var list = optionsBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["east", "hangzhou", "shanghai", "north"], list.Select(static o => o.GetProperty("value").GetString()).ToList());
        Assert.Equal("east", list[2].GetProperty("parentValue").GetString());
        Assert.Equal(JsonValueKind.Null, list[0].GetProperty("parentValue").ValueKind);
        Assert.Equal(["north"], list.Where(static o => o.GetProperty("isDefault").GetBoolean()).Select(static o => o.GetProperty("value").GetString()).ToList());
        Assert.Equal(["north"], list.Where(static o => o.GetProperty("disabled").GetBoolean()).Select(static o => o.GetProperty("value").GetString()).ToList());

        // 选项只要求已登录：没有任何授予的角色也能取平台字典的选项；未知编码 404
        var (shared, sharedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/dicts:options?code=customer_level", token: viewer));
        Assert.Equal(HttpStatusCode.OK, shared.StatusCode);
        Assert.Equal(["vip", "normal"], sharedBody.GetProperty("items").EnumerateArray().Select(static o => o.GetProperty("value").GetString()).ToList());
        var (unknown, unknownBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/dicts:options?code=nothing", token: tenant));
        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
        Assert.Equal("SETTINGS_NOTFOUND_002", unknownBody.GetProperty("code").GetString());

        // 删除的守护：有下级的项、有项的字典、另一侧的字典
        var (parentDelete, parentDeleteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/dict-items?ids={east}", token: tenant));
        Assert.Equal(HttpStatusCode.OK, parentDelete.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_005", parentDeleteBody.GetProperty("failed")[0].GetProperty("code").GetString());
        var (dictDelete, dictDeleteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/dicts?ids={regionId}", token: tenant));
        Assert.Equal("SETTINGS_CONFLICT_004", dictDeleteBody.GetProperty("failed")[0].GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, dictDelete.StatusCode);
        var (foreignDelete, foreignDeleteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/dicts?ids={levelId}", token: tenant));
        Assert.Equal(HttpStatusCode.OK, foreignDelete.StatusCode);
        Assert.Equal("SETTINGS_DENIED_001", foreignDeleteBody.GetProperty("failed")[0].GetProperty("code").GetString());

        // 停用的字典：没有选项，也不能再加项
        var (disabled, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/dicts/{regionId}", """{"name":"Region","status":"Disabled"}""", tenant));
        Assert.Equal(HttpStatusCode.OK, disabled.StatusCode);
        var (empty, emptyBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/dicts:options?code=region", token: tenant));
        Assert.Equal(HttpStatusCode.OK, empty.StatusCode);
        Assert.Equal(0, emptyBody.GetProperty("items").GetArrayLength());
        var (closed, closedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items", $$"""{"dictId":"{{regionId}}","code":"west","name":"West"}""", tenant));
        Assert.Equal(HttpStatusCode.Conflict, closed.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_007", closedBody.GetProperty("code").GetString());

        // 平台看不到租户字典（各包登记的内建字典除外）
        var (platformList, platformListBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts:list", """{"page":{"index":1,"size":50}}""", platform));
        Assert.Equal(HttpStatusCode.OK, platformList.StatusCode);
        Assert.Equal(["customer_level"], platformListBody.GetProperty("items").EnumerateArray().Where(static d => !d.GetProperty("isBuiltIn").GetBoolean()).Select(static d => d.GetProperty("code").GetString()).ToList());
    }

    [Fact]
    public async Task BuiltInDicts_FromThePackageCatalog_AreAlignedAndProtected()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddDictCatalog("test",
        [
            new DictDescriptor("test.level", "Level", "test", "Built-in level", [new("low", "Low", "1"), new("high", "High", "2", IsDefault: true), new("urgent", "Urgent", "3", Parent: "high")], Order: 5),
        ]));
        await using var running = server;

        // 种子建成平台的内建字典：登记的项按登记顺序，缺省项首写
        var (listed, listedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts:list", """{"page":{"index":1,"size":50}}""", platform));
        Assert.Equal(HttpStatusCode.OK, listed.StatusCode);
        var dict = Assert.Single(listedBody.GetProperty("items").EnumerateArray(), static d => d.GetProperty("code").GetString() == "test.level");
        Assert.Equal((true, "Level", 5), (dict.GetProperty("isBuiltIn").GetBoolean(), dict.GetProperty("name").GetString(), dict.GetProperty("order").GetInt32()));
        var dictId = dict.GetProperty("id").GetString()!;
        async Task<List<JsonElement>> OptionsAsync()
        {
            var (response, body) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/dicts:options?code=test.level", token: platform));
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return body.GetProperty("items").EnumerateArray().ToList();
        }

        var options = await OptionsAsync();
        Assert.Equal(["low", "high", "urgent"], options.Select(static o => o.GetProperty("value").GetString()).ToList());
        Assert.Equal("high", options[2].GetProperty("parentValue").GetString());
        Assert.Equal(["high"], options.Where(static o => o.GetProperty("isDefault").GetBoolean()).Select(static o => o.GetProperty("value").GetString()).ToList());

        // 后端读到的项带附加值与上级编码；没有这本字典即空
        var reader = server.Services.GetRequiredService<IDictItemReader>();
        var values = await reader.PlatformItemsAsync("test.level", CancellationToken.None);
        Assert.Equal([("low", "1", (string?)null), ("high", "2", null), ("urgent", "3", "high")], values.Select(static v => (v.Code, v.Value, v.ParentCode)).ToList());
        Assert.Empty(await reader.PlatformItemsAsync("test.missing", CancellationToken.None));

        // 内建字典与登记的项不能删；运营另加的项照常删
        var (dictDelete, dictDeleteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/dicts?ids={dictId}", token: platform));
        Assert.Equal(HttpStatusCode.OK, dictDelete.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_006", dictDeleteBody.GetProperty("failed")[0].GetProperty("code").GetString());
        var (tree, treeBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/dict-items:tree?dictId={dictId}", token: platform));
        Assert.Equal(HttpStatusCode.OK, tree.StatusCode);
        var low = treeBody.GetProperty("items").EnumerateArray().Single(static i => i.GetProperty("code").GetString() == "low").GetProperty("id").GetString()!;
        var (itemDelete, itemDeleteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/dict-items?ids={low}", token: platform));
        Assert.Equal(HttpStatusCode.OK, itemDelete.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_006", itemDeleteBody.GetProperty("failed")[0].GetProperty("code").GetString());
        var extra = await CreateItemAsync(server, platform, dictId, "extra", "Extra", order: 100);
        var kept = await CreateItemAsync(server, platform, dictId, "kept", "Kept", order: 110);
        var (extraDelete, extraDeleteBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/dict-items?ids={extra}", token: platform));
        Assert.Equal(HttpStatusCode.OK, extraDelete.StatusCode);
        Assert.Equal([extra], extraDeleteBody.GetProperty("succeeded").EnumerateArray().Select(static i => i.GetString()).ToList());

        // 运营改了名称、项名与状态后重新播种：名称与登记的项对齐回来，状态与另加的项不动
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/dicts/{dictId}", """{"name":"Renamed","category":"test","order":5,"status":"Disabled"}""", platform))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/dict-items/{low}", """{"name":"Lowest","value":"0","order":10}""", platform))).Response.StatusCode);
        await server.RunSeedersAsync(["settings.dicts"]);
        var (again, againBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/dicts/{dictId}", token: platform));
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal(("Level", "Disabled"), (againBody.GetProperty("name").GetString(), againBody.GetProperty("status").GetString()));
        var (items, itemsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/dict-items:tree?dictId={dictId}", token: platform));
        Assert.Equal(HttpStatusCode.OK, items.StatusCode);
        var rows = itemsBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["low", "high", "urgent", "kept"], rows.Select(static r => r.GetProperty("code").GetString()).ToList());
        Assert.Equal(("Low", "1"), (rows[0].GetProperty("name").GetString(), rows[0].GetProperty("value").GetString()));
        Assert.Equal(kept, rows[3].GetProperty("id").GetString());

        // 字典停用后后端读不到项
        Assert.Empty(await reader.PlatformItemsAsync("test.level", CancellationToken.None));
    }

    [Fact]
    public async Task BuiltInDicts_FirstWrite_TakesTheRegisteredStatusDescriptionAndMetadata()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Services.AddDictCatalog("test",
        [
            new DictDescriptor("test.color", "Color", "test", "Built-in color", [new("red", "Red", Description: "Warm", Metadata: """{"hex":"f00"}"""), new("blue", "Blue", IsEnabled: false)]),
            new DictDescriptor("test.idle", "Idle", "test", "Not in use yet", [new("only", "Only")], IsEnabled: false),
        ]));
        await using var running = server;
        var (_, listedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts:list", """{"page":{"index":1,"size":50}}""", platform));
        var dicts = listedBody.GetProperty("items").EnumerateArray().ToDictionary(static d => d.GetProperty("code").GetString()!);
        Assert.Equal(("Active", "Disabled"), (dicts["test.color"].GetProperty("status").GetString(), dicts["test.idle"].GetProperty("status").GetString()));

        var (_, treeBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/dict-items:tree?dictId={dicts["test.color"].GetProperty("id").GetString()}", token: platform));
        var items = treeBody.GetProperty("items").EnumerateArray().ToDictionary(static i => i.GetProperty("code").GetString()!);
        Assert.Equal(("Active", "Warm", """{"hex":"f00"}"""), (items["red"].GetProperty("status").GetString(), items["red"].GetProperty("description").GetString(), items["red"].GetProperty("metadata").GetString()));
        Assert.Equal("Disabled", items["blue"].GetProperty("status").GetString());

        // 运营启用后种子再跑不改回
        var idleId = dicts["test.idle"].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/dicts/{idleId}", """{"name":"Idle","category":"test","description":"Not in use yet","status":"Active"}""", platform))).Response.StatusCode);
        await server.RunSeedersAsync();
        var (_, relistedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts:list", """{"page":{"index":1,"size":50}}""", platform));
        Assert.Equal("Active", relistedBody.GetProperty("items").EnumerateArray().Single(static d => d.GetProperty("code").GetString() == "test.idle").GetProperty("status").GetString());
    }

    [Fact]
    public async Task DictItems_MoreThanOneQueryPage_AreAllListedAndChecked()
    {
        var (server, _, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dicts", """{"code":"big","name":"Big"}""", tenant));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var dictId = Guid.Parse(createdBody.GetProperty("id").GetString()!);
        var owner = createdBody.GetProperty("ownerTenantId").GetString()!;

        // 框架一次查询最多取 EntityQuery.DefaultMaxTake（1000）条：灌进多出一页的项，列表与编码查重都要看到全部
        const int count = EntityQuery.DefaultMaxTake + 5;
        await using (var scope = server.Services.CreateAsyncScope())
        {
            var client = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
            var rows = Enumerable.Range(0, count).Select(i => new SysDictItem
            {
                Id = Guid.NewGuid(),
                OwnerTenantId = owner,
                DictId = dictId,
                Code = $"item{i:D4}",
                Name = $"Item {i}",
                Order = i,
                ConcurrencyStamp = Guid.NewGuid().ToString("N"),
                CreatedAt = DateTimeOffset.UtcNow,
            }).ToList();
            // 分批写：SQL Server 一条语句最多 2100 个参数，时间列按参数传
            foreach (var chunk in rows.Chunk(200))
            {
                await client.Insertable(chunk.ToList()).ExecuteCommandAsync(TestContext.Current.CancellationToken);
            }
        }

        var (items, itemsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/dict-items:tree?dictId={dictId}", token: tenant));
        Assert.Equal(HttpStatusCode.OK, items.StatusCode);
        Assert.Equal(count, itemsBody.GetProperty("items").GetArrayLength());

        // 第二页里的编码照样查得出重复
        var last = $"item{count - 1:D4}";
        var (duplicate, duplicateBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/dict-items", $$"""{"dictId":"{{dictId}}","code":"{{last}}","name":"Again"}""", tenant));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("SETTINGS_CONFLICT_003", duplicateBody.GetProperty("code").GetString());
    }
}
