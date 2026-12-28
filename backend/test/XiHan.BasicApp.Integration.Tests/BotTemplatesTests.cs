// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Scriban;
using Scriban.Runtime;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证机器人模板的填值、随程序发布的内容、取用顺序与种子
/// </summary>
/// <remarks>
/// 变量按字面填，停用或写坏的往后退一级，种子不盖运营改过的
/// </remarks>
public sealed class BotTemplatesTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Theory]
    [InlineData("名称：{{ v }}", "a_b*c", "名称：a\\_b\\*c")]
    [InlineData("**{{ v }}**", "<b>x</b>", "**\\<b\\>x\\</b\\>**")]
    [InlineData("`{{ v }}`", "MC_2024*1", "`MC_2024*1`")]
    [InlineData("`{{ v }}` {{ v }}", "a`b\nc_d", "`ab c_d` a\\`b\nc\\_d")]
    [InlineData("```\n{{ v }}\n```", "a\nb_c", "```\na\nb_c\n```")]
    [InlineData("[看](https://a.com/{{ v }})", "x_(1) y", "[看](https://a.com/x_%281%29%20y)")]
    [InlineData("单个反引号 ` 与 {{ v }}", "a_b", "单个反引号 ` 与 a\\_b")]
    [InlineData("\\`{{ v }}\\`", "a_b", "\\`a\\_b\\`")]
    [InlineData("{{ v }}", "- 一\n1. 二\n---\n-5", "\\- 一\n1\\. 二\n\\---\n-5")]
    [InlineData("{{ if v }}有 {{ v }}{{ else }}没有{{ end }}", "", "没有")]
    [InlineData("{{ capture line }}**{{ v }}**{{ end }}{{ line }}", "a_b", "**a\\_b**")]
    public void Values_AreShownAsTheyAre_AndOnlyTheTemplateDecidesTheFormat(string template, string value, string expected)
        => Assert.Equal(expected, BotMarkdown.RenderLiteral(template, NotificationContentFormat.Markdown, MessageArguments.Of(("v", value))).ValueOrThrow());

    [Fact]
    public void Lists_Markup_AndNumbers_CanBeUsedInTemplates()
    {
        const string template = "{{ note }}\n{{~ for item in items ~}}\n{{ item.name }} × {{ item.count }}{{ if item.count > 1 }}（多）{{ end }}\n{{~ end ~}}";
        var values = MessageArguments.Of(
            ("note", new BotMarkup("**已完成**")),
            ("items", new[] { MessageArguments.Of(("name", "a_b"), ("count", 1)), MessageArguments.Of(("name", "c"), ("count", 2)) }));
        Assert.Equal("**已完成**\na\\_b × 1\nc × 2（多）", BotMarkdown.RenderLiteral(template, NotificationContentFormat.Markdown, values).ValueOrThrow());
        // HTML 的模板同样按字面填
        Assert.Equal("Order a\\_b \\<i\\> [open](https://a.com/a_b)", BotMarkdown.RenderLiteral("<p>Order {{ no }} {{ raw }} <a href=\"https://a.com/{{ no }}\">open</a></p>", NotificationContentFormat.Html, MessageArguments.Of(("no", "a_b"), ("raw", "<i>"))).ValueOrThrow());
        Assert.Equal(NotificationErrors.TemplateInvalid, BotMarkdown.RenderLiteral("{{ if }}", NotificationContentFormat.Markdown, MessageArguments.Of()).Error!.Code);
    }

    [Fact]
    public void ACatalog_ThatDoesNotMatchItsFiles_IsRefused()
    {
        BotTemplateDefinition[] definitions = [new("a", "甲"), new("b", "乙", new BotTemplateVariable("list", "列表", [new("x", "甲")]))];
        Assert.Equal("正文写 Markdown，没有变量", definitions[0].Description);
        Assert.Equal("正文写 Markdown。变量：list=列表（列表，每项 x=甲）", definitions[1].Description);
        static Dictionary<string, string> Files(string file) => MessageLanguages.All.ToDictionary(static l => l.Code, _ => file);
        const string good = "<!-- a -->\r\nA {{ x }}\r\n\r\n<!-- b -->\r\n\r\nB1\r\nB2\r\n";

        var catalog = new BotTemplateCatalog(1, definitions, Files(good));
        Assert.Equal(("A {{ x }}", "B1\nB2"), (catalog.ContentOf("a", "ja-JP"), catalog.ContentOf("b", "en-US")));

        var missing = Files(good);
        missing.Remove("ru-RU");
        Assert.Contains("ru-RU", Assert.Throws<InvalidOperationException>(() => new BotTemplateCatalog(1, definitions, missing)).Message, StringComparison.Ordinal);
        foreach (var bad in new[] { "<!-- a -->\nA", good + "<!-- c -->\nC", good + "<!-- a -->\nA", "text\n" + good, "<!-- a -->\n\n<!-- b -->\nB", "<!-- a -->\n{{ if }}\n<!-- b -->\nB" })
        {
            Assert.Throws<InvalidOperationException>(() => new BotTemplateCatalog(1, definitions, Files(bad)));
        }

        Assert.Throws<InvalidOperationException>(() => new BotTemplateCatalog(1, [definitions[0], definitions[0]], Files("<!-- a -->\nA")));
        Assert.Throws<InvalidOperationException>(() => new BotTemplateRegistry([catalog, catalog]));
    }

    [Fact]
    public void ATemplateFile_GivesSubjectAndContent_AndAMissingOneIsRefused()
    {
        var emails = TemplateFiles.Read(typeof(NotificationBotTemplates), "EmailTemplates/zh-CN.html");
        Assert.Equal("欢迎加入 {{brand}}", emails[MessageTemplateCodes.Welcome].Subject);
        Assert.StartsWith("<div ", emails[MessageTemplateCodes.Welcome].Content, StringComparison.Ordinal);
        Assert.EndsWith("</div>", emails[MessageTemplateCodes.Welcome].Content, StringComparison.Ordinal);
        Assert.All(TemplateFiles.Read(typeof(NotificationBotTemplates), "SmsTemplates/zh-CN.txt").Values, static t => Assert.Null(t.Subject));
        Assert.Throws<InvalidOperationException>(() => TemplateFiles.Read(typeof(NotificationBotTemplates), "EmailTemplates/none.html"));
    }

    [Fact]
    public async Task MessageTemplateSeeds_AreExactlyWhatTheFilesSay()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        await server.RunSeedersAsync();
        var rows = await PlatformRowsAsync(server);
        var bots = server.Services.GetRequiredService<BotTemplateRegistry>().Catalogs;
        var expected = 0;
        foreach (var (language, _) in MessageLanguages.All)
        {
            // 文件里的每一段都写进了库，没有漏登记的
            foreach (var (file, channel) in new[] { ($"EmailTemplates/{language}.html", TemplateChannel.Email), ($"SmsTemplates/{language}.txt", TemplateChannel.Sms) })
            {
                foreach (var (code, text) in TemplateFiles.Read(typeof(NotificationBotTemplates), file))
                {
                    AssertRow(channel, code, language, text.Subject, text.Content);
                }
            }

            foreach (var catalog in bots)
            {
                foreach (var definition in catalog.Definitions)
                {
                    AssertRow(TemplateChannel.Bot, definition.Code, language, null, catalog.ContentOf(definition.Code, language));
                }
            }
        }

        // 除此之外没有多写
        Assert.Equal(expected, rows.Count);

        void AssertRow(TemplateChannel channel, string code, string language, string? subject, string? content)
        {
            var row = Assert.Single(rows, t => t.Channel == channel && t.Code == code && t.Language == language);
            Assert.Equal((subject, content), (row.Subject, row.Content));
            expected++;
        }
    }

    [Theory]
    [InlineData("EmailTemplates", ".html")]
    [InlineData("SmsTemplates", ".txt")]
    public void EmailAndSmsFiles_HaveTheSameTemplatesAndVariables_InEveryLanguage(string directory, string extension)
    {
        var chinese = TemplateFiles.Read(typeof(NotificationBotTemplates), $"{directory}/zh-CN{extension}");
        foreach (var (language, _) in MessageLanguages.All)
        {
            var translated = TemplateFiles.Read(typeof(NotificationBotTemplates), $"{directory}/{language}{extension}");
            Assert.Equal(chinese.Keys.Order(StringComparer.Ordinal), translated.Keys.Order(StringComparer.Ordinal));
            foreach (var (code, text) in chinese)
            {
                Assert.Equal((code, language, VariablesOf(text.Subject), VariablesOf(text.Content)), (code, language, VariablesOf(translated[code].Subject), VariablesOf(translated[code].Content)));
            }
        }

        // 用到的变量，排好序连成一段
        static string VariablesOf(string? template) => string.Join(',', Regex.Matches(template ?? string.Empty, @"\{\{\s*(\w+)\s*\}\}").Select(static m => m.Groups[1].Value).Distinct().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ShippedTemplates_RenderInEveryLanguage_WithExactlyTheVariablesTheyDeclare()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        var registry = server.Services.GetRequiredService<BotTemplateRegistry>();
        Assert.Contains(registry.Catalogs, static c => ReferenceEquals(c, NotificationBotTemplates.Catalog));
        foreach (var catalog in registry.Catalogs)
        {
            foreach (var definition in catalog.Definitions)
            {
                foreach (var (language, _) in MessageLanguages.All)
                {
                    var content = catalog.ContentOf(definition.Code, language);
                    // 严格模式：用了没声明的变量即抛出；声明了的都要用上，说明里写的才是真的。品牌名由发送时补上，可以不用
                    var context = new TemplateContext { StrictVariables = true };
                    context.PushGlobal(SampleOf(definition.Variables));
                    var text = await Template.Parse(content).RenderAsync(context);
                    Assert.False(string.IsNullOrWhiteSpace(text), $"{definition.Code} ({language}) renders empty");
                    foreach (var name in NamesOf(definition.Variables).Where(static n => n != "brand"))
                    {
                        Assert.True(content.Contains(name, StringComparison.Ordinal), $"{definition.Code} ({language}) does not use '{name}'");
                    }
                }
            }
        }
    }

    [Fact]
    public async Task Rendering_LooksAtTheTenant_ThenThePlatform_ThenTheShippedOne()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        const string code = NotificationBotTemplates.MyId;
        async Task<string> RenderAsync(string owner, string language) => await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            (await ctx.Services.GetRequiredService<BotTemplates>().RenderAsync(owner, language, code, MessageArguments.Of(("chat_id", 1), ("user_id", 2)), ctx.CancellationToken)).ValueOrThrow());
        const string shipped = "ChatId：`1`\nUserId：`2`";
        Assert.Equal([shipped, shipped, "ChatId : `1`\nUserId : `2`"], [await RenderAsync(TenantIds.Platform, "zh-CN"), await RenderAsync("contoso", "zh-CN"), await RenderAsync("contoso", "fr-FR")]);

        // 平台改了自己的，租户跟着变；租户另写一份只盖自己这种语言
        var id = (await RowAsync(server, code, "zh-CN")).Id;
        await SaveAsync(HttpMethod.Put, $"/api/message-templates/{id}", new { name = "Id", content = "平台 `{{ chat_id }}`" }, platform);
        await SaveAsync(HttpMethod.Post, "/api/message-templates", new { code, channel = "Bot", language = "en-US", name = "Id", content = "Tenant {{ user_id }}" }, tenant);
        Assert.Equal(["平台 `1`", "平台 `1`", "Tenant 2", "ChatId: `1`\nUserId: `2`"], [await RenderAsync(TenantIds.Platform, "zh-CN"), await RenderAsync("contoso", "zh-CN"), await RenderAsync("contoso", "en-US"), await RenderAsync(TenantIds.Platform, "en-US")]);

        // 渲染不出来、渲染成空的、停用的都跳过，用随程序发布的
        foreach (var (content, isEnabled) in new[] { ("{{ chat_id.upcase 1 }}", true), ("{{ if nothing }}x{{ end }}", true), ("停用", false) })
        {
            await SaveAsync(HttpMethod.Put, $"/api/message-templates/{id}", new { name = "Id", content, isEnabled }, platform);
            Assert.Equal(shipped, await RenderAsync("contoso", "zh-CN"));
        }

        async Task SaveAsync(HttpMethod method, string path, object body, string token)
        {
            var (response, payload) = await server.SendAsync(BasicAppTestServer.Request(method, path, JsonSerializer.Serialize(body), token));
            Assert.True(response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created, payload.ToString());
        }
    }

    [Fact]
    public async Task Seeds_ReplaceOnlyWhatNobodyHasTouched()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        // 运营改过的一份，与上个版本留下的一份
        var edited = await RowAsync(server, NotificationBotTemplates.Start, "zh-CN");
        var (saved, payload) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Put, $"/api/message-templates/{edited.Id}", """{"name":"Mine","content":"欢迎 {{ bot }}"}""", platform));
        Assert.True(saved.StatusCode == HttpStatusCode.OK, payload.ToString());
        var stale = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var rows = ctx.Services.GetRequiredService<IRepository<SysMessageTemplate, Guid>>();
            var row = Assert.Single(await rows.ListAsync(EntityQuery.All<SysMessageTemplate>().Where(new Specification<SysMessageTemplate>(static t => t.Code == NotificationBotTemplates.Help && t.Language == "en-US")), ctx.CancellationToken));
            row.Content = "old";
            (await rows.UpdateAsync(row, ctx.CancellationToken)).ThrowIfFailure();
            return row.Id;
        });

        await server.RunSeedersAsync();
        var kept = await RowAsync(server, NotificationBotTemplates.Start, "zh-CN");
        Assert.Equal((edited.Id, "Mine", "欢迎 {{ bot }}"), (kept.Id, kept.Name, kept.Content));
        var renewed = await RowAsync(server, NotificationBotTemplates.Help, "en-US");
        Assert.Equal((stale, NotificationBotTemplates.Catalog.ContentOf(NotificationBotTemplates.Help, "en-US")), (renewed.Id, renewed.Content));
        Assert.Equal("正文写 Markdown。变量：commands=能用的命令（列表，每项 name=命令, description=说明，没有为空）", renewed.Description);
    }

    [Fact]
    public async Task Seeds_RunAgain_WhenOneQueryCannotReturnEveryTemplate()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString);
        // 先占满一次查询的上限，种子写的都排在后面，只读一次就看不到
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var rows = ctx.Services.GetRequiredService<IRepository<SysMessageTemplate, Guid>>();
            // 分批写入：SQL Server 一条语句最多 2100 个参数
            foreach (var batch in Enumerable.Range(0, EntityQuery.DefaultMaxTake).Chunk(50))
            {
                var templates = batch.Select(static i => new SysMessageTemplate { Id = Guid.CreateVersion7(), OwnerTenantId = TenantIds.Platform, Code = $"own-{i}", Channel = TemplateChannel.Email, Language = "zh-CN", Name = "own", Content = "own" }).ToList();
                foreach (var outcome in await rows.AddRangeAsync(templates, ctx.CancellationToken))
                {
                    outcome.ThrowIfFailure();
                }
            }

            return true;
        });

        await server.RunSeedersAsync(["notification.templates"]);
        var written = await PlatformRowsAsync(server);
        Assert.True(written.Count > EntityQuery.DefaultMaxTake);

        // 再跑一遍：认得出已有的，不报重复，也不多写
        await server.RunSeedersAsync(["notification.templates"]);
        Assert.Equal(written.Select(static t => t.Id), (await PlatformRowsAsync(server)).Select(static t => t.Id));
    }

    // 平台的全部模板，按主键排序
    private static Task<IReadOnlyList<SysMessageTemplate>> PlatformRowsAsync(BasicAppTestServer server) => SettingsTestHost.InvokeAsync(server, null, async ctx =>
        await ctx.Services.GetRequiredService<IRepository<SysMessageTemplate, Guid>>().ListAllAsync(new Specification<SysMessageTemplate>(static t => t.OwnerTenantId == TenantIds.Platform), ctx.CancellationToken));

    // 平台的一份机器人模板
    private static Task<SysMessageTemplate> RowAsync(BasicAppTestServer server, string code, string language) => SettingsTestHost.InvokeAsync(server, null, async ctx =>
        Assert.Single(await ctx.Services.GetRequiredService<IRepository<SysMessageTemplate, Guid>>().ListAsync(EntityQuery.All<SysMessageTemplate>().Where(new Specification<SysMessageTemplate>(t => t.OwnerTenantId == TenantIds.Platform && t.Code == code && t.Language == language)), ctx.CancellationToken)));

    // 每个变量给一个样例值：列表给一项
    private static ScriptObject SampleOf(IReadOnlyList<BotTemplateVariable> variables)
    {
        var sample = new ScriptObject();
        foreach (var variable in variables)
        {
            sample[variable.Name] = variable.Fields is { } fields ? new ScriptArray { SampleOf(fields) } : "1";
        }

        return sample;
    }

    // 全部变量名，连同列表里的字段
    private static IEnumerable<string> NamesOf(IReadOnlyList<BotTemplateVariable> variables)
        => variables.SelectMany(static v => NamesOf(v.Fields ?? []).Prepend(v.Name));
}
