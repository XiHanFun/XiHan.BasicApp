// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证服务端导入
/// </summary>
/// <remarks>
/// 上传 CSV 或 XLSX 再提交导入：后台以发起人的身份逐格换算、按批调批量导入操作（其余字段如初始密码一并交过去），
/// 换算失败与操作拒收的行连同原因写成与源文件同格式的结果文件，记进导入历史，源文件执行完即删；
/// 文件类型、批量导入操作、时区、其余字段与源文件归属在提交时校验，缺必填列的文件整个任务失败，任务只看得到自己的
/// </remarks>
public sealed class ImportTasksTests : IDisposable
{
    private const string Password = "Import@2026";

    private static readonly int[] _notAnObject = [1];

    private readonly TestDatabase _database = new();
    private readonly string _root = Path.Combine(Path.GetTempPath(), "xihan-import-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        _database.Dispose();
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    /// <summary>
    /// 用户页的导入列（表头用中文，与模板一致）
    /// </summary>
    private static readonly object[] _userColumns =
    [
        new { key = "userName", title = "登录名", required = true },
        new { key = "displayName", title = "显示名", required = true },
        new { key = "email", title = "邮箱" },
        new { key = "gender", title = "性别", options = new[] { new { label = "男", value = "Male" }, new { label = "女", value = "Female" } } },
        new { key = "birthday", title = "生日", type = "Date" },
        new { key = "roleCodes", title = "角色", type = "List" },
    ];

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, json);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> UploadAsync(BasicAppTestServer server, string token, string name, byte[] content)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", name);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/import-tasks/upload") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var (response, body) = await server.SendAsync(request);
        return (response.StatusCode, body);
    }

    /// <summary>
    /// 上海时区那天的零点
    /// </summary>
    /// <remarks>
    /// 偏移照时区库取：1986 到 1991 年夏天中国用过夏令时（+09:00），Linux 的时区库有这段历史，Windows 的没有
    /// </remarks>
    private static DateTimeOffset ShanghaiMidnight(int year, int month, int day)
    {
        var local = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai").GetUtcOffset(local));
    }

    private static object Submission(string fileId, object[]? columns = null, string businessType = "users.import", string timeZone = "Asia/Shanghai", object? parameters = null) => new
    {
        businessType,
        pageCode = "identity.users",
        fileId,
        columns = columns ?? _userColumns,
        timeZone,
        parameters = parameters ?? new { password = Password },
    };

    private static async Task<JsonElement> SubmitAndWaitAsync(BasicAppTestServer server, string token, string name, byte[] content, object[]? columns = null)
    {
        var (uploaded, file) = await UploadAsync(server, token, name, content);
        Assert.True(uploaded == HttpStatusCode.OK, file.ToString());
        var (submitted, task) = await SendAsync(server, HttpMethod.Post, "/api/import-tasks:submit", Submission(file.GetProperty("id").GetString()!, columns), token);
        Assert.True(submitted == HttpStatusCode.OK, task.ToString());
        var id = task.GetProperty("id").GetString()!;
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var (_, current) = await SendAsync(server, HttpMethod.Get, $"/api/import-tasks/{id}", null, token);
            if (current.GetProperty("status").GetString() is "Success" or "Failed")
            {
                return current;
            }

            await Task.Delay(100);
        }

        throw new TimeoutException($"Import task {id} did not finish.");
    }

    /// <summary>
    /// 等文件从文件列表里消失
    /// </summary>
    /// <remarks>
    /// 任务先记为成功、随后才删源文件，看到成功时可能还没删完；一直不消失即失败
    /// </remarks>
    private static async Task WaitFileGoneAsync(BasicAppTestServer server, string token, string originalName)
    {
        for (var attempt = 0; attempt < 150; attempt++)
        {
            var (status, files) = await SendAsync(server, HttpMethod.Post, "/api/files:list", new { page = new { index = 1, size = 50 } }, token);
            Assert.True(status == HttpStatusCode.OK, files.ToString());
            if (files.GetProperty("items").EnumerateArray().All(f => f.GetProperty("originalName").GetString() != originalName))
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail($"File {originalName} was not deleted in time.");
    }

    private static async Task<byte[]> DownloadAsync(BasicAppTestServer server, string token, string fileId)
    {
        var link = (await SendAsync(server, HttpMethod.Get, $"/api/files/{fileId}:presign", null, token)).Body.GetProperty("url").GetString()!;
        return await server.Client.GetByteArrayAsync(link);
    }

    private static async Task<JsonElement> UserAsync(BasicAppTestServer server, string token, string userName)
    {
        var (_, page) = await SendAsync(server, HttpMethod.Post, "/api/users:list", new { page = new { index = 1, size = 20 }, keyword = userName }, token);
        return Assert.Single(page.GetProperty("items").EnumerateArray(), u => u.GetProperty("userName").GetString() == userName);
    }

    private static List<(int Row, string? Field)> RowErrors(JsonElement task)
        => [.. task.GetProperty("rowErrors").EnumerateArray().Select(static e => (e.GetProperty("row").GetInt32(), e.GetProperty("field").GetString()))];

    [Fact]
    public async Task Csv_IsImportedAsTheRequester_AndFailedRowsComeBackWithReasons()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        var (roleCreated, role) = await SendAsync(server, HttpMethod.Post, "/api/roles", new { code = "auditor", name = "Auditor" }, platform);
        Assert.True(roleCreated == HttpStatusCode.Created, role.ToString());

        // 表头之后是模板的说明行（# 开头）与一行空行，都不算数据行
        var csv = "﻿登录名,显示名,邮箱,性别,生日,角色,备注\r\n"
            + "#必填,必填,,男/女,,,\r\n"
            + "imp-ann,Ann,ann@acme.test,女,1990-05-01,auditor,不认得的列不管\r\n"
            + ",,,,,,\r\n"
            + "imp-bob,,bob@acme.test,男,,,\r\n"
            + "imp-cat,Cat,not-an-email,,,,\r\n"
            + "imp-dan,Dan,,外星,,,\r\n"
            + "imp-eve,Eve,,,1990-13-01,,\r\n"
            + "imp-fay,Fay,,,,\"auditor, ghost\",\r\n";
        var task = await SubmitAndWaitAsync(server, platform, "users.csv", Encoding.UTF8.GetBytes(csv));
        Assert.True(task.GetProperty("status").GetString() == "Success", task.ToString());
        Assert.Equal((6, 1, 5, 100), (task.GetProperty("totalCount").GetInt32(), task.GetProperty("successCount").GetInt32(), task.GetProperty("failCount").GetInt32(), task.GetProperty("progress").GetInt32()));

        // 换算失败的（必填、选项、日期）与批量导入操作拒收的（邮箱、角色）都按表头记上
        Assert.Equal([(2, "显示名"), (3, "邮箱"), (4, "性别"), (5, "生日"), (6, "角色")], RowErrors(task).OrderBy(static e => e.Row).ToList());
        Assert.Contains("外星", task.GetProperty("rowErrors").EnumerateArray().Single(static e => e.GetProperty("row").GetInt32() == 4).GetProperty("message").GetString(), StringComparison.Ordinal);

        // 成功的一行：生日按导入时区那天零点，初始密码随其余字段交过去，能登录
        var ann = await UserAsync(server, platform, "imp-ann");
        Assert.Equal(ShanghaiMidnight(1990, 5, 1), ann.GetProperty("birthday").GetDateTimeOffset());
        Assert.Equal("Ann", ann.GetProperty("displayName").GetString());
        await AuthFlowTests.LoginAsync(server, "imp-ann", Password);

        // 结果文件：CSV，只有失败行，原文照旧、末尾一列是原因
        var result = Encoding.UTF8.GetString(await DownloadAsync(server, platform, task.GetProperty("resultFileId").GetString()!));
        Assert.EndsWith(".csv", task.GetProperty("resultFileName").GetString(), StringComparison.Ordinal);
        var lines = result.TrimStart('﻿').Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(6, lines.Length);
        Assert.StartsWith("登录名,显示名,邮箱,性别,生日,角色,", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("imp-dan,Dan,,外星,,,", lines[3], StringComparison.Ordinal);
        Assert.DoesNotContain(lines, static l => l.StartsWith("imp-ann", StringComparison.Ordinal));

        // 进了导入历史；源文件执行完即删
        var (_, recent) = await SendAsync(server, HttpMethod.Get, "/api/import-histories:recent?pageCode=identity.users", null, platform);
        var history = Assert.Single(recent.GetProperty("items").EnumerateArray());
        Assert.Equal(("users.csv", 6, 1, 5, "users"), (history.GetProperty("fileName").GetString(), history.GetProperty("totalCount").GetInt32(), history.GetProperty("successCount").GetInt32(), history.GetProperty("failCount").GetInt32(), history.GetProperty("resourceCode").GetString()));
        await WaitFileGoneAsync(server, platform, "users.csv");
    }

    [Fact]
    public async Task Xlsx_ReadsSharedStringsAndDateCells_AndTheResultFileIsXlsxToo()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        var task = await SubmitAndWaitAsync(server, platform, "users.xlsx", Workbook());
        Assert.True(task.GetProperty("status").GetString() == "Success", task.ToString());
        Assert.Equal((2, 1, 1), (task.GetProperty("totalCount").GetInt32(), task.GetProperty("successCount").GetInt32(), task.GetProperty("failCount").GetInt32()));
        Assert.Equal([(2, "显示名")], RowErrors(task));

        var xl = await UserAsync(server, platform, "imp-xl");
        Assert.Equal(("XL", ShanghaiMidnight(1990, 5, 1)), (xl.GetProperty("displayName").GetString(), xl.GetProperty("birthday").GetDateTimeOffset()));

        Assert.EndsWith(".xlsx", task.GetProperty("resultFileName").GetString(), StringComparison.Ordinal);
        var result = await DownloadAsync(server, platform, task.GetProperty("resultFileId").GetString()!);
        using var zip = new ZipArchive(new MemoryStream(result), ZipArchiveMode.Read);
        using var sheet = new StreamReader(zip.GetEntry("xl/worksheets/sheet1.xml")!.Open());
        var xml = await sheet.ReadToEndAsync();
        Assert.Contains("imp-xl2", xml, StringComparison.Ordinal);
        Assert.DoesNotContain(">imp-xl<", xml, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Submissions_AreValidated_AndTasksAndSourcesBelongToTheirOwner()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder => builder.Configuration.AddInMemoryCollection([new("BasicApp:Files:LocalRootPath", _root)]));
        await using var running = server;
        var (wrongType, wrongTypeBody) = await UploadAsync(server, platform, "users.txt", "a,b"u8.ToArray());
        Assert.Equal((HttpStatusCode.BadRequest, "FILES_VALIDATION_020"), (wrongType, wrongTypeBody.GetProperty("code").GetString()));

        var (_, file) = await UploadAsync(server, platform, "users.csv", "登录名,显示名\r\nimp-x,X\r\n"u8.ToArray());
        var fileId = file.GetProperty("id").GetString()!;
        async Task<string?> RejectedAsync(object submission, string token)
        {
            var (status, body) = await SendAsync(server, HttpMethod.Post, "/api/import-tasks:submit", submission, token);
            Assert.NotEqual(HttpStatusCode.OK, status);
            return body.GetProperty("code").GetString();
        }

        Assert.Equal("FILES_VALIDATION_016", await RejectedAsync(Submission(fileId, businessType: "users.list"), platform));
        Assert.Equal("FILES_VALIDATION_018", await RejectedAsync(Submission(fileId, timeZone: "Mars/Olympus"), platform));
        Assert.Equal("FILES_VALIDATION_019", await RejectedAsync(Submission(fileId, parameters: _notAnObject), platform));
        Assert.Equal("FILES_VALIDATION_017", await RejectedAsync(Submission(fileId, columns: [new { key = "userName", title = "A" }, new { key = "userName", title = "B" }]), platform));
        // 别人（另一侧）传的源文件用不了
        Assert.Equal("FILES_NOTFOUND_001", await RejectedAsync(Submission(fileId), tenant));

        // 缺必填列：整个任务失败，原因里点出缺的列
        var missing = await SubmitAndWaitAsync(server, platform, "names.csv", "显示名\r\nX\r\n"u8.ToArray());
        Assert.Equal("Failed", missing.GetProperty("status").GetString());
        Assert.Contains("登录名", missing.GetProperty("errorMessage").GetString(), StringComparison.Ordinal);
        var (_, other) = await SendAsync(server, HttpMethod.Get, $"/api/import-tasks/{missing.GetProperty("id").GetString()}", null, tenant);
        Assert.Equal("FILES_NOTFOUND_007", other.GetProperty("code").GetString());
    }

    /// <summary>
    /// 手搭一个 XLSX：共享字符串、行内字符串、日期格式（内建 14）的序数、跳过的空单元格
    /// </summary>
    private static byte[] Workbook()
    {
        var parts = new Dictionary<string, string>
        {
            ["[Content_Types].xml"] = """<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/data.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>""",
            ["_rels/.rels"] = """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>""",
            ["xl/workbook.xml"] = """<?xml version="1.0" encoding="UTF-8"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="用户" sheetId="1" r:id="rId7"/></sheets></workbook>""",
            ["xl/_rels/workbook.xml.rels"] = """<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId7" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/data.xml"/></Relationships>""",
            ["xl/styles.xml"] = """<?xml version="1.0" encoding="UTF-8"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><cellXfs count="2"><xf numFmtId="0"/><xf numFmtId="14" applyNumberFormat="1"/></cellXfs></styleSheet>""",
            ["xl/sharedStrings.xml"] = """<?xml version="1.0" encoding="UTF-8"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="4" uniqueCount="4"><si><t>登录名</t></si><si><r><t>显示</t></r><r><t>名</t></r></si><si><t>生日</t></si><si><t>imp-xl</t><rPh sb="0" eb="1"><t>ignored</t></rPh></si></sst>""",
            ["xl/worksheets/data.xml"] = """<?xml version="1.0" encoding="UTF-8"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData><row r="1"><c r="A1" t="s"><v>0</v></c><c r="B1" t="s"><v>1</v></c><c r="C1" t="s"><v>2</v></c></row><row r="2"><c r="A2" t="s"><v>3</v></c><c r="B2" t="inlineStr"><is><t>XL</t></is></c><c r="C2" s="1"><v>32994</v></c></row><row r="4"><c r="A4" t="inlineStr"><is><t>imp-xl2</t></is></c><c r="C4" s="1"><v>32995</v></c></row></sheetData></worksheet>""",
        };
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in parts)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
        }

        return buffer.ToArray();
    }
}
