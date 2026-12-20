// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证文件库、存储配置、导出中心与导入记录的演示种子
/// </summary>
/// <remarks>
/// 打开 <c>BasicApp:Seed:EnableDemoData</c> 才写；跑两遍不重复，运营删掉的不补
/// </remarks>
public sealed class DemoFilesSeedTests : IDisposable
{
    private const string ListAll = """{"page":{"index":1,"size":200}}""";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName, string password, string? tenant = null)
        => (await AuthFlowTests.LoginAsync(server, userName, password, tenant)).GetProperty("accessToken").GetString()!;

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string path, string token, string body = ListAll)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, path, body, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. json.GetProperty("items").EnumerateArray()];
    }

    private static async Task<(HttpStatusCode Status, byte[] Body)> ContentAsync(BasicAppTestServer server, string fileId, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/files/{fileId}/content");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await server.Client.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsByteArrayAsync());
    }

    private static JsonElement Named(List<JsonElement> items, string field, string value) => items.Single(i => i.GetProperty(field).GetString() == value);

    private static HashSet<string> Distinct(List<JsonElement> items, string field) => [.. items.Select(i => i.GetProperty(field).GetString()!)];

    [Fact]
    public async Task Library_CoversKindsStatusesAndAccessLevels_WithRealContentAndCopies_OnBothSides()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 演示租户：上传的文件 30 份（含一份秒传），另有导出中心的结果文件与聊天附件
        var files = await ListAsync(server, "/api/files:list", admin);
        var library = files.Where(f => f.GetProperty("source").GetString() is not ("export" or "chat")).ToList();
        Assert.Equal(30, library.Count);
        Assert.Equal(30, Distinct(library, "originalName").Count);
        Assert.Equal(["Archive", "Audio", "Document", "Image", "Other"], Distinct(library, "kind").Order(StringComparer.Ordinal));
        Assert.Equal(["Archived", "Corrupted", "Normal"], Distinct(library, "status").Order(StringComparer.Ordinal));
        Assert.Equal(["Authenticated", "Authorized", "Public"], Distinct(library, "accessLevel").Order(StringComparer.Ordinal));
        Assert.Equal(["fast-upload", "upload"], Distinct(library, "source").Order(StringComparer.Ordinal));
        Assert.True(Distinct(library, "createdBy").Count >= 20);
        Assert.Contains(library, f => f.GetProperty("isTemporary").GetBoolean() && f.GetProperty("expiresAt").GetDateTimeOffset() > DateTimeOffset.UtcNow);
        Assert.All(library, f => Assert.True(f.GetProperty("createdAt").GetDateTimeOffset() > DateTimeOffset.UtcNow.AddDays(-31)));
        Assert.Contains(library, f => f.GetProperty("downloadCount").GetInt32() > 0 && f.GetProperty("lastDownloadedAt").ValueKind == JsonValueKind.String);

        // 上传人来自名册：员工手册是人事上传的，秒传的那份与它共用同一个对象
        var users = await ListAsync(server, "/api/users:list", admin);
        var hr = Named(users, "userName", "hr").GetProperty("id").GetString();
        var handbook = Named(library, "originalName", "员工手册（2026 版）.pdf");
        Assert.Equal(hr, handbook.GetProperty("createdBy").GetString());
        var shared = Named(library, "originalName", "员工手册.pdf");
        Assert.Equal("fast-upload", shared.GetProperty("source").GetString());
        Assert.Equal(handbook.GetProperty("hash").GetString(), shared.GetProperty("hash").GetString());

        // 内容是真实的：Markdown 能读出正文，PNG 与 PDF 带各自的文件头
        var policy = await ContentAsync(server, Named(library, "originalName", "考勤与休假制度.md").GetProperty("id").GetString()!, admin);
        Assert.Equal(HttpStatusCode.OK, policy.Status);
        Assert.StartsWith("# 考勤与休假制度", System.Text.Encoding.UTF8.GetString(policy.Body), StringComparison.Ordinal);
        var logo = await ContentAsync(server, Named(library, "originalName", "公司 Logo.png").GetProperty("id").GetString()!, admin);
        Assert.Equal([0x89, 0x50, 0x4E, 0x47], logo.Body[..4]);
        var pdf = await ContentAsync(server, handbook.GetProperty("id").GetString()!, admin);
        Assert.StartsWith("%PDF-1.4", System.Text.Encoding.ASCII.GetString(pdf.Body), StringComparison.Ordinal);

        // 多副本：损坏的文件主副本校验失败、归档存储里的副本正常；另一份的副本不可用
        var corrupted = Named(library, "originalName", "前端构建产物 1.4.0.zip");
        Assert.Equal("Corrupted", corrupted.GetProperty("status").GetString());
        var (_, storageBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/files/{corrupted.GetProperty("id").GetString()}:storages", token: admin));
        var storages = storageBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(2, storages.Count);
        var primary = storages.Single(s => s.GetProperty("isPrimary").GetBoolean());
        Assert.Equal(("VerificationFailed", "hash-mismatch"), (primary.GetProperty("status").GetString(), primary.GetProperty("remark").GetString()));
        var copy = storages.Single(s => !s.GetProperty("isPrimary").GetBoolean());
        Assert.Equal(("demo-archive", "Normal"), (copy.GetProperty("storageConfigCode").GetString(), copy.GetProperty("status").GetString()));
        var (_, serversBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, $"/api/files/{Named(library, "originalName", "服务器清单.csv").GetProperty("id").GetString()}:storages", token: admin));
        Assert.Contains(serversBody.GetProperty("items").EnumerateArray(), s => s.GetProperty("status").GetString() == "Unavailable");

        // 存储配置：本租户一条启用的本地归档、三条停用的占位配置，都不是缺省
        var tenantConfigs = await ListAsync(server, "/api/storage-configs:list", admin);
        var archive = Named(tenantConfigs, "code", "demo-archive");
        Assert.Equal(("Local", "Active", false), (archive.GetProperty("type").GetString(), archive.GetProperty("status").GetString(), archive.GetProperty("isDefault").GetBoolean()));
        foreach (var (code, type) in new[] { ("demo-oss", "Oss"), ("demo-minio", "MinIO"), ("demo-cos", "Cos") })
        {
            var config = Named(tenantConfigs, "code", code);
            Assert.Equal((type, "Disabled", true, "demo-placeholder-key"), (config.GetProperty("type").GetString(), config.GetProperty("status").GetString(), config.GetProperty("hasSecretAccessKey").GetBoolean(), config.GetProperty("accessKeyId").GetString()));
        }

        // 平台一侧：缺省本地存储之外另有归档与四种远端占位配置，文件也有一批
        var superadmin = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var platformConfigs = await ListAsync(server, "/api/storage-configs:list", superadmin);
        Assert.Equal(["Cos", "Local", "MinIO", "Oss", "S3"], Distinct(platformConfigs, "type").Order(StringComparer.Ordinal));
        Assert.Single(platformConfigs, c => c.GetProperty("isDefault").GetBoolean());
        Assert.All(platformConfigs.Where(c => c.GetProperty("type").GetString() != "Local"), c => Assert.Equal("Disabled", c.GetProperty("status").GetString()));
        var platformFiles = await ListAsync(server, "/api/files:list", superadmin);
        Assert.Equal(10, platformFiles.Count(f => f.GetProperty("source").GetString() == "upload"));
        Assert.Contains(platformFiles, f => f.GetProperty("accessLevel").GetString() == "Public");
        Assert.Contains(platformFiles, f => f.GetProperty("status").GetString() == "Archived");

        // 运营删掉一份，再跑种子不补，也不重复写其他的
        var (removed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/files?ids={Named(library, "originalName", "缺陷统计.csv").GetProperty("id").GetString()}", token: admin));
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        await server.RunSeedersAsync();
        var after = await ListAsync(server, "/api/files:list", admin);
        Assert.Equal(files.Count - 1, after.Count);
        Assert.DoesNotContain(after, f => f.GetProperty("originalName").GetString() == "缺陷统计.csv");
        Assert.Equal(tenantConfigs.Count, (await ListAsync(server, "/api/storage-configs:list", admin)).Count);
    }

    [Fact]
    public async Task ExportCenter_CoversEveryStatus_PerRequester_AndImportHistoriesCoverOutcomes()
    {
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        await server.RunSeedersAsync();
        var admin = await LoginAsync(server, "admin", "Demo@123456", "demo");

        // 导出中心只列本人的：演示管理员四种状态都有，来源是真实的列表操作
        var tasks = await ListAsync(server, "/api/export-tasks:list", admin);
        Assert.Equal(11, tasks.Count);
        Assert.Equal(["Failed", "Pending", "Processing", "Success"], Distinct(tasks, "status").Order(StringComparer.Ordinal));
        Assert.Contains("users.list", Distinct(tasks, "businessType"));
        Assert.Contains("operation-logs.list", Distinct(tasks, "businessType"));
        Assert.Equal(["Csv", "Xlsx"], Distinct(tasks, "format").Order(StringComparer.Ordinal));
        Assert.Equal(["All", "CurrentPage", "SearchResult"], Distinct(tasks, "scope").Order(StringComparer.Ordinal));
        Assert.Equal(["interrupted", "已取消", "查询超时：时间范围内的访问日志太多，请缩小到 7 天以内再导出。"], tasks.Where(t => t.GetProperty("status").GetString() == "Failed").Select(t => t.GetProperty("errorMessage").GetString()!).Order(StringComparer.Ordinal));
        var processing = tasks.Single(t => t.GetProperty("status").GetString() == "Processing");
        Assert.Equal((45, 54L, 120L), (processing.GetProperty("progress").GetInt32(), processing.GetProperty("processedCount").GetInt64(), processing.GetProperty("totalCount").GetInt64()));

        // 7 天内的成功任务带可下载的结果文件，名册导出的行数与名册人数一致；过了 7 天的只留文件名
        var roster = Named(tasks, "taskName", "全员名册");
        Assert.Equal(("Success", 100, 33L), (roster.GetProperty("status").GetString(), roster.GetProperty("progress").GetInt32(), roster.GetProperty("totalCount").GetInt64()));
        var (status, content) = await ContentAsync(server, roster.GetProperty("fileId").GetString()!, admin);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal("PK"u8.ToArray(), content[..2]);
        var logs = Named(tasks, "taskName", "近 7 天操作日志");
        var csv = await ContentAsync(server, logs.GetProperty("fileId").GetString()!, admin);
        Assert.Equal(17, System.Text.Encoding.UTF8.GetString(csv.Body).Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Length);
        var expired = Named(tasks, "taskName", "离职人员名单");
        Assert.Equal((JsonValueKind.Null, "离职人员名单.csv"), (expired.GetProperty("fileId").ValueKind, expired.GetProperty("fileName").GetString()));

        // 导入弹窗里的最近导入：全部成功、部分失败带错误行、全部失败
        var (_, recentBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/import-histories:recent?pageCode=identity.users", token: admin));
        var recent = recentBody.GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["12 月新员工.xlsx", "实习生批量导入.csv", "外包顾问.xlsx"], recent.Select(r => r.GetProperty("fileName").GetString()).ToList());
        Assert.Equal([(6, 0), (5, 3), (0, 3)], recent.Select(r => (r.GetProperty("successCount").GetInt32(), r.GetProperty("failCount").GetInt32())).ToList());
        var errors = JsonElement.Parse(recent[1].GetProperty("errorSummary").GetString()!);
        Assert.Equal([2, 5, 7], errors.EnumerateArray().Select(e => e.GetProperty("row").GetInt32()).ToList());
        var (_, positionsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/import-histories:recent?pageCode=organization.positions", token: admin));
        Assert.Single(positionsBody.GetProperty("items").EnumerateArray());

        // 平台一侧：超管自己的导出任务与导入记录
        var superadmin = await LoginAsync(server, "superadmin", "SuperAdmin@123");
        var platformTasks = await ListAsync(server, "/api/export-tasks:list", superadmin);
        Assert.Equal(5, platformTasks.Count);
        Assert.Equal(["Failed", "Pending", "Success"], Distinct(platformTasks, "status").Order(StringComparer.Ordinal));
        var tenants = Named(platformTasks, "taskName", "租户清单");
        Assert.Equal(6L, tenants.GetProperty("totalCount").GetInt64());
        Assert.Equal(HttpStatusCode.OK, (await ContentAsync(server, tenants.GetProperty("fileId").GetString()!, superadmin)).Status);
        var (_, configsBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/import-histories:recent?pageCode=settings.configs", token: superadmin));
        Assert.Single(configsBody.GetProperty("items").EnumerateArray());

        // 删掉的任务不补，再跑也不重复
        var (removed, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Delete, $"/api/export-tasks?ids={expired.GetProperty("id").GetString()}", token: admin));
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        await server.RunSeedersAsync();
        Assert.Equal(10, (await ListAsync(server, "/api/export-tasks:list", admin)).Count);
        var (_, again) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/import-histories:recent?pageCode=identity.users&count=50", token: admin));
        Assert.Equal(3, again.GetProperty("items").GetArrayLength());
    }
}
