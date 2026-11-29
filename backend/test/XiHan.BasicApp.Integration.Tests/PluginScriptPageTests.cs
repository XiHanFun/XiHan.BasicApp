// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Plugins;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.Framework.Kernel.Plugins;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives.Manifests;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证插件的脚本页面
/// </summary>
/// <remarks>
/// 带脚本页面的包：放行没有签名的包时也要受信任的签名（<c>PLUGINS_DENIED_104</c>），必须批准 <c>ui:script</c>；模块在 <c>web/</c> 下、是 <c>.js</c>、在包里
/// 加载后页面描述给出模块地址与插件接口大版本，前端资源匿名可读、按版本长期缓存；版本不对、停用之后、不在白名单里的扩展名与越出 <c>web/</c> 的路径都按不存在
/// 加载前按当时的配置复核：发布者的公钥撤掉、改成放行没有签名的包时，带脚本页面的插件不加载
/// </remarks>
public sealed class PluginScriptPageTests : IDisposable
{
    private const string Cache = "binding:cache";
    private const string Config = "config:XiHan:Weather";
    private const string Module = "export default { name: 'WeatherBoard' }";

    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-plugin-script-" + Guid.NewGuid().ToString("N"));
    private readonly ECDsa _trusted = ECDsa.Create(ECCurve.NamedCurves.nistP256);

    public void Dispose()
    {
        _database.Dispose();
        _trusted.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>
    /// 起一个宿主，插件宿主是不起进程的替身
    /// </summary>
    private async Task<(BasicAppTestServer Server, string Platform, StandInPluginHost Host)> StartAsync(bool allowUnsigned, bool trust)
    {
        KeyValuePair<string, string?>[] publishers = trust
            ? [new("BasicApp:Plugins:TrustedPublishers:0:Name", "Contoso"), new("BasicApp:Plugins:TrustedPublishers:0:PublicKey", Convert.ToBase64String(_trusted.ExportSubjectPublicKeyInfo()))]
            : [];
        var server = await BasicAppTestServer.StartAsync(
            _database.ConnectionString,
            settings: [new("BasicApp:Files:LocalRootPath", Path.Combine(_root, "files")), new("BasicApp:Plugins:CacheDirectory", Path.Combine(_root, "cache")), new("BasicApp:Plugins:AllowUnsigned", allowUnsigned ? "true" : "false"), .. publishers],
            configure: static builder => builder.Services.AddKeyedSingleton<IPluginHost>(PluginIsolation.OutOfProcess, static (services, _) => new StandInPluginHost(services.GetRequiredService<XiHan.Framework.Kernel.Operations.OperationRegistry>(), services.GetRequiredService<MessageCatalogRegistry>())));
        await server.SeedDefaultsAsync();
        await server.RunSeedersAsync();
        var platform = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        return (server, platform, (StandInPluginHost)server.Services.GetRequiredKeyedService<IPluginHost>(PluginIsolation.OutOfProcess));
    }

    /// <summary>
    /// 在合规的包上再加一个脚本页面与它的前端资源
    /// </summary>
    /// <remarks>
    /// 两个页面都只要求登录：平台超管就能在页面描述里看到它们
    /// </remarks>
    /// <param name="file">脚本页面的模块路径</param>
    private static byte[] Package(string file = "web/board.js") => PluginsTests.Package(
        descriptor: d =>
        {
            var pages = d["pages"]!.AsArray();
            pages[0]!.AsObject().Remove("permission");
            pages.Add(JsonNode.Parse($$"""
                {
                  "code": "weather.board",
                  "route": "/plugins/weather/board",
                  "titleKey": "weather.pages.forecast",
                  "order": 20,
                  "view": { "kind": "script", "file": "{{file}}" }
                }
                """));
        },
        files: static f =>
        {
            f["web/board.js"] = Encoding.UTF8.GetBytes(Module);
            f["web/board.css"] = Encoding.UTF8.GetBytes(".board{}");
            f["web/readme.html"] = Encoding.UTF8.GetBytes("<script>alert(1)</script>");
            f["web/assets/logo.png"] = [0x89, 0x50, 0x4E, 0x47];
        });

    private static async Task<(HttpResponseMessage Response, JsonElement Body)> InspectAsync(BasicAppTestServer server, string token, byte[] package)
    {
        var fileId = await PluginsTests.UploadAsync(server, token, package);
        return await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/plugins:inspect?fileId={fileId}", token: token));
    }

    private static async Task<string> InstallAndEnableAsync(BasicAppTestServer server, string token, byte[] package)
    {
        var fileId = await PluginsTests.UploadAsync(server, token, package);
        var (missing, missingBody) = await PluginsTests.InstallAsync(server, token, fileId, Cache, Config);
        Assert.True(missing.StatusCode == HttpStatusCode.Forbidden && missingBody.GetProperty("code").GetString() == PluginsErrors.GrantsMissing, missingBody.GetRawText());
        var (installed, body) = await PluginsTests.InstallAsync(server, token, fileId, Cache, Config, PluginInspector.ScriptGrant);
        Assert.True(installed.StatusCode == HttpStatusCode.OK, body.GetRawText());
        var id = body.GetProperty("plugin").GetProperty("id").GetString()!;
        var (enabled, enabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:enable", JsonSerializer.Serialize(new { ids = new[] { id } }), token));
        Assert.True(enabled.StatusCode == HttpStatusCode.OK, enabledBody.GetRawText());
        return id;
    }

    private static async Task<(HttpStatusCode Status, string? Code)> GetWebAsync(BasicAppTestServer server, string path)
    {
        using var response = await server.Client.GetAsync(path);
        if (response.StatusCode == HttpStatusCode.OK)
        {
            return (response.StatusCode, null);
        }

        var text = await response.Content.ReadAsStringAsync();
        if (text.Length == 0)
        {
            return (response.StatusCode, null);
        }

        using var body = JsonDocument.Parse(text);
        return (response.StatusCode, body.RootElement.GetProperty("code").GetString());
    }

    [Fact]
    public async Task Inspect_RequiresATrustedSignature_AndAModuleUnderWeb()
    {
        var (server, platform, _) = await StartAsync(allowUnsigned: true, trust: true);
        await using var _ = server;

        // 放行没有签名的包，带脚本页面的包照样要受信任的签名
        var (unsigned, unsignedBody) = await InspectAsync(server, platform, Package());
        Assert.True(unsigned.StatusCode == HttpStatusCode.Forbidden && unsignedBody.GetProperty("code").GetString() == PluginsErrors.ScriptUntrusted, unsignedBody.GetRawText());
        using var stranger = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var (untrusted, untrustedBody) = await InspectAsync(server, platform, PluginSignatureTests.Sign(Package(), stranger));
        Assert.True(untrusted.StatusCode == HttpStatusCode.Forbidden && untrustedBody.GetProperty("code").GetString() == PluginsErrors.ScriptUntrusted, untrustedBody.GetRawText());

        foreach (var file in new[] { "pages/board.js", "web/board.css", "web/", "web/missing.js" })
        {
            var (invalid, invalidBody) = await InspectAsync(server, platform, PluginSignatureTests.Sign(Package(file), _trusted));
            Assert.True(invalid.StatusCode == HttpStatusCode.BadRequest && invalidBody.GetProperty("code").GetString() == PluginsErrors.ContributionInvalid, $"{file}: {invalidBody.GetRawText()}");
        }

        var (inspected, body) = await InspectAsync(server, platform, PluginSignatureTests.Sign(Package(), _trusted));
        Assert.True(inspected.StatusCode == HttpStatusCode.OK, body.GetRawText());
        Assert.Contains(PluginInspector.ScriptGrant, body.GetProperty("requiredGrants").EnumerateArray().Select(static e => e.GetString()));
    }

    [Fact]
    public async Task LoadedScriptPages_AreListed_AndTheirFilesReadAnonymously()
    {
        var (server, platform, _) = await StartAsync(allowUnsigned: false, trust: true);
        await using var _ = server;
        var id = await InstallAndEnableAsync(server, platform, PluginSignatureTests.Sign(Package(), _trusted));

        var (viewed, views) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/plugin-views", token: platform));
        Assert.True(viewed.StatusCode == HttpStatusCode.OK, views.GetRawText());
        var plugin = Assert.Single(views.GetProperty("plugins").EnumerateArray());
        Assert.Equal(PluginInspector.PluginApi, plugin.GetProperty("pluginApi").GetString());
        var board = plugin.GetProperty("pages").EnumerateArray().Single(static p => p.GetProperty("code").GetString() == "weather.board");
        Assert.Equal((PluginInspector.ScriptView, JsonValueKind.Null, "/api/plugins/weather/1.0.0/web/board.js"), (board.GetProperty("viewKind").GetString(), board.GetProperty("viewJson").ValueKind, board.GetProperty("script").GetString()));
        var forecast = plugin.GetProperty("pages").EnumerateArray().Single(static p => p.GetProperty("code").GetString() == "weather.forecast");
        Assert.Equal((JsonValueKind.String, JsonValueKind.Null), (forecast.GetProperty("viewJson").ValueKind, forecast.GetProperty("script").ValueKind));

        // 不带令牌也读得到：脚本、样式与图片，内容按版本不变
        using (var module = await server.Client.GetAsync("/api/plugins/weather/1.0.0/web/board.js"))
        {
            Assert.Equal(HttpStatusCode.OK, module.StatusCode);
            Assert.Equal("text/javascript", module.Content.Headers.ContentType?.MediaType);
            Assert.Equal(Module, await module.Content.ReadAsStringAsync());
            Assert.Equal("public, max-age=31536000, immutable", module.Headers.NonValidated["Cache-Control"].ToString());
            Assert.Equal("nosniff", Assert.Single(module.Headers.GetValues("X-Content-Type-Options")));
        }

        Assert.Equal((HttpStatusCode.OK, (string?)null), await GetWebAsync(server, "/api/plugins/weather/1.0.0/web/board.css"));
        Assert.Equal((HttpStatusCode.OK, (string?)null), await GetWebAsync(server, "/api/plugins/weather/1.0.0/web/assets/logo.png"));

        // 不是当前加载的版本、没有的插件与文件、HTML、越出 web/ 的路径都按不存在
        foreach (var path in new[]
        {
            "/api/plugins/weather/2.0.0/web/board.js",
            "/api/plugins/rain/1.0.0/web/board.js",
            "/api/plugins/weather/1.0.0/web/missing.js",
            "/api/plugins/weather/1.0.0/web/readme.html",
            "/api/plugins/weather/1.0.0/web/assets%2F..%2F..%2Fxihan.manifest.json",
        })
        {
            Assert.Equal((HttpStatusCode.NotFound, PluginsErrors.WebFileNotFound), await GetWebAsync(server, path));
        }

        // 点段在路由之前就被规整掉，落不到这个端点上
        Assert.Equal(HttpStatusCode.NotFound, (await GetWebAsync(server, "/api/plugins/weather/1.0.0/web/%2E%2E/basicapp.plugin.json")).Status);

        var (disabled, disabledBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/plugins:disable", JsonSerializer.Serialize(new { ids = new[] { id } }), platform));
        Assert.True(disabled.StatusCode == HttpStatusCode.OK, disabledBody.GetRawText());
        Assert.Equal((HttpStatusCode.NotFound, PluginsErrors.WebFileNotFound), await GetWebAsync(server, "/api/plugins/weather/1.0.0/web/board.js"));
    }

    [Fact]
    public async Task Load_RequiresTheSignatureToStillBeTrusted_EvenWhenUnsignedPackagesAreAllowed()
    {
        string id;
        var (first, platform, _) = await StartAsync(allowUnsigned: false, trust: true);
        await using (first)
        {
            id = await InstallAndEnableAsync(first, platform, PluginSignatureTests.Sign(Package(), _trusted));
        }

        // 公钥撤掉、改成放行没有签名的包：复核放行了，脚本页面不认
        var (second, token, host) = await StartAsync(allowUnsigned: true, trust: false);
        await using var _ = second;
        Assert.Empty(host.Loads);
        var (got, status) = await second.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/plugins/{id}:status", token: token));
        Assert.True(got.StatusCode == HttpStatusCode.OK, status.GetRawText());
        Assert.Equal((false, PluginsErrors.ScriptUntrusted), (status.GetProperty("isLoaded").GetBoolean(), status.GetProperty("errorCode").GetString()));
        Assert.Equal((HttpStatusCode.NotFound, PluginsErrors.WebFileNotFound), await GetWebAsync(second, "/api/plugins/weather/1.0.0/web/board.js"));
    }
}
