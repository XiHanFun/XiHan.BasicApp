// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using SqlSugar;
using XiHan.BasicApp.Access.Domain.Entities;
using XiHan.BasicApp.Access.Domain.Services;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 数据范围的业务维度
/// </summary>
/// <remarks>
/// 夹具把岗位主键登记成维度 <c>test.position</c>：管理员给角色或用户覆盖挑取值后，列表（直查）、单条与修改（仓储）都只看得到范围内的岗位，范围外的按不存在处理；
/// 维度必须登记过、键有上限；没有用户级覆盖不能给维度取值；平台角色也能挑维度
/// 几个角色的键合起来超过 1000 个照样过滤：键内联成字面量不占参数，Oracle 上每个 IN 列表不超过 1000 项（SqlSugar 分段，这里按各库译出的语句守住）
/// </remarks>
public sealed partial class DataScopeDimensionsTests : IDisposable
{
    private const string Dimension = "test.position";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task RoleAndUserDimensionValues_NarrowListGetAndUpdate()
    {
        var (server, admin) = await StartTenantAsync();
        await using var running = server;
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;

        async Task<string> CreatePosition(string code) => (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/positions", $$"""{"code":"{{code}}","name":"{{code}}"}""", admin))).Body.GetProperty("id").GetString()!;
        var sales = await CreatePosition("sales");
        var support = await CreatePosition("support");
        var finance = await CreatePosition("finance");
        var dave = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"dave","displayName":"dave","password":"User@123456"}""", admin))).Body.GetProperty("id").GetString()!;
        var lead = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"lead","name":"Lead"}""", admin))).Body.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{lead}:grant", """{"permissions":["organization.positions.read","organization.positions.update"]}""", admin))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{lead}:assign", $$"""{"userIds":["{{dave}}"]}""", admin))).Response.StatusCode);

        // 选择器：列出维度，按关键字搜、按键回显
        var (dimensions, dimensionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/data-scope-dimensions", token: admin));
        Assert.True(dimensions.StatusCode == HttpStatusCode.OK, dimensionsBody.ToString());
        Assert.Contains(dimensionsBody.GetProperty("items").EnumerateArray(), static d => d.GetProperty("code").GetString() == Dimension);
        var (_, searched) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/data-scope-dimensions:options?dimension={Dimension}&keyword=sup", token: admin));
        Assert.Equal([support], searched.GetProperty("items").EnumerateArray().Select(static o => o.GetProperty("key").GetString()).ToList());
        var (missingDimension, missingDimensionBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/data-scope-dimensions:options?dimension=nope", token: admin));
        Assert.Equal((HttpStatusCode.NotFound, "ACCESS_NOTFOUND_014"), (missingDimension.StatusCode, Code(missingDimensionBody)));

        async Task<List<string?>> VisiblePositions(string token)
        {
            var (list, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/positions:list", """{"sorts":[{"field":"code"}]}""", token));
            Assert.True(list.StatusCode == HttpStatusCode.OK, listBody.ToString());
            return listBody.GetProperty("items").EnumerateArray().Select(static p => p.GetProperty("code").GetString()).ToList();
        }

        // 没挑取值即不受限
        var daveToken = (await AuthFlowTests.LoginAsync(server, "dave", "User@123456", "contoso")).GetProperty("accessToken").GetString()!;
        Assert.Equal(["finance", "sales", "support"], await VisiblePositions(daveToken));

        // 角色挑了 sales、support：列表、单条、修改都只看得到这两个
        var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/roles/{lead}", $$"""{"name":"Lead","dimensions":[{"dimension":"{{Dimension}}","keys":["{{sales}}","{{support}}"]}]}""", admin));
        Assert.True(updated.StatusCode == HttpStatusCode.OK, updatedBody.ToString());
        var (_, roleDetail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/roles/{lead}", token: admin));
        var stored = Assert.Single(roleDetail.GetProperty("dimensions").EnumerateArray());
        Assert.Equal(new[] { sales, support }.Order(StringComparer.Ordinal).ToList(), stored.GetProperty("keys").EnumerateArray().Select(static k => k.GetString()!).ToList());
        Assert.Equal(["sales", "support"], await VisiblePositions(daveToken));
        Assert.Equal(HttpStatusCode.NotFound, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/positions/{finance}", token: daveToken))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/positions/{finance}", """{"name":"Nope"}""", daveToken))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/positions/{sales}", token: daveToken))).Response.StatusCode);
        Assert.Equal(["finance", "sales", "support"], await VisiblePositions(admin));

        // 维度必须登记过，键有上限
        var (unknown, unknownBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/roles/{lead}", """{"name":"Lead","dimensions":[{"dimension":"customer","keys":["1"]}]}""", admin));
        Assert.Equal((HttpStatusCode.BadRequest, "ACCESS_VALIDATION_061"), (unknown.StatusCode, Code(unknownBody)));
        var tooMany = JsonSerializer.Serialize(Enumerable.Range(0, 201).Select(static i => i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        var (invalid, invalidBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/roles/{lead}", $$"""{"name":"Lead","dimensions":[{"dimension":"{{Dimension}}","keys":{{tooMany}}}]}""", admin));
        Assert.Equal((HttpStatusCode.BadRequest, "ACCESS_VALIDATION_062"), (invalid.StatusCode, Code(invalidBody)));
        Assert.Equal(["sales", "support"], await VisiblePositions(daveToken));

        // 用户级覆盖取代角色：只看 finance；没有覆盖不能给维度取值；清除覆盖即回到角色
        var (overridden, overriddenBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/user-data-scopes:set", $$"""{"userId":"{{dave}}","dataScope":"All","dimensions":[{"dimension":"{{Dimension}}","keys":["{{finance}}"]}]}""", admin));
        Assert.True(overridden.StatusCode == HttpStatusCode.OK, overriddenBody.ToString());
        Assert.Equal(finance, overriddenBody.GetProperty("dimensions")[0].GetProperty("keys")[0].GetString());
        Assert.Equal(["finance"], await VisiblePositions(daveToken));
        var (withoutOverride, withoutOverrideBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/user-data-scopes:set", $$"""{"userId":"{{dave}}","dimensions":[{"dimension":"{{Dimension}}","keys":["{{finance}}"]}]}""", admin));
        Assert.Equal((HttpStatusCode.BadRequest, "ACCESS_VALIDATION_063"), (withoutOverride.StatusCode, Code(withoutOverrideBody)));
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/user-data-scopes:set", $$"""{"userId":"{{dave}}"}""", admin))).Response.StatusCode);
        Assert.Equal(["sales", "support"], await VisiblePositions(daveToken));

        // 删掉角色，它挑的取值一起删，不留没有主人的行
        async Task<int> ValuesOfAsync(string roleId) => await SettingsTestHost.InvokeAsync(server, "contoso", async ctx =>
        {
            var subject = Guid.Parse(roleId);
            var rows = await ctx.Services.GetRequiredService<IRepository<SysDataScopeDimensionValue, Guid>>().ListAsync(EntityQuery.All<SysDataScopeDimensionValue>(), ctx.CancellationToken);
            return rows.Count(v => v.SubjectId == subject);
        });
        Assert.Equal(2, await ValuesOfAsync(lead));
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{lead}:unassign", $$"""{"userIds":["{{dave}}"]}""", admin))).Response.StatusCode);
        var (_, removed) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/roles?ids={lead}", token: admin));
        Assert.Equal([lead], removed.GetProperty("succeeded").EnumerateArray().Select(static i => i.GetString()));
        Assert.Equal(0, await ValuesOfAsync(lead));

        // 平台角色也能挑维度（数据范围仍只能全部）
        var auditor = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"auditor","name":"Auditor"}""", superadmin))).Body.GetProperty("id").GetString()!;
        var (platformUpdated, platformUpdatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/roles/{auditor}", $$"""{"name":"Auditor","dimensions":[{"dimension":"{{Dimension}}","keys":["{{sales}}"]}]}""", superadmin));
        Assert.True(platformUpdated.StatusCode == HttpStatusCode.OK, platformUpdatedBody.ToString());
    }

    [Fact]
    public async Task KeysFromSeveralRoles_BeyondAThousand_StillNarrowListAndGet()
    {
        var (server, admin) = await StartTenantAsync();
        await using var running = server;
        async Task<string> CreatePosition(string code) => (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/positions", $$"""{"code":"{{code}}","name":"{{code}}"}""", admin))).Body.GetProperty("id").GetString()!;
        var sales = await CreatePosition("sales");
        var support = await CreatePosition("support");
        var finance = await CreatePosition("finance");
        var dave = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/users", """{"userName":"dave","displayName":"dave","password":"User@123456"}""", admin))).Body.GetProperty("id").GetString()!;

        // 六个角色各挑满 200 个键，并集 1200 个：sales、support 各在一个角色里，其余是不存在的岗位
        const int Roles = 6;
        for (var i = 0; i < Roles; i++)
        {
            var role = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", $$"""{"code":"reader{{i}}","name":"Reader {{i}}"}""", admin))).Body.GetProperty("id").GetString()!;
            Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{role}:grant", """{"permissions":["organization.positions.read"]}""", admin))).Response.StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/roles/{role}:assign", $$"""{"userIds":["{{dave}}"]}""", admin))).Response.StatusCode);
            var keys = Enumerable.Range(0, 200).Select(_ => Guid.NewGuid().ToString("D")).ToList();
            keys[0] = i switch
            {
                0 => sales,
                1 => support,
                _ => keys[0],
            };
            var body = JsonSerializer.Serialize(new { name = $"Reader {i}", dimensions = new[] { new { dimension = Dimension, keys } } });
            var (updated, updatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/roles/{role}", body, admin));
            Assert.True(updated.StatusCode == HttpStatusCode.OK, updatedBody.ToString());
        }

        var daveToken = (await AuthFlowTests.LoginAsync(server, "dave", "User@123456", "contoso")).GetProperty("accessToken").GetString()!;
        var resolved = 0;
        (await server.InvokeAsync(async ctx =>
        {
            resolved = (await DataScopeQuery.ResolveAsync(ctx)).KeysOf(Dimension).TryGetValue(out var keys) ? keys.Count : -1;
            return Result.Success();
        }, daveToken, new Dictionary<string, string>(StringComparer.Ordinal) { ["xihan.tenant"] = "contoso" })).ThrowIfFailure();
        Assert.Equal(Roles * DataScopeDimensionValueService.MaxKeysPerDimension, resolved);

        // 列表（直查）与单条（仓储）都按这 1200 个键过滤
        var (list, listBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/positions:list", """{"sorts":[{"field":"code"}]}""", daveToken));
        Assert.True(list.StatusCode == HttpStatusCode.OK, listBody.ToString());
        Assert.Equal(["sales", "support"], listBody.GetProperty("items").EnumerateArray().Select(static p => p.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/positions/{support}", token: daveToken))).Response.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/positions/{finance}", token: daveToken))).Response.StatusCode);
    }

    [Theory]
    [InlineData(DatabaseProviders.PostgreSql)]
    [InlineData(DatabaseProviders.MySql)]
    [InlineData(DatabaseProviders.SqlServer)]
    [InlineData(DatabaseProviders.Oracle)]
    [InlineData(DatabaseProviders.Sqlite)]
    public void ManyKeys_AreInlined_AndEachInListStaysWithinOraclesLimit(string provider)
    {
        // 不连库，只看各库译出的语句：业务维度、按归属人与按创建人三种条件，2500 个键
        var services = new ServiceCollection();
        services.AddDataScopedEntity<SysPosition, Guid>(Dimension, static p => p.Id);
        using var registered = services.BuildServiceProvider();
        var column = registered.GetRequiredService<DataScopedColumn<SysPosition>>();
        var ids = Enumerable.Range(0, 2500).Select(static _ => Guid.NewGuid()).ToHashSet();
        var keys = ids.Select(static id => id.ToString("D")).ToHashSet(StringComparer.Ordinal);
        var decision = new DataScopeDecision(false, ids, new HashSet<Guid>());
        var type = DatabaseProviders.Parse(provider);
        using var client = new SqlSugarClient(SqlSugarConventions.Apply(new ConnectionConfig { DbType = type, ConnectionString = type == SqlSugar.DbType.PostgreSQL ? "Host=probe" : "Data Source=probe", IsAutoCloseConnection = true }));
        foreach (var (sql, parameters) in new[]
        {
            client.Queryable<SysPosition>().Where(column.Predicate(keys)!).ToSql(),
            client.Queryable<SysPosition>().ApplyDataScope(decision, static p => p.Id).ToSql(),
            client.Queryable<SysPosition>().ApplyDataScopeByCreator(decision, static p => p.CreatedBy).ToSql(),
        })
        {
            // 值内联成字面量、不占参数（SQL Server 至多 2100 个参数）；Oracle 的每个 IN 列表不超过 1000 项，分段合起来一个不少
            Assert.Empty(parameters);
            var lists = InListPattern().Matches(sql).Select(static m => m.Groups[1].Value.Split(',').Length).ToList();
            Assert.Equal(ids.Count, lists.Sum());
            if (type == SqlSugar.DbType.Oracle)
            {
                Assert.All(lists, static n => Assert.InRange(n, 1, 1000));
            }
        }
    }

    /// <summary>
    /// 建租户 contoso 并初始化管理员
    /// </summary>
    /// <returns>宿主与租户管理员的令牌</returns>
    private async Task<(BasicAppTestServer Server, string Admin)> StartTenantAsync()
    {
        var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddDataScopeDimension<PositionDimension>();
            builder.Services.AddDataScopedEntity<SysPosition, Guid>(Dimension, static p => p.Id);
        });
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var enterpriseId = await EditionsTests.EditionIdAsync(server, superadmin, "enterprise");
        var (created, createdBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/tenants", $$"""{"tenantId":"contoso","name":"Contoso","editionId":"{{enterpriseId}}"}""", superadmin));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var tenantId = createdBody.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/tenants/{tenantId}:initialize-admin", """{"userName":"admin","password":"Admin@123456"}""", superadmin))).Response.StatusCode);
        return (server, (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "contoso")).GetProperty("accessToken").GetString()!);
    }

    [GeneratedRegex(@" IN \(([^)]*)\)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InListPattern();

    private static string? Code(JsonElement body) => body.ValueKind == JsonValueKind.Object && body.TryGetProperty("code", out var code) ? code.GetString() : null;

    /// <summary>
    /// 夹具维度：岗位
    /// </summary>
    /// <param name="positions">岗位仓储</param>
    private sealed class PositionDimension(IRepository<SysPosition, Guid> positions) : IDataScopeDimension
    {
        public string Code => Dimension;

        public string LabelKey => Dimension;

        public async ValueTask<Result<IReadOnlyList<DataScopeDimensionOption>>> SearchAsync(DataScopeDimensionQuery query, InvocationContext context)
        {
            var all = await positions.ListAsync(EntityQuery.All<SysPosition>(), context.CancellationToken).ConfigureAwait(false);
            var options = all
                .Where(p => query.Keys is { } keys ? keys.Contains(p.Id.ToString("D")) : query.Keyword is not { } keyword || p.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase))
                .Select(static p => new DataScopeDimensionOption(p.Id.ToString("D"), p.Name))
                .ToList();
            return Result.Success<IReadOnlyList<DataScopeDimensionOption>>(options);
        }
    }
}
