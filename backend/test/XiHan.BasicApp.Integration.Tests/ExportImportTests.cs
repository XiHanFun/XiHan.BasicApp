// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Files;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Infrastructure;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Runtime.Schema;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Scheduling.Abstractions.Schedulers;
using XiHan.Framework.Security.Abstractions.Authentication;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证导出中心与导入历史
/// </summary>
/// <remarks>
/// 导出某个列表操作的查询结果（后台以发起人的身份逐页调用，CSV 带 BOM、XLSX 是 OOXML 包），结果存成临时文件经签名地址下载；
/// 时间列按发起人的时区写；发起人没有列表操作的权限即任务失败；任务与导入历史都只看得到自己的；删除任务连同结果文件
/// 多个实例各跑各的：持有作业的实例替任务报活，只有没人报活的才记为中断；超过一次导出的上限时写明没有导全
/// </remarks>
public sealed class ExportImportTests : IDisposable
{
    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-export-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? json, string? token)
    {
        var (response, body) = await server.SendAsync(BasicAppTestServer.Request(method, path, json, token));
        return (response.StatusCode, body);
    }

    private static object Submit(string businessType, string format = "Csv", string scope = "SearchResult", string? keyword = null) => new
    {
        businessType,
        format,
        scope,
        taskName = "users-" + format,
        querySnapshot = JsonSerializer.Serialize(new { page = new { index = 1, size = 20 }, filters = Array.Empty<object>(), sorts = Array.Empty<object>(), keyword }),
        columns = new object[] { new { key = "userName", title = "Login" }, new { key = "status", title = "Status", valueMap = new Dictionary<string, string> { ["Active"] = "启用" } } },
    };

    private static async Task<JsonElement> FinishedAsync(BasicAppTestServer server, string token, string taskId)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var (_, task) = await SendAsync(server, HttpMethod.Get, $"/api/export-tasks/{taskId}", null, token);
            if (task.GetProperty("status").GetString() is "Success" or "Failed")
            {
                return task;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Export task {taskId} did not finish.");
    }

    private static async Task<byte[]> DownloadAsync(BasicAppTestServer server, string token, string fileId)
    {
        var link = (await SendAsync(server, HttpMethod.Get, $"/api/files/{fileId}:presign", null, token)).Body.GetProperty("url").GetString()!;
        return await server.Client.GetByteArrayAsync(link);
    }

    [Fact]
    public async Task CsvCells_CannotRunAsFormulas_AndPlainNumbersStayAsTheyAre()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        foreach (var (name, display, phone) in new[] { ("fx-formula", "=HYPERLINK(\"http://evil.test\",\"x\")", "+8613800000000"), ("fx-at", "@SUM(A1)", "13800000001"), ("fx-plain", "张三", "13800000002") })
        {
            var (created, body) = await SendAsync(server, HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = name, displayName = display, phoneNumber = phone, password = "Pass@123456" }), platform);
            Assert.True(created == HttpStatusCode.Created, body.ToString());
        }

        var request = new
        {
            businessType = "users.list",
            format = "Csv",
            scope = "SearchResult",
            taskName = "formula",
            querySnapshot = JsonSerializer.Serialize(new { page = new { index = 1, size = 20 }, filters = Array.Empty<object>(), sorts = Array.Empty<object>(), keyword = "fx-" }),
            columns = new object[] { new { key = "userName", title = "Login" }, new { key = "displayName", title = "Name" }, new { key = "phoneNumber", title = "Phone" } },
        };
        var (_, task) = await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(request), platform);
        var done = await FinishedAsync(server, platform, task.GetProperty("id").GetString()!);
        var bytes = await DownloadAsync(server, platform, done.GetProperty("fileId").GetString()!);
        var csv = Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);

        Assert.Contains("fx-formula,\"'=HYPERLINK(\"\"http://evil.test\"\",\"\"x\"\")\",+8613800000000\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("fx-at,'@SUM(A1),13800000001\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("fx-plain,张三,13800000002\r\n", csv, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TimeColumns_AreWrittenInTheRequestersTimeZone()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        await SendAsync(server, HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = "tz-ann", displayName = "tz-ann", password = "Pass@123456" }), platform);
        var query = new { page = new { index = 1, size = 20 }, filters = Array.Empty<object>(), sorts = Array.Empty<object>(), keyword = "tz-ann" };
        var raw = (await SendAsync(server, HttpMethod.Post, "/api/users:list", JsonSerializer.Serialize(query), platform)).Body.GetProperty("items")[0].GetProperty("createdAt").GetString()!;
        var local = DateTimeOffset.Parse(raw, CultureInfo.InvariantCulture).ToOffset(TimeSpan.FromHours(8));
        object[] typed = [new { key = "createdAt", title = "Created", type = "DateTime" }, new { key = "createdAt", title = "Day", type = "Date" }, new { key = "createdAt", title = "Raw" }];
        async Task<byte[]> ExportAsync(object request)
        {
            var (status, submitted) = await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(request), platform);
            Assert.True(status == HttpStatusCode.OK, submitted.ToString());
            var done = await FinishedAsync(server, platform, submitted.GetProperty("id").GetString()!);
            Assert.True(done.GetProperty("status").GetString() == "Success", done.ToString());
            return await DownloadAsync(server, platform, done.GetProperty("fileId").GetString()!);
        }

        // CSV 与 Excel 写同样的文字；没声明成时间的列照原文
        var snapshot = JsonSerializer.Serialize(query);
        var (time, day) = (local.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        var csv = await ExportAsync(new { businessType = "users.list", format = "Csv", querySnapshot = snapshot, columns = typed, timeZone = "Asia/Shanghai" });
        Assert.Equal($"Created,Day,Raw\r\n{time},{day},{raw}\r\n", Encoding.UTF8.GetString(csv, 3, csv.Length - 3));
        var xlsx = await ExportAsync(new { businessType = "users.list", format = "Xlsx", querySnapshot = snapshot, columns = typed, timeZone = "Asia/Shanghai" });
        await using var archive = new ZipArchive(new MemoryStream(xlsx));
        using var sheet = new StreamReader(archive.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var cells = await sheet.ReadToEndAsync(TestContext.Current.CancellationToken);
        Assert.Contains($">{time}<", cells, StringComparison.Ordinal);
        Assert.Contains($">{day}<", cells, StringComparison.Ordinal);

        // 没带时区的提交照样导完，时间写原文
        var plain = await ExportAsync(new { businessType = "users.list", format = "Csv", querySnapshot = snapshot, columns = typed });
        Assert.Equal($"Created,Day,Raw\r\n{raw},{raw},{raw}\r\n", Encoding.UTF8.GetString(plain, 3, plain.Length - 3));

        // 不认得的时区在提交时拒绝
        var (rejected, body) = await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(new { businessType = "users.list", columns = typed, timeZone = "Mars/Olympus" }), platform);
        Assert.Equal((HttpStatusCode.BadRequest, FilesErrors.ExportTimeZoneInvalid), (rejected, body.GetProperty("code").GetString()));
    }

    [Theory]
    [InlineData("DateTime", "2026-12-24T19:01:37.339339+00:00", "Asia/Shanghai", "2026-12-25 03:01:37")]
    [InlineData("DateTime", "2026-12-24T19:01:37Z", "UTC", "2026-12-24 19:01:37")]
    [InlineData("Date", "2026-12-24T19:01:37Z", "Asia/Shanghai", "2026-12-25")]
    // 夏令时按那一刻的时差
    [InlineData("DateTime", "2026-07-01T12:00:00Z", "America/New_York", "2026-07-01 08:00:00")]
    [InlineData("DateTime", "2026-12-01T12:00:00Z", "America/New_York", "2026-12-01 07:00:00")]
    // 只有日历日的不换算，免得挪到前一天；读不成时刻的（如被脱敏的）照原文
    [InlineData("Date", "2026-12-24", "America/New_York", "2026-12-24")]
    [InlineData("DateTime", "***", "Asia/Shanghai", "***")]
    [InlineData("DateTime", null, "Asia/Shanghai", "")]
    // 没写取值形状的列快照、没有时区的作业都照原文
    [InlineData(null, "2026-12-24T19:01:37Z", "Asia/Shanghai", "2026-12-24T19:01:37Z")]
    [InlineData("DateTime", "2026-12-24T19:01:37Z", null, "2026-12-24T19:01:37Z")]
    public void ExportColumn_WritesInstantsByItsTypeAndTheZone(string? type, string? value, string? zone, string expected)
    {
        var columns = ExportColumn.Parse(type is null ? """[{"key":"at","title":"At"}]""" : $$"""[{"key":"at","title":"At","type":"{{type}}"}]""");
        var row = JsonSerializer.SerializeToElement(new { at = value });
        Assert.Equal(expected, Assert.Single(columns).TextOf(row, zone is null ? null : TimeZoneInfo.FindSystemTimeZoneById(zone)));
    }

    [Fact]
    public async Task Exports_RunAsTheRequester_AndImportHistoryStaysPersonal()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        foreach (var name in new[] { "exp-ann", "exp-bob", "exp-cat" })
        {
            await SendAsync(server, HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = name, displayName = name, password = "Pass@123456" }), platform);
        }

        // 校验：只能导出列表操作
        Assert.Equal("FILES_VALIDATION_012", (await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(Submit("users.get")), platform)).Body.GetProperty("code").GetString());

        // CSV：按快照里的关键字导搜索结果，带 BOM 与表头，枚举按映射显示
        var (submitted, csvTask) = await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(Submit("users.list", keyword: "exp-")), platform);
        Assert.Equal(HttpStatusCode.OK, submitted);
        Assert.Equal("Pending", csvTask.GetProperty("status").GetString());
        var csvDone = await FinishedAsync(server, platform, csvTask.GetProperty("id").GetString()!);
        Assert.Equal(("Success", 3L, 100), (csvDone.GetProperty("status").GetString(), csvDone.GetProperty("processedCount").GetInt64(), csvDone.GetProperty("progress").GetInt32()));
        var csvBytes = await DownloadAsync(server, platform, csvDone.GetProperty("fileId").GetString()!);
        Assert.Equal([0xEF, 0xBB, 0xBF], csvBytes[..3]);
        var csv = Encoding.UTF8.GetString(csvBytes, 3, csvBytes.Length - 3);
        Assert.StartsWith("Login,Status\r\n", csv, StringComparison.Ordinal);
        Assert.Contains("exp-bob,启用\r\n", csv, StringComparison.Ordinal);
        Assert.DoesNotContain("superadmin", csv, StringComparison.Ordinal);
        Assert.Equal("users-Csv.csv", csvDone.GetProperty("fileName").GetString());

        // XLSX：全部（去掉关键字）也导出，是 zip 包
        var xlsxTask = (await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(Submit("users.list", "Xlsx", "All", keyword: "nobody")), platform)).Body;
        var xlsxDone = await FinishedAsync(server, platform, xlsxTask.GetProperty("id").GetString()!);
        Assert.Equal("Success", xlsxDone.GetProperty("status").GetString());
        Assert.True(xlsxDone.GetProperty("processedCount").GetInt64() >= 4);
        Assert.Equal("PK"u8.ToArray(), (await DownloadAsync(server, platform, xlsxDone.GetProperty("fileId").GetString()!))[..2]);
        Assert.Equal("FILES_CONFLICT_007", (await SendAsync(server, HttpMethod.Post, $"/api/export-tasks/{xlsxDone.GetProperty("id").GetString()}:cancel", "{}", platform)).Body.GetProperty("code").GetString());

        // 发起人没有列表操作的权限：任务失败，原因是那个操作的拒绝；任务只有自己看得到
        await SendAsync(server, HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = "viewer", displayName = "viewer", password = "Pass@123456" }), platform);
        var viewer = (await AuthFlowTests.LoginAsync(server, "viewer", "Pass@123456")).GetProperty("accessToken").GetString()!;
        var deniedTask = (await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(Submit("users.list")), viewer)).Body;
        var denied = await FinishedAsync(server, viewer, deniedTask.GetProperty("id").GetString()!);
        Assert.Equal("Failed", denied.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(denied.GetProperty("errorMessage").GetString()));
        Assert.Equal("FILES_NOTFOUND_005", (await SendAsync(server, HttpMethod.Get, $"/api/export-tasks/{deniedTask.GetProperty("id").GetString()}", null, platform)).Body.GetProperty("code").GetString());
        var mine = (await SendAsync(server, HttpMethod.Post, "/api/export-tasks:list", """{"page":{"index":1,"size":20},"filters":[{"field":"status","operator":"in","value":"Success"}]}""", platform)).Body;
        Assert.Equal(2, mine.GetProperty("total").GetInt32());

        // 租户一侧的导出落在租户自己的文件里
        var tenantTask = (await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(Submit("users.list")), tenant)).Body;
        var tenantDone = await FinishedAsync(server, tenant, tenantTask.GetProperty("id").GetString()!);
        Assert.Equal("Success", tenantDone.GetProperty("status").GetString());
        var tenantFile = tenantDone.GetProperty("fileId").GetString()!;
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Get, $"/api/files/{tenantFile}", null, tenant)).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(server, HttpMethod.Get, $"/api/files/{tenantFile}", null, platform)).Status);

        // 删除任务连同结果文件
        var csvFile = csvDone.GetProperty("fileId").GetString()!;
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/export-tasks?ids={csvDone.GetProperty("id").GetString()}", null, platform)).Body.GetProperty("failed").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(server, HttpMethod.Get, $"/api/files/{csvFile}", null, platform)).Status);

        // 导入历史：只看自己的，最近的在前，条数受限
        foreach (var (file, ok) in new[] { ("a.csv", 3), ("b.csv", 5) })
        {
            Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, "/api/import-histories", JsonSerializer.Serialize(new { pageCode = "organization.positions", fileName = file, totalCount = ok + 1, successCount = ok, failCount = 1, errorSummary = "[{\"row\":2}]" }), platform)).Status);
        }

        await SendAsync(server, HttpMethod.Post, "/api/import-histories", JsonSerializer.Serialize(new { pageCode = "organization.positions", fileName = "other.csv", totalCount = 1, successCount = 1, failCount = 0 }), viewer);
        var recent = (await SendAsync(server, HttpMethod.Get, "/api/import-histories:recent?pageCode=organization.positions&count=1", null, platform)).Body.GetProperty("items");
        Assert.Equal("b.csv", Assert.Single(recent.EnumerateArray()).GetProperty("fileName").GetString());
        Assert.Equal(2, (await SendAsync(server, HttpMethod.Get, "/api/import-histories:recent?pageCode=organization.positions", null, platform)).Body.GetProperty("items").GetArrayLength());

        // 没有登录用户的调用没处记：原因说的是导入，不是导出
        var (nobody, nobodyBody) = await SendAsync(server, HttpMethod.Post, "/api/import-histories", JsonSerializer.Serialize(new { pageCode = "organization.positions", fileName = "x.csv", totalCount = 1, successCount = 1, failCount = 0 }), TestTokens.Issue("service", null));
        Assert.Equal((HttpStatusCode.ServiceUnavailable, FilesErrors.ImportCredentialMissing), (nobody, nobodyBody.GetProperty("code").GetString()));
    }

    [Fact]
    public async Task DeletedTask_IsLeftAlone_WhenItsRunEndsInFailure()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        var ids = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            var (_, submitted) = await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(Submit("users.list")), platform);
            await FinishedAsync(server, platform, submitted.GetProperty("id").GetString()!);
            ids.Add(submitted.GetProperty("id").GetGuid());
        }

        // 两个都改成还在排队，第一个随后被发起人删掉
        var rows = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ctx.CancellationToken);
            var client = unitOfWork.ConnectionFor(typeof(SysExportTask));
            await client.Updateable<SysExportTask>().SetColumns(static t => new SysExportTask { Status = ExportTaskStatus.Pending }).Where(t => ids.Contains(t.Id)).ExecuteCommandAsync(ctx.CancellationToken);
            return await client.Queryable<SysExportTask>().ClearFilter().Where(t => ids.Contains(t.Id)).ToListAsync(ctx.CancellationToken);
        });
        Assert.Empty((await SendAsync(server, HttpMethod.Delete, $"/api/export-tasks?ids={ids[0]}", null, platform)).Body.GetProperty("failed").EnumerateArray());

        // 凭据已经用不了，两个都以失败收尾：留着的记下失败，删掉的不再动
        var queue = server.Services.GetRequiredService<FileTaskJobs<ExportJob>>();
        foreach (var row in ids.Select(id => rows.Single(r => r.Id == id)))
        {
            Assert.True(queue.Enqueue(new ExportJob(row.Id, row.TenantId, row.TaskName, row.RequesterId, null, new AuthenticationCredential("Bearer", "expired"))));
        }

        Assert.Equal("Failed", (await FinishedAsync(server, platform, ids[1].ToString())).GetProperty("status").GetString());
        var first = ids[0];
        var deleted = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            await ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysExportTask)).Queryable<SysExportTask>().ClearFilter().Where(t => t.Id == first).ToListAsync(ctx.CancellationToken));
        var gone = Assert.Single(deleted);
        Assert.Equal((true, ExportTaskStatus.Pending, null), (gone.IsDeleted, gone.Status, gone.ErrorMessage));
    }

    [Fact]
    public async Task UnfinishedTasks_AreMarkedInterrupted_AndTheRestIsLeftAlone()
    {
        var (server, _, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        var requester = Guid.NewGuid();
        // 两侧各有没执行完、也没人报活的，另有别的实例正在跑的、已完成的与已删除的
        var gone = DateTimeOffset.UtcNow - FileTaskHeartbeat.Expiry - TimeSpan.FromMinutes(1);
        SysExportTask Export(string side, ExportTaskStatus status, DateTimeOffset? heartbeat = null, bool deleted = false) => new() { Id = Guid.NewGuid(), TenantId = side, BusinessType = "users.list", TaskName = "e", RequesterId = requester, Status = status, HeartbeatAt = heartbeat, IsDeleted = deleted };
        SysImportTask Import(string side, ImportTaskStatus status, DateTimeOffset? heartbeat = null, bool deleted = false) => new() { Id = Guid.NewGuid(), TenantId = side, BusinessType = "users.import", PageCode = "p", TaskName = "i", SourceFileName = "a.csv", RequesterId = requester, Status = status, HeartbeatAt = heartbeat, IsDeleted = deleted };
        SysExportTask[] exports = [Export("platform", ExportTaskStatus.Pending), Export("acme", ExportTaskStatus.Processing, gone), Export("acme", ExportTaskStatus.Processing, DateTimeOffset.UtcNow), Export("platform", ExportTaskStatus.Success), Export("platform", ExportTaskStatus.Pending, deleted: true)];
        SysImportTask[] imports = [Import("platform", ImportTaskStatus.Pending), Import("acme", ImportTaskStatus.Processing, gone), Import("acme", ImportTaskStatus.Pending, DateTimeOffset.UtcNow), Import("platform", ImportTaskStatus.Success), Import("platform", ImportTaskStatus.Pending, deleted: true)];
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ctx.CancellationToken);
            await unitOfWork.ConnectionFor(typeof(SysExportTask)).Insertable(exports).ExecuteCommandAsync(ctx.CancellationToken);
            return await unitOfWork.ConnectionFor(typeof(SysImportTask)).Insertable(imports).ExecuteCommandAsync(ctx.CancellationToken);
        });

        await server.Services.GetRequiredService<ExportRunner>().InterruptLeftoversAsync(TestContext.Current.CancellationToken);
        await server.Services.GetRequiredService<ImportRunner>().InterruptLeftoversAsync(TestContext.Current.CancellationToken);

        var (exported, imported) = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            return (
                await unitOfWork.ConnectionFor(typeof(SysExportTask)).Queryable<SysExportTask>().ClearFilter().Where(t => t.RequesterId == requester).ToListAsync(ctx.CancellationToken),
                await unitOfWork.ConnectionFor(typeof(SysImportTask)).Queryable<SysImportTask>().ClearFilter().Where(t => t.RequesterId == requester).ToListAsync(ctx.CancellationToken));
        });
        (ExportTaskStatus, string?, bool)[] expectedExports = [(ExportTaskStatus.Failed, "interrupted", true), (ExportTaskStatus.Failed, "interrupted", true), (ExportTaskStatus.Processing, null, false), (ExportTaskStatus.Success, null, false), (ExportTaskStatus.Pending, null, false)];
        Assert.Equal(expectedExports, exports.Select(e => exported.Single(t => t.Id == e.Id)).Select(static t => (t.Status, t.ErrorMessage, t.FinishedAt is not null)));
        (ImportTaskStatus, string?, bool)[] expectedImports = [(ImportTaskStatus.Failed, "interrupted", true), (ImportTaskStatus.Failed, "interrupted", true), (ImportTaskStatus.Pending, null, false), (ImportTaskStatus.Success, null, false), (ImportTaskStatus.Pending, null, false)];
        Assert.Equal(expectedImports, imports.Select(e => imported.Single(t => t.Id == e.Id)).Select(static t => (t.Status, t.ErrorMessage, t.FinishedAt is not null)));
    }

    [Fact]
    public async Task TasksHeldByAnotherInstance_SurviveThisOnesSweep_UntilThatInstanceStops()
    {
        var (server, _, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        // 两个任务都很久没报活了，其中一个在另一个实例手里（自己的队列与运行器，不起循环）
        var stale = DateTimeOffset.UtcNow - FileTaskHeartbeat.Expiry - TimeSpan.FromMinutes(1);
        SysExportTask Row() => new() { Id = Guid.NewGuid(), TenantId = "platform", BusinessType = "users.list", TaskName = "e", RequesterId = Guid.NewGuid(), Status = ExportTaskStatus.Processing, HeartbeatAt = stale };
        SysExportTask[] tasks = [Row(), Row()];
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ctx.CancellationToken);
            return await unitOfWork.ConnectionFor(typeof(SysExportTask)).Insertable(tasks).ExecuteCommandAsync(ctx.CancellationToken);
        });
        var held = new FileTaskJobs<ExportJob>();
        var other = Runner(server, held);
        var job = new ExportJob(tasks[0].Id, "platform", "e", tasks[0].RequesterId, null, new AuthenticationCredential("Bearer", "unused"));
        held.Enqueue(job);

        // 那个实例报一次活，这边再收拾：只有没人管的那个记为中断
        await other.KeepAliveAsync(TestContext.Current.CancellationToken);
        await server.Services.GetRequiredService<ExportRunner>().InterruptLeftoversAsync(TestContext.Current.CancellationToken);
        Assert.Equal([(ExportTaskStatus.Processing, null), (ExportTaskStatus.Failed, "interrupted")], await StatesAsync(server, tasks));

        // 那个实例正常停下：手里的当场记为中断，不用等报活时间过期
        await other.InterruptHeldAsync(TestContext.Current.CancellationToken);
        Assert.Equal((ExportTaskStatus.Failed, "interrupted"), (await StatesAsync(server, tasks))[0]);

        // 执行完松了手的不再替它报活
        held.Release(job);
        Assert.Empty(held.Held);
    }

    [Fact]
    public async Task MoreRowsThanTheLimit_AreCut_AndTheTaskSaysSo()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        for (var index = 0; index < 2; index++)
        {
            var (created, body) = await SendAsync(server, HttpMethod.Post, "/api/users", JsonSerializer.Serialize(new { userName = $"limited{index}", displayName = $"Limited {index}", password = "Limited@123456" }), platform);
            Assert.True(created == HttpStatusCode.Created, body.GetRawText());
        }

        // 先照常导一次：全部的行都在，任务上没有说明
        var (_, whole) = await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(Submit("users.list")), platform);
        var complete = await FinishedAsync(server, platform, whole.GetProperty("id").GetString()!);
        var total = complete.GetProperty("totalCount").GetInt64();
        Assert.True(total >= 3, complete.GetRawText());
        Assert.Equal(JsonValueKind.Null, complete.GetProperty("errorMessage").ValueKind);

        // 同样的任务交给上限两行的运行器：只写两行，任务算成功但写明没有导全
        var task = new SysExportTask { Id = Guid.NewGuid(), TenantId = "platform", BusinessType = "users.list", TaskName = "limited", Format = ExportFormat.Csv, Scope = ExportScope.All, FieldsSnapshot = """[{"key":"userName","title":"Login"}]""", RequesterId = Guid.Empty, HeartbeatAt = DateTimeOffset.UtcNow };
        await SettingsTestHost.InvokeAsync(server, null, async ctx =>
        {
            var client = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysExportTask));
            // 发起人就是提交上一个任务的人
            var submitted = whole.GetProperty("id").GetGuid();
            task.RequesterId = (await client.Queryable<SysExportTask>().ClearFilter().Where(t => t.Id == submitted).FirstAsync(ctx.CancellationToken)).RequesterId;
            return await client.Insertable(task).ExecuteCommandAsync(ctx.CancellationToken);
        });
        var queue = new FileTaskJobs<ExportJob>();
        var runner = Runner(server, queue, maxRows: 2);
        using var stopping = new CancellationTokenSource();
        var loop = runner.RunAsync(stopping.Token);
        queue.Enqueue(new ExportJob(task.Id, "platform", task.TaskName, task.RequesterId, "zh-CN", new AuthenticationCredential("Bearer", platform)));
        var limited = await FinishedAsync(server, platform, task.Id.ToString());
        await stopping.CancelAsync();
        await loop;

        Assert.True(limited.GetProperty("status").GetString() == "Success", limited.GetRawText());
        Assert.Equal((2, $"没有导全：只导出了前 2 行，共 {total} 行，请缩小筛选范围分几次导"), (limited.GetProperty("totalCount").GetInt64(), limited.GetProperty("errorMessage").GetString()));
        var lines = Encoding.UTF8.GetString(await DownloadAsync(server, platform, limited.GetProperty("fileId").GetString()!)).TrimEnd().Split("\r\n");
        Assert.Equal(3, lines.Length);
    }

    /// <summary>
    /// 另建一个导出运行器，当作另一个实例
    /// </summary>
    /// <param name="server">测试宿主</param>
    /// <param name="queue">它自己的队列</param>
    /// <param name="maxRows">一次导出至多多少行</param>
    private static ExportRunner Runner(BasicAppTestServer server, FileTaskJobs<ExportJob> queue, long maxRows = 1_000_000)
        => new(queue, server.Services.GetRequiredService<IServiceScopeFactory>(), server.Services.GetRequiredService<App>(), server.Services.GetRequiredService<TenantSchemas>(), TimeProvider.System, server.Services.GetRequiredService<ILogger<ExportRunner>>()) { MaxRows = maxRows };

    /// <summary>
    /// 读几个导出任务的状态与失败原因，次序与传入的一致
    /// </summary>
    /// <param name="server">测试宿主</param>
    /// <param name="tasks">任务</param>
    private static async Task<IReadOnlyList<(ExportTaskStatus Status, string? ErrorMessage)>> StatesAsync(BasicAppTestServer server, IReadOnlyList<SysExportTask> tasks)
    {
        var ids = tasks.Select(static t => t.Id).ToList();
        var rows = await SettingsTestHost.InvokeAsync(server, null, async ctx =>
            await ctx.Services.GetRequiredService<SqlSugarUnitOfWork>().ConnectionFor(typeof(SysExportTask)).Queryable<SysExportTask>().ClearFilter().Where(t => ids.Contains(t.Id)).ToListAsync(ctx.CancellationToken));
        return [.. ids.Select(id => rows.Single(r => r.Id == id)).Select(static r => (r.Status, r.ErrorMessage))];
    }

    /// <summary>
    /// 前端列表页声明的导出中心业务类型
    /// </summary>
    /// <remarks>
    /// 与 <c>frontend/src/modules/files/views/export-center/export-center.ts</c> 的 <c>KNOWN_BUSINESS_TYPES</c> 一致；岗位只在租户一侧
    /// </remarks>
    private static readonly string[] _pageListOperations =
    [
        "users.list", "sessions.list", "roles.list", "permissions.list", "menus.list", "delegations.list", "permission-requests.list", "field-security.list", "constraint-rules.list",
        "tenants.list", "editions.list",
        "operation-logs.list", "access-logs.list", "login-logs.list", "exception-logs.list", "diff-logs.list", "open-api-logs.list", "outbound-call-logs.list", "permission-change-logs.list", "condition-hits.list",
        "files.list", "oauth-apps.list", "message-templates.list", "emails.list", "sms.list", "notifications.list",
        "configs.list", "dicts.list", "dict-items.list", "numbering-rules.list", "jobs.list", "versions.list",
    ];

    [Fact]
    public async Task EveryPageListOperation_Exports_IncludingWholeListsTreesAndNestedFields()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        async Task<(JsonElement Task, string Csv)> ExportAsync(string businessType, string scope, object query, object[] columns, string? token = null)
        {
            token ??= platform;
            var request = new { businessType, format = "Csv", scope, taskName = businessType, querySnapshot = JsonSerializer.Serialize(query), columns };
            var (status, submitted) = await SendAsync(server, HttpMethod.Post, "/api/export-tasks:submit", JsonSerializer.Serialize(request), token);
            Assert.True(status == HttpStatusCode.OK, $"{businessType}: {submitted}");
            var done = await FinishedAsync(server, token, submitted.GetProperty("id").GetString()!);
            Assert.True(done.GetProperty("status").GetString() == "Success", $"{businessType}: {done}");
            var bytes = await DownloadAsync(server, token, done.GetProperty("fileId").GetString()!);
            return (done, Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3));
        }

        // 每个页面的列表操作都能经导出中心导出（以平台超管的身份、快照与列表页的分页请求同形）
        var paged = new { page = new { index = 1, size = 20 }, filters = Array.Empty<object>(), sorts = Array.Empty<object>(), keyword = (string?)null };
        object[] id = [new { key = "id", title = "Id" }];
        foreach (var businessType in _pageListOperations)
        {
            await ExportAsync(businessType, "SearchResult", paged, id);
        }

        await ExportAsync("positions.list", "SearchResult", paged, id, tenant);

        // 一次返回整份的列表（不分页、没有 total）：权限目录按快照里的作用侧，行数即目录的条数
        var catalog = (await SendAsync(server, HttpMethod.Get, "/api/permissions?side=tenant", null, platform)).Body.GetProperty("items").GetArrayLength();
        var (permissions, permissionCsv) = await ExportAsync("permissions.list", "All", new { side = "tenant" }, [new { key = "code", title = "Code" }]);
        Assert.Equal(catalog, permissions.GetProperty("processedCount").GetInt64());
        Assert.Contains("\r\nidentity.users.read\r\n", permissionCsv, StringComparison.Ordinal);

        // 树形列表：菜单整棵树按先序展开，子节点紧跟在上级之后
        var tree = (await SendAsync(server, HttpMethod.Get, "/api/menus", null, platform)).Body.GetProperty("items");
        var root = tree.EnumerateArray().First(static node => node.GetProperty("children").GetArrayLength() > 0);
        var child = root.GetProperty("children")[0];
        var (menus, menuCsv) = await ExportAsync("menus.list", "All", new { }, [new { key = "code", title = "Code" }]);
        Assert.True(menus.GetProperty("processedCount").GetInt64() > tree.GetArrayLength());
        Assert.Contains($"\r\n{root.GetProperty("code").GetString()}\r\n{child.GetProperty("code").GetString()}\r\n", menuCsv, StringComparison.Ordinal);

        // 列按路径取值：深一层用点号、数组用下标，走不到的为空，| 分隔的备选取第一条有文字的
        // 代码登记的作业在调度引擎的第一个轮询周期才写进存储，之前列出来没有触发器：先跑一个周期，再只取有 Cron 触发器的作业
        await server.Services.GetRequiredService<JobSchedulerEngine>().PollOnceAsync(CancellationToken.None);
        var single = new { page = new { index = 1, size = 1 }, filters = new[] { new { field = "kind", @operator = "eq", value = "Cron" } }, sorts = Array.Empty<object>(), keyword = (string?)null };
        var job = (await SendAsync(server, HttpMethod.Post, "/api/jobs:list", JsonSerializer.Serialize(single), platform)).Body.GetProperty("items")[0];
        var kind = job.GetProperty("triggers")[0].GetProperty("kind").GetString();
        var (_, jobCsv) = await ExportAsync("jobs.list", "CurrentPage", single, [new { key = "name", title = "Name" }, new { key = "triggers.0.kind", title = "Kind", valueMap = new Dictionary<string, string> { [kind!] = "触发" } }, new { key = "triggers.9.kind", title = "Missing" }, new { key = "triggers.9.kind|name", title = "Fallback" }]);
        var name = job.GetProperty("name").GetString();
        Assert.Equal($"Name,Kind,Missing,Fallback\r\n{name},触发,,{name}\r\n", jobCsv);
    }
}
