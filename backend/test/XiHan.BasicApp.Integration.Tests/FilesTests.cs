// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Amazon.S3.Model;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Auditing.Domain.Services;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.Framework.Auditing.Database.Trail;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证文件的上传、下载、隔离、去重与存储配置
/// </summary>
/// <remarks>
/// 上传（multipart 普通端点）、签名下载地址与按身份读取、访问级别、两侧隔离、相同内容共用对象（删到最后一条才删对象）、秒传、归档、副本校验与主副本，
/// 普通端点的访问日志与操作审计；存储配置的校验、缺省配置的保护、还有副本的配置不能删、租户自己的缺省配置优先于平台的
/// </remarks>
public sealed class FilesTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-files-" + Guid.NewGuid().ToString("N"));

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
            new("BasicApp:Files:MaxUploadBytes", "1024"),
        ]));

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? json, string? token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(method, path, json, token));
        return (response.StatusCode, body);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(BasicAppTestServer server, string token, string name, byte[] content, string? accessLevel = null)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(file, "file", name);
        if (accessLevel is not null)
        {
            form.Add(new StringContent(accessLevel), "accessLevel");
        }

        form.Add(new StringContent("a, b,a"), "tags");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/files/upload") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var (response, body) = await server.SendAsync(request);
        return (response.StatusCode, body);
    }

    private static async Task<(HttpStatusCode Status, string Body, HttpResponseMessage Response)> GetRawAsync(BasicAppTestServer server, string path, string? token = null, RangeHeaderValue? range = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        request.Headers.Range = range;
        var response = await server.Client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync(), response);
    }

    /// <summary>
    /// 经系统写入的路子存一个文件（不核对类型）
    /// </summary>
    /// <remarks>
    /// 上传入口按白名单与文件头拒收网页、SVG 与内容不符的文件（见 <see cref="FileTypesTests"/>）；导出、导入结果等系统写的文件不核对，下载侧照样要兜底
    /// </remarks>
    private static Task<string> SaveUncheckedAsync(BasicAppTestServer server, string name, string contentType, string content)
        => SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
            var details = new FileDetails(FileAccessLevel.Authorized, IsTemporary: false, ExpiresAt: null, Tags: null, Remark: null);
            var saved = await ctx.Services.GetRequiredService<FileService>().UploadAsync(ctx, stream, name, contentType, details, FileTypeRule.Trusted);
            return saved.ValueOrThrow().Id.ToString();
        });

    private static async Task<string> PresignAsync(BasicAppTestServer server, string token, string fileId, bool download = false)
    {
        var (status, body) = await SendAsync(server, HttpMethod.Get, $"/api/files/{fileId}:presign{(download ? "?download=true" : string.Empty)}", null, token);
        Assert.Equal(HttpStatusCode.OK, status);
        return body.GetProperty("url").GetString()!;
    }

    [Fact]
    public async Task SignedLinks_NeverServeStoredScriptsInline()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;

        // 同样的内容共用一个对象（元数据是第一次存时的类型），所以默认每个文件内容不同
        async Task<HttpResponseMessage> OpenAsync(string name, string contentType, string? content = null)
        {
            var id = await SaveUncheckedAsync(server, name, contentType, content ?? $"<script>alert('{name}')</script>");
            var (status, _, response) = await GetRawAsync(server, await PresignAsync(server, platform, id));
            Assert.Equal(HttpStatusCode.OK, status);
            return response;
        }

        // 能跑脚本的类型：不要 download 也是附件；响应在沙箱里，不让浏览器猜类型
        foreach (var (name, contentType) in new[] { ("page.html", "text/html"), ("image.svg", "image/svg+xml"), ("page.xhtml", "application/xhtml+xml"), ("data.xml", "text/xml") })
        {
            var risky = await OpenAsync(name, contentType);
            Assert.Equal("attachment", risky.Content.Headers.ContentDisposition?.DispositionType);
            Assert.Equal("nosniff", Assert.Single(risky.Headers.GetValues("X-Content-Type-Options")));
            Assert.Contains("sandbox", Assert.Single(risky.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);
        }

        // 跑不了脚本的类型照常内联；PDF 的内置阅读器在沙箱里打不开
        var image = await OpenAsync("image.png", "image/png");
        Assert.Null(image.Content.Headers.ContentDisposition);
        Assert.Equal("nosniff", Assert.Single(image.Headers.GetValues("X-Content-Type-Options")));
        var pdf = await OpenAsync("doc.pdf", "application/pdf");
        Assert.Null(pdf.Content.Headers.ContentDisposition);
        Assert.False(pdf.Headers.Contains("Content-Security-Policy"));

        // 先存 HTML、再把同样的内容声明成图片：响应的类型来自对象，还是 HTML，这时沙箱兜底
        await OpenAsync("first.html", "text/html", "<script>alert('same')</script>");
        var disguised = await OpenAsync("second.png", "image/png", "<script>alert('same')</script>");
        Assert.Equal("text/html", disguised.Content.Headers.ContentType?.MediaType);
        Assert.Contains("sandbox", Assert.Single(disguised.Headers.GetValues("Content-Security-Policy")), StringComparison.Ordinal);

        // 声明的类型不合法时按扩展名推，不把控制字符写进响应头
        Assert.Equal("text/plain", XiHan.BasicApp.Files.Domain.Services.FileKinds.ContentTypeOf("text/plain\r\nX-Evil: 1", "note.txt"));

        // 存下的是规范写法：参数之间一律 "; "，S3 兼容存储收得下；参数里有非 ASCII 字符的存储写不了，按扩展名推
        foreach (var declared in new[] { "text/plain;charset=utf-8", "text/plain ;  charset=utf-8 ", " text/plain; charset=utf-8" })
        {
            Assert.Equal("text/plain; charset=utf-8", XiHan.BasicApp.Files.Domain.Services.FileKinds.ContentTypeOf(declared, "note.bin"));
        }

        Assert.Equal("text/csv", XiHan.BasicApp.Files.Domain.Services.FileKinds.ContentTypeOf("text/plain; name=\"报告\"", "data.csv"));
    }

    [Fact]
    public async Task Content_NeverServesStoredScriptsInline()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;

        async Task<HttpResponseMessage> ReadAsync(string name, string contentType, bool download = false)
        {
            var id = await SaveUncheckedAsync(server, name, contentType, $"<script>alert('{name}')</script>");
            var (status, _, response) = await GetRawAsync(server, $"/api/files/{id}/content{(download ? "?download=true" : string.Empty)}", platform);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal("nosniff", Assert.Single(response.Headers.GetValues("X-Content-Type-Options")));
            return response;
        }

        // 能跑脚本的类型：不要 download 也是附件，带原始文件名
        foreach (var (name, contentType) in new[] { ("page.html", "text/html"), ("image.svg", "image/svg+xml"), ("page.xhtml", "application/xhtml+xml"), ("data.xml", "text/xml") })
        {
            var risky = await ReadAsync(name, contentType);
            Assert.Equal(("attachment", name), (risky.Content.Headers.ContentDisposition?.DispositionType, risky.Content.Headers.ContentDisposition?.FileName?.Trim('"')));
            Assert.Equal(contentType, risky.Content.Headers.ContentType?.MediaType);
        }

        // 跑不了脚本的类型照常内联，download=true 时以附件下载
        foreach (var (name, contentType) in new[] { ("image.png", "image/png"), ("doc.pdf", "application/pdf"), ("note.txt", "text/plain") })
        {
            var inline = await ReadAsync(name, contentType);
            Assert.Null(inline.Content.Headers.ContentDisposition);
            Assert.Equal(contentType, inline.Content.Headers.ContentType?.MediaType);
        }

        var attachment = await ReadAsync("photo.png", "image/png", download: true);
        Assert.Equal(("attachment", "photo.png"), (attachment.Content.Headers.ContentDisposition?.DispositionType, attachment.Content.Headers.ContentDisposition?.FileName?.Trim('"')));
    }

    [Fact]
    public async Task SignedDownloads_TrimLongNamesToTheByteLimit()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;
        var content = Encoding.UTF8.GetBytes("hello");
        Assert.Equal(HttpStatusCode.OK, (await UploadAsync(server, platform, "hello.txt", content)).Status);

        // 原始文件名按字符存、签名地址的文件名按 UTF-8 字节计：长的中文名与表情名截掉主名、保留扩展名，代理对不拆开
        foreach (var (name, saved) in new[] { (new string('报', 200) + ".TXT", new string('报', 83) + ".TXT"), (string.Concat(Enumerable.Repeat("😀", 100)) + ".txt", string.Concat(Enumerable.Repeat("😀", 62)) + ".txt") })
        {
            var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", JsonSerializer.Serialize(new { hash = Sha256(content), size = content.Length, originalName = name }), platform);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Equal(name, body.GetProperty("file").GetProperty("originalName").GetString());
            var (opened, _, response) = await GetRawAsync(server, await PresignAsync(server, platform, body.GetProperty("file").GetProperty("id").GetString()!, download: true));
            Assert.Equal(HttpStatusCode.OK, opened);
            Assert.Equal(("attachment", saved), (response.Content.Headers.ContentDisposition?.DispositionType, response.Content.Headers.ContentDisposition?.FileNameStar));
        }
    }

    private static async Task<List<JsonElement>> StoragesAsync(BasicAppTestServer server, string token, string fileId)
        => [.. (await SendAsync(server, HttpMethod.Get, $"/api/files/{fileId}:storages", null, token)).Body.GetProperty("items").EnumerateArray()];

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string resource, string token, string body = """{"page":{"index":1,"size":200}}""")
    {
        var (status, json) = await SendAsync(server, HttpMethod.Post, $"/api/{resource}:list", body, token);
        Assert.Equal(HttpStatusCode.OK, status);
        return [.. json.GetProperty("items").EnumerateArray()];
    }

    /// <summary>
    /// 本地存储里对象的内容文件（目录存储把内容放在 <c>data</c>、元数据放在 <c>meta</c>）
    /// </summary>
    private string BlobPathOf(string key) => Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories).Single(f => f.Contains(Path.DirectorySeparatorChar + "data" + Path.DirectorySeparatorChar, StringComparison.Ordinal) && Path.GetFileName(f).Contains(Path.GetFileNameWithoutExtension(key), StringComparison.Ordinal));

    private static string Sha256(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    [Fact]
    public async Task Files_UploadLinksAccessSharingAndCopies()
    {
        var (server, platform, tenant) = await StartAsync();
        await using var running = server;
        var hello = Encoding.UTF8.GetBytes("hello");

        // 上传：平台缺省的本地配置；大类、内容类型、SHA-256、标签规范化
        var (uploaded, first) = await UploadAsync(server, platform, "hello.txt", hello);
        Assert.Equal(HttpStatusCode.OK, uploaded);
        Assert.Equal(("hello.txt", "Document", 5, Sha256(hello), "a,b", "Authorized"), (first.GetProperty("originalName").GetString(), first.GetProperty("kind").GetString(), first.GetProperty("size").GetInt32(), first.GetProperty("hash").GetString(), first.GetProperty("tags").GetString(), first.GetProperty("accessLevel").GetString()));
        var firstId = first.GetProperty("id").GetString()!;
        var key = Assert.Single(await StoragesAsync(server, platform, firstId)).GetProperty("key").GetString()!;
        Assert.StartsWith("platform/", key, StringComparison.Ordinal);
        Assert.Equal("FILES_VALIDATION_005", (await UploadAsync(server, platform, "big.txt", new byte[2048])).Body.GetProperty("code").GetString());
        Assert.Equal("FILES_VALIDATION_006", (await UploadAsync(server, platform, "empty.txt", [])).Body.GetProperty("code").GetString());

        // 两侧隔离：租户看不到平台的文件，按 ID 也找不到
        Assert.Empty(await ListAsync(server, "files", tenant));
        Assert.Equal("FILES_NOTFOUND_001", (await SendAsync(server, HttpMethod.Get, $"/api/files/{firstId}", null, tenant)).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await GetRawAsync(server, $"/api/files/{firstId}/content", tenant)).Status);

        // 签名地址由框架的签名端点收发、不再校验身份，支持范围读；换地址时 download=true 以附件下载；改过的地址验签失败；按身份读要登录
        var link = await PresignAsync(server, platform, firstId);
        Assert.StartsWith("/blobs/files/platform/", link, StringComparison.Ordinal);
        var (signed, signedBody, _) = await GetRawAsync(server, link);
        Assert.Equal((HttpStatusCode.OK, "hello"), (signed, signedBody));
        var (partial, partialBody, partialResponse) = await GetRawAsync(server, link, range: new RangeHeaderValue(1, 3));
        Assert.Equal((HttpStatusCode.PartialContent, "ell", "bytes 1-3/5"), (partial, partialBody, partialResponse.Content.Headers.ContentRange?.ToString()));
        var (_, _, attachment) = await GetRawAsync(server, await PresignAsync(server, platform, firstId, download: true));
        Assert.Equal("hello.txt", attachment.Content.Headers.ContentDisposition?.FileName?.Trim('"'));
        Assert.Equal(HttpStatusCode.Forbidden, (await GetRawAsync(server, link.Replace("x-method=GET", "x-method=GET&x-filename=evil.exe", StringComparison.Ordinal))).Status);
        Assert.Equal((HttpStatusCode.OK, "hello"), ((await GetRawAsync(server, $"/api/files/{firstId}/content", platform)).Status, (await GetRawAsync(server, $"/api/files/{firstId}/content", platform)).Body));
        Assert.Equal(HttpStatusCode.Unauthorized, (await GetRawAsync(server, $"/api/files/{firstId}/content")).Status);
        // 按身份读的范围：从头读的记一次下载，中间开始的不记；起点超出内容 416
        var (head, headBody, headResponse) = await GetRawAsync(server, $"/api/files/{firstId}/content", platform, new RangeHeaderValue(0, 1));
        Assert.Equal((HttpStatusCode.PartialContent, "he", "bytes 0-1/5"), (head, headBody, headResponse.Content.Headers.ContentRange?.ToString()));
        var (tail, tailBody, _) = await GetRawAsync(server, $"/api/files/{firstId}/content", platform, new RangeHeaderValue(null, 2));
        Assert.Equal((HttpStatusCode.PartialContent, "lo"), (tail, tailBody));
        var (beyond, _, beyondResponse) = await GetRawAsync(server, $"/api/files/{firstId}/content", platform, new RangeHeaderValue(10, null));
        Assert.Equal((HttpStatusCode.RequestedRangeNotSatisfiable, "bytes */5"), (beyond, beyondResponse.Content.Headers.ContentRange?.ToString()));
        // 两次换地址 + 两次整读 + 一次从头读的范围
        Assert.Equal(5, (await SendAsync(server, HttpMethod.Get, $"/api/files/{firstId}", null, platform)).Body.GetProperty("downloadCount").GetInt32());

        // 访问级别：没有 files.files.read 的平台用户换不到「需要授权」的地址，改成「已登录」即可
        await SendAsync(server, HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = "viewer", displayName = "viewer", password = "Pass@123456" }), platform);
        var viewer = (await AuthFlowTests.LoginAsync(server, "viewer", "Pass@123456")).GetProperty("accessToken").GetString()!;
        var (denied, deniedBody) = await SendAsync(server, HttpMethod.Get, $"/api/files/{firstId}:presign", null, viewer);
        Assert.Equal((HttpStatusCode.Forbidden, "FILES_DENIED_001"), (denied, deniedBody.GetProperty("code").GetString()));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Put, $"/api/files/{firstId}", """{"accessLevel":"Authenticated","remark":"open"}""", platform)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Get, $"/api/files/{firstId}:presign", null, viewer)).Status);
        Assert.Equal("KERNEL_VALIDATION_003", (await SendAsync(server, HttpMethod.Get, $"/api/files/{firstId}:presign?expiresInSeconds=999999999", null, platform)).Body.GetProperty("code").GetString());

        // 相同内容共用对象：再上传与秒传各得一条新记录、不另写对象；删一条对象还在，删到最后一条才删对象
        var second = (await UploadAsync(server, platform, "again.txt", hello)).Body.GetProperty("id").GetString()!;
        Assert.NotEqual(firstId, second);
        Assert.Equal(key, Assert.Single(await StoragesAsync(server, platform, second)).GetProperty("key").GetString());
        var (fast, fastBody) = await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", JsonSerializer.Serialize(new { hash = Sha256(hello), size = 5, originalName = "fast.txt" }), platform);
        Assert.Equal(HttpStatusCode.OK, fast);
        var fastId = fastBody.GetProperty("file").GetProperty("id").GetString()!;
        Assert.Equal("fast-upload", fastBody.GetProperty("file").GetProperty("source").GetString());
        Assert.Equal(JsonValueKind.Null, (await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", JsonSerializer.Serialize(new { hash = Sha256([1, 2, 3]), size = 3, originalName = "miss.txt" }), platform)).Body.GetProperty("file").ValueKind);
        Assert.Equal("FILES_VALIDATION_007", (await SendAsync(server, HttpMethod.Post, "/api/files:fast-upload", JsonSerializer.Serialize(new { hash = new string('z', 64), size = 3, originalName = "bad.txt" }), platform)).Body.GetProperty("code").GetString());
        var blob = BlobPathOf(key);
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/files?ids={second}&ids={fastId}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.True(File.Exists(blob));
        Assert.Equal((HttpStatusCode.OK, "hello"), ((await GetRawAsync(server, link)).Status, (await GetRawAsync(server, link)).Body));

        // 租户上传落在平台的缺省配置上，对象键在租户自己的前缀下
        var tenantFile = (await UploadAsync(server, tenant, "mine.txt", hello)).Body.GetProperty("id").GetString()!;
        var tenantCopy = Assert.Single(await StoragesAsync(server, tenant, tenantFile));
        Assert.Equal(("local-default", true), (tenantCopy.GetProperty("storageConfigCode").GetString(), tenantCopy.GetProperty("key").GetString()!.StartsWith("contoso/", StringComparison.Ordinal)));
        Assert.Equal((HttpStatusCode.OK, "hello"), ((await GetRawAsync(server, await PresignAsync(server, tenant, tenantFile))).Status, (await GetRawAsync(server, await PresignAsync(server, tenant, tenantFile))).Body));

        // 归档后按身份读不到、换不到地址，已签出的地址指向对象本身、有效期内照常可用；恢复即可
        Assert.Empty((await SendAsync(server, HttpMethod.Post, "/api/files:set-status", JsonSerializer.Serialize(new { ids = new[] { firstId }, status = "Archived" }), platform)).Body.GetProperty("failed").EnumerateArray());
        var (archived, archivedBody, _) = await GetRawAsync(server, $"/api/files/{firstId}/content", platform);
        Assert.Equal(HttpStatusCode.Conflict, archived);
        Assert.Contains("FILES_CONFLICT_005", archivedBody, StringComparison.Ordinal);
        Assert.Equal("FILES_CONFLICT_005", (await SendAsync(server, HttpMethod.Get, $"/api/files/{firstId}:presign", null, platform)).Body.GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.OK, (await GetRawAsync(server, link)).Status);
        Assert.Equal("FILES_VALIDATION_009", (await SendAsync(server, HttpMethod.Post, "/api/files:set-status", JsonSerializer.Serialize(new { ids = new[] { firstId }, status = "Corrupted" }), platform)).Body.GetProperty("code").GetString());
        await SendAsync(server, HttpMethod.Post, "/api/files:set-status", JsonSerializer.Serialize(new { ids = new[] { firstId }, status = "Normal" }), platform);

        // 副本：校验通过记时间；内容被改按 SHA-256 判不符，主副本不通过时文件损坏；主副本不能停用
        var copyId = Assert.Single(await StoragesAsync(server, platform, firstId)).GetProperty("id").GetString()!;
        Assert.Equal("Normal", (await SendAsync(server, HttpMethod.Post, $"/api/files/{firstId}:verify-storage", JsonSerializer.Serialize(new { storageId = copyId }), platform)).Body.GetProperty("status").GetString());
        Assert.Equal("FILES_CONFLICT_004", (await SendAsync(server, HttpMethod.Post, $"/api/files/{firstId}:set-storage-status", JsonSerializer.Serialize(new { storageId = copyId, status = "Unavailable" }), platform)).Body.GetProperty("code").GetString());
        await File.WriteAllTextAsync(blob, "HELLO");
        Assert.Equal("Corrupted", (await SendAsync(server, HttpMethod.Post, $"/api/files/{firstId}:verify-storage", JsonSerializer.Serialize(new { storageId = copyId }), platform)).Body.GetProperty("status").GetString());
        var failedCopy = Assert.Single(await StoragesAsync(server, platform, firstId));
        Assert.Equal(("VerificationFailed", "hash-mismatch"), (failedCopy.GetProperty("status").GetString(), failedCopy.GetProperty("remark").GetString()));
        Assert.Equal("FILES_CONFLICT_004", (await SendAsync(server, HttpMethod.Post, $"/api/files/{firstId}:set-primary-storage", JsonSerializer.Serialize(new { storageId = copyId }), platform)).Body.GetProperty("code").GetString());
        Assert.Equal("FILES_CONFLICT_005", (await SendAsync(server, HttpMethod.Post, "/api/files:set-status", JsonSerializer.Serialize(new { ids = new[] { firstId }, status = "Archived" }), platform)).Body.GetProperty("failed")[0].GetProperty("code").GetString());
        File.Delete(blob);
        await SendAsync(server, HttpMethod.Post, $"/api/files/{firstId}:verify-storage", JsonSerializer.Serialize(new { storageId = copyId }), platform);
        Assert.Equal("missing", Assert.Single(await StoragesAsync(server, platform, firstId)).GetProperty("remark").GetString());

        // 删除最后一条引用：对象已不在也照删记录
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/files?ids={firstId}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Empty(await ListAsync(server, "files", platform));

        // 普通端点的访问日志与操作审计
        await server.Services.GetRequiredService<DatabaseAuditTrail>().FlushAsync(CancellationToken.None);
        await server.Services.GetRequiredService<AuditLogWriter>().FlushAsync(CancellationToken.None);
        var access = await ListAsync(server, "access-logs", platform);
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "files.upload" && a.GetProperty("statusCode").GetInt32() == 200 && a.GetProperty("path").GetString() == "/api/files/upload");
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "files.upload" && a.GetProperty("errorCode").GetString() == "FILES_VALIDATION_005");
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "files.content" && a.GetProperty("statusCode").GetInt32() == 409);
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "files.content" && a.GetProperty("statusCode").GetInt32() == 206);
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "files.content" && a.GetProperty("statusCode").GetInt32() == 416);
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "files.content" && a.GetProperty("result").GetString() == "Success");
        // 签名端点（框架的普通端点）按端点名记：成功与验签失败都在
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "xihan.objectstorage.blob.download" && a.GetProperty("result").GetString() == "Success");
        Assert.Contains(access, a => a.GetProperty("operationId").GetString() == "xihan.objectstorage.blob.download" && a.GetProperty("statusCode").GetInt32() == 403);
        Assert.Contains(await ListAsync(server, "operation-logs", platform), o => o.GetProperty("operationId").GetString() == "files.upload" && o.GetProperty("succeeded").GetBoolean());
        Assert.Contains(await ListAsync(server, "access-logs", tenant), a => a.GetProperty("operationId").GetString() == "files.upload");
    }

    [Fact]
    public async Task Files_CopyToAnotherStorage_AndMoveByMakingTheCopyPrimary()
    {
        var (server, platform, tenant) = await StartAsync();
        await using var running = server;
        async Task<string> ConfigAsync(string code, string bucket)
        {
            var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/storage-configs", JsonSerializer.Serialize(new { code, name = code, type = "Local", bucket }), platform);
            Assert.Equal(HttpStatusCode.Created, status);
            return body.GetProperty("id").GetString()!;
        }

        async Task<(HttpStatusCode Status, JsonElement Body)> CopyAsync(string fileId, string configId, string token)
            => await SendAsync(server, HttpMethod.Post, $"/api/files/{fileId}:copy-storage", JsonSerializer.Serialize(new { storageConfigId = configId }), token);

        var fileId = (await UploadAsync(server, platform, "hello.txt", Encoding.UTF8.GetBytes("hello"))).Body.GetProperty("id").GetString()!;
        var original = Assert.Single(await StoragesAsync(server, platform, fileId));
        var localDefault = original.GetProperty("storageConfigId").GetString()!;
        var archive = await ConfigAsync("archive", "archive");
        var cold = await ConfigAsync("cold", "cold");
        await SendAsync(server, HttpMethod.Post, $"/api/storage-configs/{cold}:set-status", """{"status":"Disabled"}""", platform);

        // 主副本读出的内容与记录不符即拒绝，不写副本
        var blob = BlobPathOf(original.GetProperty("key").GetString()!);
        await File.WriteAllTextAsync(blob, "HELLO");
        Assert.Equal((HttpStatusCode.Conflict, "FILES_CONFLICT_013"), Code(await CopyAsync(fileId, archive, platform)));
        await File.WriteAllTextAsync(blob, "hello");
        Assert.Single(await StoragesAsync(server, platform, fileId));

        // 复制：得到正常、已校验的非主副本；同一配置只放一份，停用的配置不收，看不见的配置与文件按不存在
        var (copied, copy) = await CopyAsync(fileId, archive, platform);
        Assert.Equal(HttpStatusCode.OK, copied);
        Assert.Equal(("archive", false, "Normal", JsonValueKind.String), (copy.GetProperty("storageConfigCode").GetString(), copy.GetProperty("isPrimary").GetBoolean(), copy.GetProperty("status").GetString(), copy.GetProperty("verifiedAt").ValueKind));
        Assert.StartsWith("platform/", copy.GetProperty("key").GetString(), StringComparison.Ordinal);
        Assert.Equal(2, (await StoragesAsync(server, platform, fileId)).Count);
        Assert.Equal((HttpStatusCode.Conflict, "FILES_CONFLICT_011"), Code(await CopyAsync(fileId, archive, platform)));
        Assert.Equal((HttpStatusCode.Conflict, "FILES_CONFLICT_011"), Code(await CopyAsync(fileId, localDefault, platform)));
        Assert.Equal((HttpStatusCode.Conflict, "FILES_CONFLICT_012"), Code(await CopyAsync(fileId, cold, platform)));
        Assert.Equal((HttpStatusCode.NotFound, "FILES_NOTFOUND_002"), Code(await CopyAsync(fileId, Guid.NewGuid().ToString(), platform)));
        Assert.Equal((HttpStatusCode.NotFound, "FILES_NOTFOUND_001"), Code(await CopyAsync(fileId, archive, tenant)));

        // 手工停用的副本校验通过也不会自己启用，要用得另外启用
        var copyId = copy.GetProperty("id").GetString();
        async Task<string?> StatusAfterAsync(string action, object body)
        {
            var (done, storage) = await SendAsync(server, HttpMethod.Post, $"/api/files/{fileId}:{action}", JsonSerializer.Serialize(body), platform);
            Assert.True(done == HttpStatusCode.OK, storage.ToString());
            return (await StoragesAsync(server, platform, fileId)).Single(s => s.GetProperty("id").GetString() == copyId).GetProperty("status").GetString();
        }

        Assert.Equal("Unavailable", await StatusAfterAsync("set-storage-status", new { storageId = copyId, status = "Unavailable" }));
        Assert.Equal("Unavailable", await StatusAfterAsync("verify-storage", new { storageId = copyId }));
        Assert.Equal("Normal", await StatusAfterAsync("set-storage-status", new { storageId = copyId, status = "Normal" }));
        Assert.Equal("Normal", await StatusAfterAsync("verify-storage", new { storageId = copyId }));

        // 设为主副本即完成迁移：内容从新的配置读出，原来的那份留作非主副本
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/files/{fileId}:set-primary-storage", JsonSerializer.Serialize(new { storageId = copy.GetProperty("id").GetString() }), platform)).Status);
        File.Delete(blob);
        Assert.Equal((HttpStatusCode.OK, "hello"), ((await GetRawAsync(server, $"/api/files/{fileId}/content", platform)).Status, (await GetRawAsync(server, $"/api/files/{fileId}/content", platform)).Body));
        var storages = await StoragesAsync(server, platform, fileId);
        Assert.Equal(["archive", "local-default"], storages.Select(static s => s.GetProperty("storageConfigCode").GetString()).ToList());
        Assert.Equal([true, false], storages.Select(static s => s.GetProperty("isPrimary").GetBoolean()).ToList());

        static (HttpStatusCode, string?) Code((HttpStatusCode Status, JsonElement Body) result) => (result.Status, result.Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task StorageConfigs_ValidateAndGuardDefaults()
    {
        var (server, platform, tenant) = await StartAsync();
        await using var running = server;
        async Task<(HttpStatusCode, JsonElement)> CreateAsync(string token, object config) => await SendAsync(server, HttpMethod.Post, "/api/storage-configs", JsonSerializer.Serialize(config), token);

        var seeded = Assert.Single(await ListAsync(server, "storage-configs", platform));
        Assert.Equal(("local-default", "Local", true, "files"), (seeded.GetProperty("code").GetString(), seeded.GetProperty("type").GetString(), seeded.GetProperty("isDefault").GetBoolean(), seeded.GetProperty("bucket").GetString()));
        var localDefault = seeded.GetProperty("id").GetString()!;

        // 写入校验
        Assert.Equal("FILES_VALIDATION_001", (await CreateAsync(platform, new { code = "bad code", name = "x", type = "Local", bucket = "files" })).Item2.GetProperty("code").GetString());
        Assert.Equal("FILES_VALIDATION_002", (await CreateAsync(platform, new { code = "bad-bucket", name = "x", type = "Local", bucket = "Bad_Bucket" })).Item2.GetProperty("code").GetString());
        Assert.Equal("FILES_VALIDATION_003", (await CreateAsync(platform, new { code = "s3", name = "x", type = "S3", bucket = "files" })).Item2.GetProperty("code").GetString());
        Assert.Equal("FILES_VALIDATION_004", (await CreateAsync(platform, new { code = "s3", name = "x", type = "MinIO", bucket = "files", endpoint = "ftp://minio", accessKeyId = "k", secretAccessKey = "s" })).Item2.GetProperty("code").GetString());

        // S3 兼容：密钥加密存储、不回显，修改时不填即保留
        var (created, s3) = await CreateAsync(platform, new { code = "minio", name = "MinIO", type = "MinIO", bucket = "files", endpoint = "http://localhost:9000", accessKeyId = "key", secretAccessKey = "secret" });
        Assert.Equal(HttpStatusCode.Created, created);
        Assert.True(s3.GetProperty("hasSecretAccessKey").GetBoolean());
        Assert.True(s3.GetProperty("conditionalWrites").GetBoolean());
        Assert.False(s3.TryGetProperty("secretAccessKey", out _));
        var minio = s3.GetProperty("id").GetString()!;
        Assert.Equal("FILES_CONFLICT_001", (await CreateAsync(platform, new { code = "minio", name = "again", type = "Local", bucket = "files" })).Item2.GetProperty("code").GetString());
        var (updated, updatedBody) = await SendAsync(server, HttpMethod.Put, $"/api/storage-configs/{minio}", """{"name":"MinIO 2","type":"MinIO","bucket":"files","endpoint":"http://localhost:9000","accessKeyId":"key","conditionalWrites":false}""", platform);
        Assert.Equal((HttpStatusCode.OK, true, "MinIO 2", false), (updated, updatedBody.GetProperty("hasSecretAccessKey").GetBoolean(), updatedBody.GetProperty("name").GetString(), updatedBody.GetProperty("conditionalWrites").GetBoolean()));

        // 缺省配置：停用的不能设为缺省，缺省的不能停用或删除
        await SendAsync(server, HttpMethod.Post, $"/api/storage-configs/{minio}:set-status", """{"status":"Disabled"}""", platform);
        Assert.Equal("FILES_CONFLICT_006", (await SendAsync(server, HttpMethod.Post, $"/api/storage-configs/{minio}:set-default", "{}", platform)).Body.GetProperty("code").GetString());
        Assert.Equal("FILES_CONFLICT_002", (await SendAsync(server, HttpMethod.Post, $"/api/storage-configs/{localDefault}:set-status", """{"status":"Disabled"}""", platform)).Body.GetProperty("code").GetString());
        Assert.Equal("FILES_CONFLICT_002", (await SendAsync(server, HttpMethod.Delete, $"/api/storage-configs?ids={localDefault}", null, platform)).Body.GetProperty("failed")[0].GetProperty("code").GetString());

        // 换缺省：新上传落到新的缺省配置上；还有副本的配置不能删。本地存储的条件写入恒为开（传了关也不算）
        var (_, archiveBody) = await CreateAsync(platform, new { code = "archive", name = "Archive", type = "Local", bucket = "archive", isDefault = true, conditionalWrites = false });
        Assert.True(archiveBody.GetProperty("conditionalWrites").GetBoolean());
        var archive = archiveBody.GetProperty("id").GetString()!;
        Assert.False(Assert.Single(await ListAsync(server, "storage-configs", platform, """{"page":{"index":1,"size":20},"filters":[{"field":"isDefault","operator":"eq","value":"false"},{"field":"type","operator":"in","value":"Local"}]}""")).GetProperty("isDefault").GetBoolean());
        var file = (await UploadAsync(server, platform, "a.txt", Encoding.UTF8.GetBytes("archived"))).Body.GetProperty("id").GetString()!;
        Assert.Equal("archive", Assert.Single(await StoragesAsync(server, platform, file)).GetProperty("storageConfigCode").GetString());
        await SendAsync(server, HttpMethod.Post, $"/api/storage-configs/{localDefault}:set-default", "{}", platform);
        Assert.Equal("FILES_CONFLICT_003", (await SendAsync(server, HttpMethod.Delete, $"/api/storage-configs?ids={archive}", null, platform)).Body.GetProperty("failed")[0].GetProperty("code").GetString());
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/storage-configs?ids={minio}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Equal("FILES_VALIDATION_011", (await SendAsync(server, HttpMethod.Post, "/api/storage-configs:list", """{"filters":[{"field":"bucket","operator":"eq","value":"files"}]}""", platform)).Body.GetProperty("code").GetString());

        // 租户只看自己的配置；有了自己的缺省配置就不再用平台的
        Assert.Empty(await ListAsync(server, "storage-configs", tenant));
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync(tenant, new { code = "own", name = "Own", type = "Local", bucket = "contoso-files", isDefault = true })).Item1);
        var tenantFile = (await UploadAsync(server, tenant, "t.txt", Encoding.UTF8.GetBytes("tenant"))).Body.GetProperty("id").GetString()!;
        Assert.Equal("own", Assert.Single(await StoragesAsync(server, tenant, tenantFile)).GetProperty("storageConfigCode").GetString());
        Assert.Equal("FILES_NOTFOUND_002", (await SendAsync(server, HttpMethod.Get, $"/api/storage-configs/{localDefault}", null, tenant)).Body.GetProperty("code").GetString());
    }

    [Fact]
    public async Task DeletedLocalDefault_IsNotSeededAgain_NorTakesTheDefaultBack()
    {
        var (server, platform, _) = await StartAsync();
        await using var running = server;
        var localDefault = Assert.Single(await ListAsync(server, "storage-configs", platform)).GetProperty("id").GetString()!;
        await SendAsync(server, HttpMethod.Post, "/api/storage-configs", """{"code":"archive","name":"Archive","type":"Local","bucket":"archive","isDefault":true}""", platform);
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/storage-configs?ids={localDefault}", null, platform)).Body.GetProperty("failed").EnumerateArray());

        // 重启时种子再跑一遍：不重建，缺省还是运营设的那条
        await server.RunSeedersAsync();
        var remaining = Assert.Single(await ListAsync(server, "storage-configs", platform));
        Assert.Equal(("archive", true), (remaining.GetProperty("code").GetString(), remaining.GetProperty("isDefault").GetBoolean()));
    }

    /// <summary>
    /// S3 兼容存储的条件写入开关（真实服务，<see cref="S3TestService.Variable"/> 没设即跳过）
    /// </summary>
    /// <remarks>
    /// 开着时框架建实例前探测服务是否认 <c>If-None-Match: *</c>：认的服务照常上传，不认的（<see cref="IgnoringConditionsS3Proxy"/> 把 412 改成 200）建不出实例；
    /// 关掉时不探测，上传直接写入同一个服务
    /// </remarks>
    [Fact]
    public async Task StorageConfigs_ConditionalWrites_ProbeTheServiceOrWriteDirectly()
    {
        var endpoint = S3TestService.RequireEndpoint();
        using var s3 = S3TestService.Client(endpoint);
        var bucket = "basicapp-" + Guid.NewGuid().ToString("N")[..16];
        await s3.PutBucketAsync(bucket);
        try
        {
            await using var ignoring = await IgnoringConditionsS3Proxy.StartAsync(endpoint);
            var (server, platform, _) = await StartAsync();
            await using var running = server;
            async Task<string> UseAsync(string code, Uri service)
            {
                var (created, body) = await SendAsync(server, HttpMethod.Post, "/api/storage-configs", JsonSerializer.Serialize(new { code, name = code, type = "MinIO", bucket, endpoint = service.ToString(), accessKeyId = S3TestService.AccessKey, secretAccessKey = S3TestService.SecretKey, isDefault = true }), platform);
                Assert.Equal((HttpStatusCode.Created, true), (created, body.GetProperty("conditionalWrites").GetBoolean()));
                return body.GetProperty("id").GetString()!;
            }

            async Task<string> ContentAsync(string fileId)
            {
                var copy = Assert.Single(await StoragesAsync(server, platform, fileId));
                using var got = await s3.GetObjectAsync(bucket, copy.GetProperty("key").GetString());
                using var reader = new StreamReader(got.ResponseStream);
                return await reader.ReadToEndAsync();
            }

            // 认条件写入的服务：探测通过，以不覆盖写入落盘
            await UseAsync("conditional", endpoint);
            var (stored, storedBody) = await UploadAsync(server, platform, "a.txt", Encoding.UTF8.GetBytes("conditional"));
            Assert.Equal(HttpStatusCode.OK, stored);
            Assert.Equal("conditional", await ContentAsync(storedBody.GetProperty("id").GetString()!));

            // 不认条件写入的服务：开着时建不出实例，上传 503
            var config = await UseAsync("ignoring", ignoring.Url);
            var (rejected, rejectedBody) = await UploadAsync(server, platform, "b.txt", Encoding.UTF8.GetBytes("rejected"));
            Assert.Equal((HttpStatusCode.ServiceUnavailable, "OBJECTSTORAGE_UNAVAILABLE_003"), (rejected, rejectedBody.GetProperty("code").GetString()));

            // 关掉：不探测，上传直接写入同一个服务
            var (updated, updatedBody) = await SendAsync(server, HttpMethod.Put, $"/api/storage-configs/{config}", JsonSerializer.Serialize(new { name = "ignoring", type = "MinIO", bucket, endpoint = ignoring.Url.ToString(), accessKeyId = S3TestService.AccessKey, conditionalWrites = false }), platform);
            Assert.Equal((HttpStatusCode.OK, false), (updated, updatedBody.GetProperty("conditionalWrites").GetBoolean()));
            var (written, writtenBody) = await UploadAsync(server, platform, "c.txt", Encoding.UTF8.GetBytes("unconditional"));
            Assert.Equal(HttpStatusCode.OK, written);
            Assert.Equal("unconditional", await ContentAsync(writtenBody.GetProperty("id").GetString()!));

            // 分片上传同样直接写入：发起、按签名地址直传（经替身）、完成
            var (started, upload) = await SendAsync(server, HttpMethod.Post, "/api/files:start-upload", JsonSerializer.Serialize(new { originalName = "d.txt", size = 9 }), platform);
            Assert.Equal(HttpStatusCode.OK, started);
            var uploadId = upload.GetProperty("id").GetString()!;
            var (_, signed) = await SendAsync(server, HttpMethod.Post, "/api/files:sign-upload-parts", $$"""{"uploadId":"{{uploadId}}","partNumbers":[1]}""", platform);
            using (var direct = new HttpClient())
            {
                using var part = await direct.PutAsync(signed.GetProperty("parts")[0].GetProperty("url").GetString(), new ByteArrayContent(Encoding.UTF8.GetBytes("multipart")));
                Assert.Equal(HttpStatusCode.OK, part.StatusCode);
            }

            var (completed, file) = await SendAsync(server, HttpMethod.Post, "/api/files:complete-upload", JsonSerializer.Serialize(new { uploadId }), platform);
            Assert.Equal(HttpStatusCode.OK, completed);
            Assert.Equal("multipart", await ContentAsync(file.GetProperty("id").GetString()!));
        }
        finally
        {
            await S3TestService.DeleteBucketAsync(s3, bucket);
        }
    }

    /// <summary>
    /// S3 兼容存储建实例时的失败语义（真实服务，<see cref="S3TestService.Variable"/> 没设即跳过）
    /// </summary>
    /// <remarks>
    /// 框架在建命名实例时探测条件写入：凭据被拒与桶不存在时实例不建，这条配置上的上传返回对应的错误；
    /// 连不上时实例照建、后台重试，探明之前不覆盖写入返回 503；探测通过后桶里留下保留前缀下的探测键
    /// </remarks>
    [Fact]
    public async Task StorageConfigs_S3Probe_RejectsDeniedMissingAndDefersUnreachable()
    {
        var endpoint = S3TestService.RequireEndpoint();
        using var s3 = S3TestService.Client(endpoint);
        var bucket = "basicapp-" + Guid.NewGuid().ToString("N")[..16];
        await s3.PutBucketAsync(bucket);
        try
        {
            var (server, platform, _) = await StartAsync();
            await using var running = server;
            async Task<(HttpStatusCode Status, string? Code)> UploadToAsync(string code, Uri service, string targetBucket, string secret)
            {
                var (created, _) = await SendAsync(server, HttpMethod.Post, "/api/storage-configs", JsonSerializer.Serialize(new { code, name = code, type = "MinIO", bucket = targetBucket, endpoint = service.ToString(), accessKeyId = S3TestService.AccessKey, secretAccessKey = secret, isDefault = true }), platform);
                Assert.Equal(HttpStatusCode.Created, created);
                var (status, body) = await UploadAsync(server, platform, code + ".txt", Encoding.UTF8.GetBytes(code));
                return (status, status == HttpStatusCode.OK ? null : body.GetProperty("code").GetString());
            }

            // 凭据被拒、桶不存在：实例不建，上传返回探测时的错误
            Assert.Equal((HttpStatusCode.Forbidden, "OBJECTSTORAGE_DENIED_002"), await UploadToAsync("denied", endpoint, bucket, "not-the-secret"));
            Assert.Equal((HttpStatusCode.NotFound, "OBJECTSTORAGE_NOTFOUND_001"), await UploadToAsync("missing", endpoint, bucket + "-none", S3TestService.SecretKey));

            // 连不上：实例照建、后台重试，探明之前不覆盖写入是 503
            using var closed = new TcpListener(IPAddress.Loopback, 0);
            closed.Start();
            var port = ((IPEndPoint)closed.LocalEndpoint).Port;
            closed.Stop();
            Assert.Equal((HttpStatusCode.ServiceUnavailable, "OBJECTSTORAGE_UNAVAILABLE_004"), await UploadToAsync("unreachable", new Uri($"http://127.0.0.1:{port}"), bucket, S3TestService.SecretKey));

            // 探测通过：照常上传，桶里留下保留前缀下的探测键
            Assert.Equal((HttpStatusCode.OK, (string?)null), await UploadToAsync("reachable", endpoint, bucket, S3TestService.SecretKey));
            var keys = (await s3.ListObjectsV2Async(new ListObjectsV2Request { BucketName = bucket })).S3Objects.Select(o => o.Key).ToList();
            Assert.Contains(keys, k => k.StartsWith(".xihan/probe/", StringComparison.Ordinal));
        }
        finally
        {
            await S3TestService.DeleteBucketAsync(s3, bucket);
        }
    }
}
