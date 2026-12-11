// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证代码生成的演示种子：外部数据源、表配置与列配置、生成历史
/// </summary>
/// <remarks>
/// 看 <c>BasicApp:Seed:EnableDemoData</c>，打开才写，只在平台一侧；表配置的生成结果与历史对得上，种子不连外部库
/// 只首写：再跑不重复、删掉的不补
/// </remarks>
public sealed class DemoCodeGenerationSeedTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string path, string token)
    {
        var (response, page) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, """{"page":{"index":1,"size":100}}""", token));
        Assert.True(response.StatusCode == HttpStatusCode.OK, page.GetRawText());
        return [.. page.GetProperty("items").EnumerateArray()];
    }

    private static HashSet<string> Strings(IEnumerable<JsonElement> items, string field) => [.. items.Select(i => i.GetProperty(field).GetString()!)];

    private static JsonElement One(IEnumerable<JsonElement> items, string field, string value) => items.Single(i => i.GetProperty(field).GetString() == value);

    [Fact]
    public async Task DataSourcesTablesAndHistories_CoverEveryState_AndHangTogether_AndAreWrittenOnce()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");

        // 数据源：四种库、启用与停用、测试成功失败与从没测过，地址都是占位域名
        var sources = await ListAsync(server, "/api/codegen-datasources:list", platform);
        Assert.Equal(["MySql", "Oracle", "PostgreSql", "SqlServer"], Strings(sources, "databaseType").Order(StringComparer.Ordinal));
        Assert.Equal(["Active", "Disabled"], Strings(sources, "status").Order(StringComparer.Ordinal));
        Assert.Single(sources, static s => s.GetProperty("isDefault").GetBoolean());
        Assert.All(sources, static s => Assert.EndsWith(".example.com", s.GetProperty("host").GetString(), StringComparison.Ordinal));
        Assert.Contains(sources, static s => s.GetProperty("lastTestAt").ValueKind == JsonValueKind.Null);
        Assert.Contains(sources, static s => s.GetProperty("lastTestAt").ValueKind != JsonValueKind.Null && s.GetProperty("lastTestResult").GetBoolean());
        Assert.Contains(sources, static s => s.GetProperty("lastTestAt").ValueKind != JsonValueKind.Null && !s.GetProperty("lastTestResult").GetBoolean());
        var sourceIds = Strings(sources, "id");

        // 表配置：主库与外部库的都有，三种生成模式、启用与停用、已生成与未生成
        var tables = await ListAsync(server, "/api/codegen-tables:list", platform);
        Assert.InRange(tables.Count, 10, 30);
        Assert.Equal(["MasterDetail", "Single", "Tree"], Strings(tables, "templateType").Order(StringComparer.Ordinal));
        Assert.Equal(["Active", "Disabled"], Strings(tables, "status").Order(StringComparer.Ordinal));
        Assert.Equal(["Generated", "NotGenerated"], Strings(tables, "generationStatus").Order(StringComparer.Ordinal));
        Assert.Equal(["ExistingPackage", "NewPackage"], Strings(tables, "target").Order(StringComparer.Ordinal));
        Assert.Contains(tables, static t => t.GetProperty("dataSourceId").ValueKind == JsonValueKind.Null);
        Assert.All(tables.Where(static t => t.GetProperty("dataSourceId").ValueKind == JsonValueKind.String), t => Assert.Contains(t.GetProperty("dataSourceId").GetString()!, sourceIds));
        var tableIds = Strings(tables, "id");
        Assert.All(tables.Where(static t => t.GetProperty("masterTableId").ValueKind == JsonValueKind.String), t => Assert.Contains(t.GetProperty("masterTableId").GetString()!, tableIds));

        // 客户表的列：字典、常量、关联树都绑好了
        var customer = One(tables, "tableName", "crm_customer");
        var (_, detail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/codegen-tables/{customer.GetProperty("id").GetString()}", token: platform));
        var columns = detail.GetProperty("columns").EnumerateArray().ToList();
        var level = One(columns, "columnName", "level");
        Assert.Equal("DictSelector", level.GetProperty("dictSelectorType").GetString());
        Assert.Equal("demo_customer_level", level.GetProperty("dictCode").GetString());
        Assert.Equal("ConstSelector", One(columns, "columnName", "source").GetProperty("dictSelectorType").GetString());
        var department = One(columns, "columnName", "owner_department_id");
        Assert.Equal("TreeSelector", department.GetProperty("dictSelectorType").GetString());
        Assert.Equal(One(tables, "tableName", "sys_department").GetProperty("id").GetString(), department.GetProperty("relationTableId").GetString());
        var followup = One(tables, "tableName", "crm_followup");
        var (_, followupDetail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/codegen-tables/{followup.GetProperty("id").GetString()}", token: platform));
        var relation = One(followupDetail.GetProperty("columns").EnumerateArray(), "columnName", "customer_id");
        Assert.Equal("TableSelector", relation.GetProperty("dictSelectorType").GetString());
        Assert.Equal(customer.GetProperty("id").GetString(), relation.GetProperty("relationTableId").GetString());

        // 生成历史：成败都有、都挂在表配置上；已生成的表最近生成时间是它最后一次成功
        var histories = await ListAsync(server, "/api/codegen-histories:list", platform);
        Assert.InRange(histories.Count, 10, 30);
        Assert.Equal(["Failed", "Generated"], Strings(histories, "generationStatus").Order(StringComparer.Ordinal));
        Assert.Equal(["Project", "Zip"], Strings(histories, "deliveryType").Order(StringComparer.Ordinal));
        Assert.All(histories, h => Assert.Contains(h.GetProperty("tableId").GetString()!, tableIds));
        // 产物包都已到期：不出可下载的包
        Assert.All(histories.Where(static h => h.GetProperty("packageExpiresAt").ValueKind != JsonValueKind.Null), static h => Assert.True(h.GetProperty("packageExpiresAt").GetDateTimeOffset() < DateTimeOffset.UtcNow));
        foreach (var table in tables)
        {
            var succeeded = histories.Where(h => h.GetProperty("tableId").GetString() == table.GetProperty("id").GetString() && h.GetProperty("generationStatus").GetString() == "Generated").ToList();
            if (table.GetProperty("generationStatus").GetString() == "Generated")
            {
                Assert.Equal(succeeded.Max(static h => h.GetProperty("generatedAt").GetDateTimeOffset()), table.GetProperty("lastGeneratedAt").GetDateTimeOffset());
            }
            else
            {
                Assert.Empty(succeeded);
            }
        }

        var failed = histories.First(static h => h.GetProperty("generationStatus").GetString() == "Failed");
        var (_, failedDetail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/codegen-histories/{failed.GetProperty("id").GetString()}", token: platform));
        Assert.StartsWith("CODEGENERATION_", failedDetail.GetProperty("errorMessage").GetString(), StringComparison.Ordinal);
        var generated = histories.First(static h => h.GetProperty("generationStatus").GetString() == "Generated");
        var (_, generatedDetail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/codegen-histories/{generated.GetProperty("id").GetString()}", token: platform));
        Assert.Equal(generated.GetProperty("fileCount").GetInt32(), generatedDetail.GetProperty("generatedFiles").GetArrayLength());
        Assert.NotEqual(JsonValueKind.Null, generatedDetail.GetProperty("tableSnapshot").ValueKind);

        // 种子不连外部库：测试时间仍是写进去的那些
        var sourcesAfter = await ListAsync(server, "/api/codegen-datasources:list", platform);
        Assert.Equal(sources.Select(static s => s.GetProperty("lastTestAt").GetRawText()), sourcesAfter.Select(static s => s.GetProperty("lastTestAt").GetRawText()));

        // 删掉一张表配置，再跑种子：不补、不重复
        var legacy = One(tables, "tableName", "crm_legacy_quote").GetProperty("id").GetString();
        var (deleted, deletedBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/codegen-tables?ids={legacy}", token: platform));
        Assert.True(deleted.StatusCode == HttpStatusCode.OK, deletedBody.GetRawText());
        await server.RunSeedersAsync();
        Assert.Equal(sources.Count, (await ListAsync(server, "/api/codegen-datasources:list", platform)).Count);
        var tablesAgain = await ListAsync(server, "/api/codegen-tables:list", platform);
        Assert.Equal(tables.Count - 1, tablesAgain.Count);
        Assert.DoesNotContain(tablesAgain, static t => t.GetProperty("tableName").GetString() == "crm_legacy_quote");
        Assert.Equal(histories.Count, (await ListAsync(server, "/api/codegen-histories:list", platform)).Count);
    }
}
