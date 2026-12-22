// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Files;
using XiHan.BasicApp.Files;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证上传的类型白名单与文件头核对
/// </summary>
/// <remarks>
/// 普通上传、分片上传（发起看扩展名、拼好后看文件头）、秒传（只认同一种内容）、导入源文件、业务附件与插件包都按用途核对；
/// 不在白名单或在禁止列表的扩展名报 026，内容与扩展名不符报 027；核对过的文件内容类型按扩展名定；白名单写错启动失败
/// </remarks>
public sealed class FileTypesTests : IDisposable
{
    private static readonly byte[] _png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52];
    private static readonly byte[] _exe = [0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00];
    private static readonly byte[] _zip = [0x50, 0x4B, 0x03, 0x04, 0x14, 0x00, 0x00, 0x00];
    private static readonly byte[] _webm = [0x1A, 0x45, 0xDF, 0xA3, 0x9F, 0x42, 0x86, 0x81];
    private static readonly int[] _firstPart = [1];

    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-file-types-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private Task<(BasicAppTestServer Server, string Platform, string Tenant)> StartAsync()
        => SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection(
        [
            new("BasicApp:Files:LocalRootPath", _root),
            new("BasicApp:Files:Upload:AttachmentExtensions:chat:0", ".PNG"),
            new("BasicApp:Files:Upload:AttachmentExtensions:chat:1", ".webm"),
        ]));

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, json);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(BasicAppTestServer server, string token, string name, byte[] content, string contentType = "application/octet-stream", string? purpose = null, string path = "/api/files/upload")
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", name);
        if (purpose is not null)
        {
            form.Add(new StringContent(purpose), "purpose");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var (response, body) = await server.SendAsync(request);
        return (response.StatusCode, body);
    }

    private static string? Code(JsonElement body) => body.TryGetProperty("code", out var code) ? code.GetString() : null;

    private static string Sha256(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    private int StoredObjects() => Directory.Exists(_root)
        ? Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Count(f => f.Contains(Path.DirectorySeparatorChar + "data" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
        : 0;

    [Fact]
    public async Task Uploads_RejectTypesOutsideTheWhitelist_AndContentThatDoesNotMatch()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;

        // 禁止的（网页、SVG、可执行文件）与不在白名单的扩展名、没有扩展名的：在读内容之前就拒绝
        foreach (var (name, content) in new[] { ("page.html", "<html></html>"u8.ToArray()), ("image.svg", "<svg/>"u8.ToArray()), ("Setup.EXE", _exe), ("data.bin", _zip), ("README", "hello"u8.ToArray()) })
        {
            var (status, body) = await UploadAsync(server, platform, name, content);
            Assert.Equal((HttpStatusCode.BadRequest, "FILES_VALIDATION_026"), (status, Code(body)));
        }

        // 改了扩展名的：内容与扩展名不符
        foreach (var (name, content) in new[] { ("photo.png", "%PDF-1.7 report"u8.ToArray()), ("report.pdf", _exe), ("notes.txt", new byte[] { 0x68, 0x00, 0x69, 0x00, 0x00, 0x01 }), ("run.txt", "#!/bin/sh\nrm -rf /\n"u8.ToArray()), ("archive.zip", _png) })
        {
            var (status, body) = await UploadAsync(server, platform, name, content);
            Assert.Equal((HttpStatusCode.BadRequest, "FILES_VALIDATION_027"), (status, Code(body)));
        }

        // 空文件照旧
        Assert.Equal("FILES_VALIDATION_006", Code((await UploadAsync(server, platform, "empty.txt", [])).Body));
        Assert.Equal(0, StoredObjects());

        // 合上的收下；扩展名不区分大小写；内容类型按扩展名定，不信上传方给的
        var (pdf, pdfBody) = await UploadAsync(server, platform, "Report.PDF", "%PDF-1.7 report"u8.ToArray(), "image/png");
        Assert.Equal((HttpStatusCode.OK, "application/pdf"), (pdf, pdfBody.GetProperty("contentType").GetString()));
        var (text, textBody) = await UploadAsync(server, platform, "readme.md", "﻿# 标题\n正文"u8.ToArray(), "text/html");
        Assert.Equal((HttpStatusCode.OK, "text/markdown"), (text, textBody.GetProperty("contentType").GetString()));

        // 导入的源文件只收 CSV 与 XLSX，XLSX 也要是 ZIP 包
        var (xlsx, xlsxBody) = await UploadAsync(server, platform, "users.xlsx", "登录名,显示名"u8.ToArray(), path: "/api/import-tasks/upload");
        Assert.Equal((HttpStatusCode.BadRequest, "FILES_VALIDATION_027"), (xlsx, Code(xlsxBody)));
    }

    [Fact]
    public async Task MultipartUploads_CheckTheNameAtStart_AndTheContentOnceAssembled()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;

        // 发起时看扩展名
        foreach (var name in new[] { "page.html", "data.bin", "README" })
        {
            Assert.Equal("FILES_VALIDATION_026", Code((await SendAsync(server, HttpMethod.Post, "/api/files:start-upload", new { originalName = name, size = 10 }, platform)).Body));
        }

        async Task<(HttpStatusCode Status, JsonElement Body, string UploadId)> PutAndCompleteAsync(string name, byte[] content)
        {
            var (_, upload) = await SendAsync(server, HttpMethod.Post, "/api/files:start-upload", new { originalName = name, size = content.Length, contentType = "application/octet-stream" }, platform);
            var uploadId = upload.GetProperty("id").GetString()!;
            var (_, signed) = await SendAsync(server, HttpMethod.Post, "/api/files:sign-upload-parts", new { uploadId, partNumbers = _firstPart }, platform);
            using (var put = new HttpRequestMessage(HttpMethod.Put, signed.GetProperty("parts")[0].GetProperty("url").GetString()) { Content = new ByteArrayContent(content) })
            {
                using var response = await server.Client.SendAsync(put);
                Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            }

            var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/files:complete-upload", new { uploadId }, platform);
            return (status, body, uploadId);
        }

        // 拼好后看文件头：不符的对象不留，这次上传记为失败、不能再完成
        var (rejected, rejectedBody, rejectedId) = await PutAndCompleteAsync("photo.png", "%PDF-1.7 not an image"u8.ToArray());
        Assert.Equal((HttpStatusCode.BadRequest, "FILES_VALIDATION_027"), (rejected, Code(rejectedBody)));
        Assert.Equal(0, StoredObjects());
        Assert.Equal("Failed", (await SendAsync(server, HttpMethod.Get, $"/api/files:upload-session?uploadId={rejectedId}", null, platform)).Body.GetProperty("status").GetString());
        Assert.Equal("FILES_CONFLICT_008", Code((await SendAsync(server, HttpMethod.Post, "/api/files:complete-upload", new { uploadId = rejectedId }, platform)).Body));

        // 合上的完成成文件，内容类型按扩展名定
        var (completed, file, _) = await PutAndCompleteAsync("photo.png", _png);
        Assert.Equal((HttpStatusCode.OK, "image/png"), (completed, file.GetProperty("contentType").GetString()));
    }

    [Fact]
    public async Task FastUploads_OnlyReuseContentOfTheSameKind()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;
        var text = "plain text, not an image"u8.ToArray();
        Assert.Equal(HttpStatusCode.OK, (await UploadAsync(server, platform, "note.txt", text, "text/plain")).Status);
        object Fast(string name) => new { hash = Sha256(text), size = text.Length, originalName = name };

        // 秒传看不到内容：扩展名照样核对；已有的文件与新扩展名不是同一种内容时按没命中回答
        Assert.Equal("FILES_VALIDATION_026", Code((await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", Fast("page.html"), platform)).Body));
        var (missed, missedBody) = await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", Fast("photo.png"), platform);
        Assert.Equal((HttpStatusCode.OK, JsonValueKind.Null), (missed, missedBody.GetProperty("file").ValueKind));

        // 没命中就退回普通上传，在那里按文件头拒绝：秒传绕不过内容核对
        Assert.Equal("FILES_VALIDATION_027", Code((await UploadAsync(server, platform, "photo.png", text, "image/png")).Body));

        // 同一种内容照常命中
        var (hit, hitBody) = await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", Fast("copy.md"), platform);
        Assert.Equal((HttpStatusCode.OK, "copy.md"), (hit, hitBody.GetProperty("file").GetProperty("originalName").GetString()));
    }

    [Fact]
    public async Task PluginPackages_AreOnlyTakenOnThePlatformSide()
    {
        var (server, platform, tenant) = await StartAsync();
        await using var running = server;

        // 插件包不在通用白名单里，按插件包用途才收；内容要是 ZIP
        Assert.Equal("FILES_VALIDATION_026", Code((await UploadAsync(server, platform, "weather.xhplugin", _zip)).Body));
        Assert.Equal(HttpStatusCode.OK, (await UploadAsync(server, platform, "weather.xhplugin", _zip, purpose: "Plugin")).Status);
        Assert.Equal("FILES_VALIDATION_027", Code((await UploadAsync(server, platform, "weather.xhplugin", "not a package"u8.ToArray(), purpose: "Plugin")).Body));

        // 租户一侧按插件包用途一律拒绝：普通上传、分片上传与秒传
        Assert.Equal("FILES_VALIDATION_026", Code((await UploadAsync(server, tenant, "weather.xhplugin", _zip, purpose: "Plugin")).Body));
        Assert.Equal("FILES_VALIDATION_026", Code((await SendAsync(server, HttpMethod.Post, "/api/files:start-upload", new { originalName = "weather.zip", size = 10, purpose = "Plugin" }, tenant)).Body));
        Assert.Equal("FILES_VALIDATION_026", Code((await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", new { hash = Sha256(_zip), size = _zip.Length, originalName = "weather.zip", purpose = "Plugin" }, tenant)).Body));
    }

    [Fact]
    public async Task Attachments_FollowTheWhitelistOfTheirSource()
    {
        var (server, _, _) = await StartAsync();
        await using var running = server;

        var outcomes = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var attachments = ctx.Services.GetRequiredService<IAttachmentFiles>();
            async Task<(string? Code, string? ContentType)> SaveAsync(string source, string name, byte[] content, string contentType)
            {
                using var stream = new MemoryStream(content);
                var saved = await attachments.UploadAsync(ctx, source, stream, name, contentType);
                return saved.TryGetValue(out var file) ? (null, file.ContentType) : (saved.Error!.Code, null);
            }

            return new[]
            {
                // 聊天另设了白名单：只收图片与录音，录音保留上传方给的音频写法
                await SaveAsync("chat", "shot.png", _png, "image/png"),
                await SaveAsync("chat", "voice-1.webm", _webm, "audio/webm"),
                await SaveAsync("chat", "spec.pdf", "%PDF-1.7 spec"u8.ToArray(), "application/pdf"),
                await SaveAsync("chat", "shot.png", _exe, "image/png"),

                // 没另设的来源按通用白名单
                await SaveAsync("forms", "spec.pdf", "%PDF-1.7 spec"u8.ToArray(), "application/pdf"),
                await SaveAsync("forms", "page.html", "<html></html>"u8.ToArray(), "text/html"),
            };
        });

        Assert.Equal<(string?, string?)[]>(
        [
            (null, "image/png"),
            (null, "audio/webm"),
            ("FILES_VALIDATION_026", null),
            ("FILES_VALIDATION_027", null),
            (null, "application/pdf"),
            ("FILES_VALIDATION_026", null),
        ], outcomes);
    }

    [Fact]
    public async Task Attachments_ReadBackWhole_OnlyOnTheirOwnSide()
    {
        var (server, _, _) = await StartAsync();
        await using var running = server;

        // 平台侧存一个，下一次调用整份读回来，与存进去的一字不差
        var fileId = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            using var stream = new MemoryStream(_png);
            return (await ctx.Services.GetRequiredService<IAttachmentFiles>().UploadAsync(ctx, "chat", stream, "shot.png", "image/png")).ValueOrThrow().Id;
        });
        var read = await SettingsTestHost.InvokeAsync(server, null, async ctx => (await ctx.Services.GetRequiredService<IAttachmentFiles>().ReadAsync(ctx, fileId)).ValueOrThrow());
        Assert.Equal(("shot.png", "image/png"), (read.File.Name, read.File.ContentType));
        Assert.Equal(_png, read.Content.ToArray());

        // 租户一侧读不到平台的附件
        var refused = await SettingsTestHost.InvokeAsync(server, "contoso", async ctx => await ctx.Services.GetRequiredService<IAttachmentFiles>().ReadAsync(ctx, fileId));
        Assert.Equal("FILES_NOTFOUND_001", refused.Error?.Code);
    }

    [Fact]
    public async Task UploadPolicy_TellsTheCallersSideWhatItTakes()
    {
        var (server, platform, tenant) = await StartAsync();
        await using var running = server;

        var (status, policy) = await SendAsync(server, HttpMethod.Get, "/api/files:upload-policy", null, platform);
        Assert.Equal(HttpStatusCode.OK, status);
        var general = policy.GetProperty("general").EnumerateArray().Select(static e => e.GetString()).ToList();
        Assert.Contains(".pdf", general);
        Assert.DoesNotContain(".svg", general);
        Assert.DoesNotContain(".html", general);
        static string Joined(JsonElement list) => string.Join(',', list.EnumerateArray().Select(static e => e.GetString()));
        Assert.Equal((".xhplugin,.zip", ".csv,.xlsx"), (Joined(policy.GetProperty("plugin")), Joined(policy.GetProperty("import"))));
        var chat = Assert.Single(policy.GetProperty("attachments").EnumerateArray());
        Assert.Equal(("chat", ".png,.webm"), (chat.GetProperty("source").GetString(), Joined(chat.GetProperty("extensions"))));
        Assert.True(policy.GetProperty("maxBytes").GetInt64() > 0);

        // 租户一侧不收插件包
        Assert.Equal(0, (await SendAsync(server, HttpMethod.Get, "/api/files:upload-policy", null, tenant)).Body.GetProperty("plugin").GetArrayLength());
    }

    [Theory]
    [InlineData("BasicApp:Files:Upload:AllowedExtensions:0", ".svg")]
    [InlineData("BasicApp:Files:Upload:AllowedExtensions:0", "pdf")]
    [InlineData("BasicApp:Files:Upload:AllowedExtensions:0", ".tar.gz")]
    [InlineData("BasicApp:Files:Upload:AttachmentExtensions:chat:0", ".exe")]
    public void Whitelist_WithForbiddenOrMalformedExtensions_FailsAtStartup(string key, string value)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection([new(key, value)]).Build();
        Assert.Throws<InvalidOperationException>(() => FilesOptions.FromConfiguration(configuration, null));
    }

    [Fact]
    public void Whitelist_IsNormalized_AndEmptyMeansTheDefaults()
    {
        var configured = FilesOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection([new("BasicApp:Files:Upload:AllowedExtensions:0", " .PDF "), new("BasicApp:Files:Upload:AllowedExtensions:1", ".pdf")]).Build(), null);
        Assert.Equal(".pdf", Assert.Single(configured.AllowedExtensions));
        var defaults = FilesOptions.FromConfiguration(new ConfigurationBuilder().Build(), null);
        Assert.Contains(".docx", defaults.AllowedExtensions);
        Assert.Empty(defaults.AttachmentExtensions);
    }
}
