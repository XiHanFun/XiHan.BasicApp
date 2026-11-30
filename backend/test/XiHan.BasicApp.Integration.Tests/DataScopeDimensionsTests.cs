// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Organization.Domain.Entities;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 数据范围的业务维度
/// </summary>
/// <remarks>
/// 夹具把岗位主键登记成维度 <c>test.position</c>：管理员给角色或用户覆盖挑取值后，列表（直查）、单条与修改（仓储）都只看得到范围内的岗位，范围外的按不存在处理；
/// 维度必须登记过、键有上限；没有用户级覆盖不能给维度取值；平台角色也能挑维度
/// </remarks>
public sealed class DataScopeDimensionsTests : IDisposable
{
    private const string Dimension = "test.position";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task RoleAndUserDimensionValues_NarrowListGetAndUpdate()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder =>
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
        var admin = (await AuthFlowTests.LoginAsync(server, "admin", "Admin@123456", "contoso")).GetProperty("accessToken").GetString()!;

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

        // 平台角色也能挑维度（数据范围仍只能全部）
        var auditor = (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/roles", """{"code":"auditor","name":"Auditor"}""", superadmin))).Body.GetProperty("id").GetString()!;
        var (platformUpdated, platformUpdatedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/roles/{auditor}", $$"""{"name":"Auditor","dimensions":[{"dimension":"{{Dimension}}","keys":["{{sales}}"]}]}""", superadmin));
        Assert.True(platformUpdated.StatusCode == HttpStatusCode.OK, platformUpdatedBody.ToString());
    }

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
