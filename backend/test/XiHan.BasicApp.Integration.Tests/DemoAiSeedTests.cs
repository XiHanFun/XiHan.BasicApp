// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.AI.Seeds;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证 AI 的演示种子：提供商、提示词、外部 MCP 服务、助手与两侧的知识文档
/// </summary>
/// <remarks>
/// 看 <c>BasicApp:Seed:EnableDemoData</c>，打开才写；助手只引用存在的提示词、提供商与工具，知识文档只有终态
/// 只首写：再跑不重复、删掉的不补；种子不连任何模型服务
/// </remarks>
public sealed class DemoAiSeedTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly FakeOpenAIHandler _model = new();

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

    [Fact]
    public async Task ProvidersPromptsAssistantsAndDocuments_CoverEveryState_AndHangTogether_AndAreWrittenOnce()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")], configure: _model.Attach);
        await server.RunSeedersAsync();
        var platform = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 提供商：启用与停用都有、恰好一个缺省，端点是占位域名或本机回环，有密钥的都是占位密钥
        var providers = await ListAsync(server, "/api/ai-providers:list", platform);
        Assert.InRange(providers.Count, 5, 30);
        Assert.Equal(["Active", "Disabled"], Strings(providers, "status").Order(StringComparer.Ordinal));
        var defaultProvider = Assert.Single(providers, static p => p.GetProperty("isDefault").GetBoolean());
        Assert.Equal("Active", defaultProvider.GetProperty("status").GetString());
        Assert.All(providers, static p => Assert.Matches(@"^https://[a-z0-9.-]+\.example\.com/|^http://127\.0\.0\.1:", p.GetProperty("endpoint").GetString()!));
        Assert.Contains(providers, static p => !p.GetProperty("hasApiKey").GetBoolean());
        var providerCodes = providers.ToDictionary(static p => p.GetProperty("code").GetString()!, StringComparer.Ordinal);

        // 提示词：分几类，启用与停用都有
        var prompts = await ListAsync(server, "/api/ai-prompts:list", platform);
        Assert.InRange(prompts.Count, 10, 30);
        Assert.Equal(["Active", "Disabled"], Strings(prompts, "status").Order(StringComparer.Ordinal));
        Assert.True(Strings(prompts, "category").Count >= 5);
        var promptCodes = prompts.ToDictionary(static p => p.GetProperty("code").GetString()!, StringComparer.Ordinal);

        // 外部 MCP 服务：四种密钥放法、启用与停用、开放给租户与只给平台的都有，地址是占位域名，密钥只告诉有没有
        var mcpServers = await ListAsync(server, "/api/mcp-servers:list", platform);
        Assert.Equal(["Active", "Disabled"], Strings(mcpServers, "status").Order(StringComparer.Ordinal));
        Assert.Equal(["Bearer", "Header", "None", "Query"], Strings(mcpServers, "authentication").Order(StringComparer.Ordinal));
        Assert.Equal(2, mcpServers.Select(static s => s.GetProperty("allowTenants").GetBoolean()).Distinct().Count());
        Assert.All(mcpServers, static s => Assert.Matches(@"^https://[a-z0-9-]+\.example\.com/", s.GetProperty("endpoint").GetString()!));
        Assert.All(mcpServers, static s => Assert.Equal(s.GetProperty("authentication").GetString() != "None", s.GetProperty("hasSecret").GetBoolean()));
        // 还没拉取过的没有工具；工具有放行与没放行的、只读与可能会改数据的
        var unsynced = Assert.Single(mcpServers, static s => s.GetProperty("syncedAt").ValueKind == JsonValueKind.Null);
        Assert.Equal(0, unsynced.GetProperty("toolCount").GetInt32());
        var mcpTools = await ListAsync(server, "/api/mcp-tools:list", platform);
        Assert.Equal(mcpServers.Sum(static s => s.GetProperty("toolCount").GetInt32()), mcpTools.Count);
        Assert.Equal(2, mcpTools.Select(static t => t.GetProperty("isApproved").GetBoolean()).Distinct().Count());
        Assert.Equal(2, mcpTools.Select(static t => t.GetProperty("isReadOnly").GetBoolean()).Distinct().Count());
        Assert.All(mcpTools, static t => Assert.Equal("object", JsonElement.Parse(t.GetProperty("inputSchema").GetString()!).GetProperty("type").GetString()));

        // 助手：启用的只引用启用的提示词与提供商，知识库提供商有嵌入模型，工具都在工具目录里
        var (_, toolsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/ai-assistants:tools", token: platform));
        var tools = Strings(toolsBody.GetProperty("items").EnumerateArray(), "name");
        var assistants = await ListAsync(server, "/api/ai-assistants:list", platform);
        Assert.InRange(assistants.Count, 10, 30);
        Assert.Equal(["Active", "Disabled"], Strings(assistants, "status").Order(StringComparer.Ordinal));
        Assert.Single(assistants, static a => a.GetProperty("isDefault").GetBoolean());
        Assert.Contains(assistants, static a => a.GetProperty("tools").GetArrayLength() > 0);
        Assert.Contains(assistants, static a => a.GetProperty("tools").EnumerateArray().Any(static t => t.GetString() == "web-search__search"));
        foreach (var assistant in assistants)
        {
            Assert.All(assistant.GetProperty("tools").EnumerateArray(), t => Assert.Contains(t.GetString()!, tools));
            var active = assistant.GetProperty("status").GetString() == "Active";
            if (assistant.GetProperty("promptCode").GetString() is { } prompt)
            {
                Assert.True(promptCodes.ContainsKey(prompt), prompt);
                Assert.True(!active || promptCodes[prompt].GetProperty("status").GetString() == "Active", prompt);
            }

            if (assistant.GetProperty("providerCode").GetString() is { } provider)
            {
                Assert.True(!active || providerCodes[provider].GetProperty("status").GetString() == "Active", provider);
            }

            if (assistant.GetProperty("enableKnowledge").GetBoolean() && active)
            {
                var knowledge = providerCodes[assistant.GetProperty("knowledgeProviderCode").GetString()!];
                Assert.Equal("Active", knowledge.GetProperty("status").GetString());
                Assert.NotNull(knowledge.GetProperty("embeddingModel").GetString());
            }
        }

        // 知识文档：两侧都有，只有已完成与失败，已完成的块数按原文长度、失败的带错误码
        var platformDocuments = await ListAsync(server, "/api/knowledge-documents:list", platform);
        var tenantDocuments = await ListAsync(server, "/api/knowledge-documents:list", admin);
        Assert.InRange(platformDocuments.Count, 5, 30);
        Assert.InRange(tenantDocuments.Count, 10, 30);
        Assert.Empty(Strings(platformDocuments, "title").Intersect(Strings(tenantDocuments, "title")));
        foreach (var document in platformDocuments.Concat(tenantDocuments))
        {
            Assert.True(providerCodes.ContainsKey(document.GetProperty("embeddingProviderCode").GetString()!));
            if (document.GetProperty("status").GetString() == "Indexed")
            {
                Assert.True(document.GetProperty("chunkCount").GetInt32() > 0);
                Assert.Equal(JsonValueKind.Null, document.GetProperty("errorCode").ValueKind);
            }
            else
            {
                Assert.Equal("Failed", document.GetProperty("status").GetString());
                Assert.Equal(0, document.GetProperty("chunkCount").GetInt32());
                Assert.StartsWith("AI_", document.GetProperty("errorCode").GetString(), StringComparison.Ordinal);
            }
        }

        Assert.Equal(["Failed", "Indexed"], Strings(platformDocuments, "status").Order(StringComparer.Ordinal));
        Assert.Equal(["Failed", "Indexed"], Strings(tenantDocuments, "status").Order(StringComparer.Ordinal));
        Assert.Equal(["PasteText", "UploadFile"], Strings(tenantDocuments, "sourceType").Order(StringComparer.Ordinal));
        var indexed = tenantDocuments.First(static d => d.GetProperty("status").GetString() == "Indexed");
        var (_, indexedDetail) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/knowledge-documents/{indexed.GetProperty("id").GetString()}", token: admin));
        Assert.Equal(DemoAiSeeder.ChunksOf(indexedDetail.GetProperty("rawContent").GetString()!), indexedDetail.GetProperty("chunkCount").GetInt32());

        // 删掉一个停用的提示词、一篇失败的文档与一个停用的外部服务，再跑种子：不补、不重复
        var legacy = promptCodes["legacy-faq"].GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/ai-prompts?ids={legacy}", token: platform))).Response.StatusCode);
        var failed = tenantDocuments.First(static d => d.GetProperty("status").GetString() == "Failed").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/knowledge-documents?ids={failed}", token: admin))).Response.StatusCode);
        var retired = mcpServers.First(static s => s.GetProperty("status").GetString() == "Disabled").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/mcp-servers?ids={retired}", token: platform))).Response.StatusCode);
        await server.RunSeedersAsync();
        Assert.Equal(mcpServers.Count - 1, (await ListAsync(server, "/api/mcp-servers:list", platform)).Count);
        Assert.Equal(providers.Count, (await ListAsync(server, "/api/ai-providers:list", platform)).Count);
        Assert.Equal(prompts.Count - 1, (await ListAsync(server, "/api/ai-prompts:list", platform)).Count);
        Assert.Equal(assistants.Count, (await ListAsync(server, "/api/ai-assistants:list", platform)).Count);
        Assert.Equal(platformDocuments.Count, (await ListAsync(server, "/api/knowledge-documents:list", platform)).Count);
        Assert.Equal(tenantDocuments.Count - 1, (await ListAsync(server, "/api/knowledge-documents:list", admin)).Count);

        // 种子与列表都没有去连模型服务
        Assert.Empty(_model.Requests);
    }
}
