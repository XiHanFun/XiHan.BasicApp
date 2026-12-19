// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证排序列的值相同时翻页不重不漏
/// </summary>
/// <remarks>
/// 并列的行按主键倒序：逐页取完再拼起来，与库里按主键倒序的次序一致
/// </remarks>
public sealed class StablePagingTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    private static async Task<JsonElement> SendAsync(BasicAppTestServer server, HttpMethod method, string path, object body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, JsonSerializer.Serialize(body), token));
        Assert.True(response.IsSuccessStatusCode, json.ToString());
        return json;
    }

    // 每页两行，逐页取到空页为止
    private static async Task<List<Guid>> PageThroughAsync(BasicAppTestServer server, string path, string token, object[] sorts, string? keyword = null)
    {
        var ids = new List<Guid>();
        for (var index = 1; ; index++)
        {
            var items = (await SendAsync(server, HttpMethod.Post, path, new { page = new { index, size = 2 }, keyword, sorts }, token)).GetProperty("items");
            if (items.GetArrayLength() == 0)
            {
                return ids;
            }

            ids.AddRange(items.EnumerateArray().Select(static i => i.GetProperty("id").GetGuid()));
        }
    }

    [Fact]
    public async Task EntityList_OrdersTiesByPrimaryKey()
    {
        var (server, _, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        for (var i = 0; i < 5; i++)
        {
            await SendAsync(server, HttpMethod.Post, "/api/users", new { userName = $"twin{i}", displayName = "Twin", password = "Pass@123456" }, tenant);
        }

        using var client = _database.Client();
        var expected = await client.Ado.SqlQueryAsync<Guid>("SELECT id FROM sys_user WHERE display_name = 'Twin' ORDER BY id DESC");
        Assert.Equal(5, expected.Count);

        // 五个人显示名都一样，正序倒序都只能靠主键定先后
        foreach (var descending in new[] { false, true })
        {
            Assert.Equal(expected, await PageThroughAsync(server, "/api/users:list", tenant, [new { field = "displayName", descending }], "twin"));
        }
    }

    [Fact]
    public async Task Inbox_OrdersTiesByPrimaryKey()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var user = await SendAsync(server, HttpMethod.Post, "/api/users", new { userName = "ann", displayName = "Ann", password = "Pass@123456" }, platform);
        for (var i = 0; i < 5; i++)
        {
            var draft = await SendAsync(server, HttpMethod.Post, "/api/notifications", new { title = $"Notice {i}", content = "same time" }, platform);
            await SendAsync(server, HttpMethod.Post, $"/api/notifications/{draft.GetProperty("id").GetString()}:publish", new { }, platform);
        }

        // 登录本身也会记一条提醒，先登录再把发布时间改成同一刻
        var ann = (await AuthFlowTests.LoginAsync(server, "ann", "Pass@123456")).GetProperty("accessToken").GetString()!;
        using var client = _database.Client();
        await client.Ado.ExecuteCommandAsync("UPDATE sys_notification SET published_at = @at", new { at = DateTimeOffset.UtcNow.AddMinutes(-1) });
        var expected = await client.Ado.SqlQueryAsync<Guid>("SELECT id FROM sys_user_notification WHERE user_id = @user ORDER BY id DESC", new { user = user.GetProperty("id").GetGuid() });
        Assert.True(expected.Count >= 5, $"inbox holds {expected.Count} items");

        Assert.Equal(expected, await PageThroughAsync(server, "/api/inbox:list", ann, []));
    }
}
