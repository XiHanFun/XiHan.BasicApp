// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证演示聊天种子
/// </summary>
/// <remarks>
/// 用演示账号经 HTTP 看会话列表、成员、历史、置顶、附件、已读位置、聊天审计与通话记录：各类会话、消息与通话状态都有，
/// 未读数与已读位置对得上剧本，时间都在最近两周；平台一侧同样有；种子再跑一遍不重复
/// </remarks>
public sealed class DemoChatSeedTests : IDisposable
{
    private const string Password = "Demo@123456";

    private const string ReleaseGroup = "6.0 正式版发布攻坚";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task DemoTenant_HasEveryKindOfConversation_WithUnreadPinnedMutedAndRoles()
    {
        await using var server = await StartAsync();
        var admin = await LoginAsync(server, "admin");
        var manager = await LoginAsync(server, "manager");
        var lead = await LoginAsync(server, "lead");
        var hr = await LoginAsync(server, "hr");

        // 总经理：单聊与群聊，置顶两个、隐藏一个，未读集中在今天
        var mine = await MineAsync(server, admin);
        Assert.Equal(["Group", "Single"], mine.Select(static c => c.GetProperty("conversationType").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal([ReleaseGroup, "manager"], mine.Where(static c => c.GetProperty("isPinned").GetBoolean()).Select(Name).Order(StringComparer.Ordinal));
        Assert.True(Find(mine, "duwei").GetProperty("isHidden").GetBoolean());
        Assert.Equal((2, 2, 3, 2), (Unread(mine, "manager"), Unread(mine, "songtao"), Unread(mine, ReleaseGroup), Unread(mine, "公司全员群")));
        Assert.Equal(0, Unread(mine, "denghui"));
        var release = Find(mine, ReleaseGroup);
        Assert.Equal(("Member", 13), (release.GetProperty("memberRole").GetString(), release.GetProperty("memberCount").GetInt32()));
        Assert.StartsWith("发布窗口", release.GetProperty("announcement").GetString(), StringComparison.Ordinal);
        Assert.Equal(JsonValueKind.String, release.GetProperty("description").ValueKind);
        Assert.Equal("发布说明初稿放在文档中心了，大家帮忙看看有没有漏的。", release.GetProperty("lastMessagePreview").GetString());
        Assert.Equal(("Owner", 31), (Find(mine, "公司全员群").GetProperty("memberRole").GetString(), Find(mine, "公司全员群").GetProperty("memberCount").GetInt32()));

        // 研发经理：群主、部门群置顶，部门群的成员取部门归属（含兼任）
        mine = await MineAsync(server, manager);
        Assert.Equal("Owner", Find(mine, ReleaseGroup).GetProperty("memberRole").GetString());
        var rd = Find(mine, "研发中心");
        Assert.Equal(("Department", true, 2, 3), (rd.GetProperty("conversationType").GetString(), rd.GetProperty("isPinned").GetBoolean(), rd.GetProperty("unreadCount").GetInt32(), rd.GetProperty("memberCount").GetInt32()));
        Assert.True(Find(mine, "lead").GetProperty("isPinned").GetBoolean());
        Assert.Equal((2, 3), (Unread(mine, ReleaseGroup), Unread(mine, "公司全员群")));
        var (_, rdMembers) = await CallAsync(server, HttpMethod.Get, $"/api/chat-conversations:members?conversationId={Id(rd)}", null, manager);
        Assert.Equal(["huangli", "lead", "manager"], rdMembers.GetProperty("items").EnumerateArray().Select(static m => m.GetProperty("userName").GetString()).Order(StringComparer.Ordinal));
        // 部门群的群主就是部门负责人，其余都是普通成员
        Assert.All(rdMembers.GetProperty("items").EnumerateArray(), static m => Assert.Equal(m.GetProperty("userName").GetString() == "manager" ? "Owner" : "Member", m.GetProperty("memberRole").GetString()));

        // 主管：群管理员，全员群免打扰但照样有未读
        mine = await MineAsync(server, lead);
        Assert.Equal(("Admin", true), (Find(mine, ReleaseGroup).GetProperty("memberRole").GetString(), Find(mine, ReleaseGroup).GetProperty("isPinned").GetBoolean()));
        Assert.Equal((true, 5), (Find(mine, "公司全员群").GetProperty("isMuted").GetBoolean(), Unread(mine, "公司全员群")));
        Assert.Equal((2, 1), (Unread(mine, "manager"), Unread(mine, "sunhao")));
        Assert.Contains(mine, static c => c.GetProperty("conversationType").GetString() == "Department");

        // 人事：兴趣群免打扰、全员群管理员、部门群置顶，解散了的群不在列表里
        mine = await MineAsync(server, hr);
        Assert.DoesNotContain(mine, static c => Name(c) == "年会筹备小组");
        var club = Find(mine, "羽毛球俱乐部");
        Assert.Equal((true, 4, "Member"), (club.GetProperty("isMuted").GetBoolean(), club.GetProperty("unreadCount").GetInt32(), club.GetProperty("memberRole").GetString()));
        Assert.Equal((true, 1), (Find(mine, "人力资源部").GetProperty("isPinned").GetBoolean(), Unread(mine, "人力资源部")));
        Assert.Equal("Admin", Find(mine, "公司全员群").GetProperty("memberRole").GetString());
        Assert.Equal((1, 2), (Unread(mine, "admin"), Unread(mine, "caixin")));

        // 兴趣群：退群的不在成员里，发广告的被禁言
        var (_, clubMembers) = await CallAsync(server, HttpMethod.Get, $"/api/chat-conversations:members?conversationId={Id(club)}", null, hr);
        var members = clubMembers.GetProperty("items").EnumerateArray().ToList();
        Assert.DoesNotContain(members, static m => m.GetProperty("userName").GetString() == "zhengkai");
        Assert.True(members.Single(static m => m.GetProperty("userName").GetString() == "hanbing").GetProperty("isSilenced").GetBoolean());
        Assert.Equal(("Owner", "Admin"), (RoleOf(members, "hejun"), RoleOf(members, "tangmin")));
        Assert.Equal(10, club.GetProperty("memberCount").GetInt32());
    }

    [Fact]
    public async Task DemoMessages_CoverTypesRepliesMentionsReactionsAndAttachments_InTimeOrder()
    {
        await using var server = await StartAsync();
        var manager = await LoginAsync(server, "manager");
        var admin = await LoginAsync(server, "admin");
        var mine = await MineAsync(server, manager);
        var release = Id(Find(mine, ReleaseGroup));
        var history = await HistoryAsync(server, release, manager);

        // 序号从 1 连续递增，时间递增且都在最近两周
        Assert.Equal(Enumerable.Range(1, history.Count).Select(static i => (long)i), history.Select(static m => m.GetProperty("seq").GetInt64()));
        var times = history.Select(static m => m.GetProperty("createdAt").GetDateTimeOffset()).ToList();
        Assert.True(times.Zip(times.Skip(1)).All(static p => p.First < p.Second));
        Assert.True(times[0] > DateTimeOffset.UtcNow.AddDays(-15) && times[^1] < DateTimeOffset.UtcNow);

        Assert.Equal(["Call", "File", "Image", "Record", "System", "Text"], history.Select(static m => m.GetProperty("messageType").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal("manager 创建了群聊", history[0].GetProperty("content").GetString());
        Assert.Contains(history, static m => m.GetProperty("content").GetString() == "manager 邀请 yuhang、wuting 加入群聊");
        var recalled = Assert.Single(history, static m => m.GetProperty("isRecalled").GetBoolean());
        Assert.Equal(JsonValueKind.Null, recalled.GetProperty("content").ValueKind);
        Assert.Contains(history, static m => m.GetProperty("editedAt").ValueKind == JsonValueKind.String);
        Assert.Contains(history, static m => m.GetProperty("mentionAll").GetBoolean());
        Assert.Contains(history, static m => m.GetProperty("mentionedUserIds").GetArrayLength() == 1);
        Assert.Equal(2, history.Count(static m => m.GetProperty("replyToMessageId").ValueKind == JsonValueKind.String));
        Assert.Contains(history, static m => m.GetProperty("replyPreview").GetString() == "liuyang: [图片]");
        Assert.Equal(7, history.Sum(static m => m.GetProperty("reactions").GetArrayLength()));
        var (_, pinned) = await CallAsync(server, HttpMethod.Get, $"/api/chat-messages:pinned?conversationId={release}", null, manager);
        Assert.Equal(2, pinned.GetProperty("items").GetArrayLength());

        // 群公告以发布人的身份进消息流
        var announcement = history.Single(static m => m.GetProperty("messageType").GetString() == "System" && m.GetProperty("senderUserName").GetString() == "manager");
        Assert.StartsWith("发布窗口", announcement.GetProperty("content").GetString(), StringComparison.Ordinal);

        // 附件真实上传过：会话成员能换到下载地址
        var image = history.First(static m => m.GetProperty("messageType").GetString() == "Image");
        var fileId = Assert.Single(image.GetProperty("attachments").EnumerateArray()).GetProperty("fileId").GetString();
        var (signed, url) = await CallAsync(server, HttpMethod.Get, $"/api/chat-messages:presign?conversationId={release}&fileId={fileId}", null, admin);
        Assert.True(signed == HttpStatusCode.OK, url.ToString());
        Assert.Equal(JsonValueKind.String, url.GetProperty("url").ValueKind);

        // 合并转发：单聊里的两条，带两个人的名字
        var record = JsonElement.Parse(history.Single(static m => m.GetProperty("messageType").GetString() == "Record").GetProperty("content").GetString()!);
        Assert.Equal(("Single", 2), (record.GetProperty("sourceType").GetString(), record.GetProperty("items").GetArrayLength()));
        Assert.Equal(["lead", "manager"], record.GetProperty("participants").EnumerateArray().Select(static p => p.GetString()));

        // 通话记录：接通的带时长，没接到的列出来
        var calls = history.Where(static m => m.GetProperty("messageType").GetString() == "Call").Select(static m => JsonElement.Parse(m.GetProperty("content").GetString()!)).ToList();
        Assert.Equal(["Screen", "Video"], calls.Select(static c => c.GetProperty("media").GetString()).Order(StringComparer.Ordinal));
        Assert.All(calls, static c => Assert.True(c.GetProperty("durationSeconds").GetInt32() > 0 && c.GetProperty("missedUserIds").GetArrayLength() == 1));

        // 已读位置：管理员还差三条没读
        var (_, positions) = await CallAsync(server, HttpMethod.Get, $"/api/chat-conversations:read-positions?conversationId={release}", null, manager);
        var lastSeq = history[^1].GetProperty("seq").GetInt64();
        var adminId = history.SelectMany(static m => m.GetProperty("reactions").EnumerateArray()).First(static r => r.GetProperty("userName").GetString() == "admin").GetProperty("userId").GetString();
        Assert.Equal(lastSeq - 3, positions.GetProperty("items").EnumerateArray().Single(p => p.GetProperty("userId").GetString() == adminId).GetProperty("lastReadSeq").GetInt64());

        // 单聊：语音、撤回、代码片段、通话的各种结果
        var pair = await HistoryAsync(server, Id(Find(mine, "lead")), manager);
        var voice = Assert.Single(pair, static m => m.GetProperty("messageType").GetString() == "Voice");
        Assert.Equal(4, Assert.Single(voice.GetProperty("attachments").EnumerateArray()).GetProperty("durationSeconds").GetInt32());
        Assert.Single(pair, static m => m.GetProperty("isRecalled").GetBoolean());
        Assert.Contains(pair, static m => m.GetProperty("content").GetString()?.Contains("```sql", StringComparison.Ordinal) == true && m.GetProperty("isPinned").GetBoolean());
        Assert.Equal(["Completed", "Missed", "Rejected"], pair.Where(static m => m.GetProperty("messageType").GetString() == "Call").Select(static m => JsonElement.Parse(m.GetProperty("content").GetString()!).GetProperty("reason").GetString()).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ChatAudit_SeesDemoMessagesCallsAndTheDissolvedGroup_OnBothSides_AndReseedingAddsNothing()
    {
        await using var server = await StartAsync();
        // 审计员角色要求先开双因素，这里用租户管理员看审计
        var auditor = await LoginAsync(server, "admin");

        // 消息：含撤回的一起看，解散了的群也在
        var messages = await AuditMessagesAsync(server, auditor, ("includeRecalled", "true"));
        Assert.True(messages.Count > 240, $"{messages.Count} messages");
        Assert.Equal(["Department", "Group", "Single"], messages.Select(static m => m.GetProperty("conversationType").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["Call", "File", "Image", "Record", "System", "Text", "Voice"], messages.Select(static m => m.GetProperty("messageType").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(2, (await AuditMessagesAsync(server, auditor, ("isRecalled", "true"))).Count);
        Assert.Contains(messages, static m => m.GetProperty("fileName").GetString() == "发布检查清单.md");
        var dissolved = messages.First(static m => m.GetProperty("conversationName").GetString() == "年会筹备小组");
        Assert.Equal("yangqing 解散了群聊", messages.Where(m => m.GetProperty("conversationId").GetString() == dissolved.GetProperty("conversationId").GetString()).MaxBy(static m => m.GetProperty("createdAt").GetDateTimeOffset()).GetProperty("content").GetString());
        var (_, dissolvedMembers) = await CallAsync(server, HttpMethod.Get, $"/api/chat-audit:members?conversationId={dissolved.GetProperty("conversationId").GetString()}", null, auditor);
        Assert.Equal(JsonValueKind.String, dissolvedMembers.GetProperty("conversation").GetProperty("dissolvedAt").ValueKind);
        Assert.Equal(6, dissolvedMembers.GetProperty("items").GetArrayLength());
        Assert.Contains(messages, static m => m.GetProperty("content").GetString() == "songtao 已将群主转让给 tangmin");
        Assert.Contains(messages, static m => m.GetProperty("content").GetString() == "zhengkai 退出群聊");
        Assert.Contains(messages, static m => m.GetProperty("content").GetString() == "hr 将 linxue 移出群聊");

        // 通话：语音、视频、屏幕共享，五种结束原因，参与者的接通、拒接与未接
        var calls = await AuditCallsAsync(server, auditor);
        Assert.Equal(14, calls.Count);
        Assert.All(calls, static c => Assert.Equal("Ended", c.GetProperty("status").GetString()));
        Assert.Equal(["Screen", "Video", "Voice"], calls.Select(static c => c.GetProperty("media").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["Cancelled", "Completed", "Interrupted", "Missed", "Rejected"], calls.Select(static c => c.GetProperty("endReason").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.Equal(["Left", "Missed", "Rejected"], calls.SelectMany(static c => c.GetProperty("participants").EnumerateArray()).Select(static p => p.GetProperty("status").GetString()).Distinct().Order(StringComparer.Ordinal));
        Assert.All(calls.Where(static c => c.GetProperty("endReason").GetString() is "Completed" or "Interrupted"), static c => Assert.True(c.GetProperty("durationSeconds").GetInt32() > 0));
        Assert.Contains(calls, static c => c.GetProperty("conversationType").GetString() == "Department" && c.GetProperty("participants").GetArrayLength() == 4);

        // 平台一侧：超级管理员的单聊与值班群
        var superadmin = (await AuthFlowTests.LoginAsync(server, "superadmin", "SuperAdmin@123")).GetProperty("accessToken").GetString()!;
        var platform = await MineAsync(server, superadmin);
        Assert.Equal((1, 2), (Unread(platform, "platform.ops"), Unread(platform, "平台值班群")));
        Assert.Equal(4, Find(platform, "平台值班群").GetProperty("memberCount").GetInt32());
        var platformCalls = await AuditCallsAsync(server, superadmin);
        Assert.Equal(["Completed", "Rejected"], platformCalls.Select(static c => c.GetProperty("endReason").GetString()).Distinct().Order(StringComparer.Ordinal));
        var platformMessages = await AuditMessagesAsync(server, superadmin, ("includeRecalled", "true"));
        Assert.Contains(platformMessages, static m => m.GetProperty("content").GetString() == "superadmin 将 platform.dev 移出群聊");

        // 再跑一遍种子：一条不多
        await server.RunSeedersAsync();
        Assert.Equal(messages.Count, (await AuditMessagesAsync(server, auditor, ("includeRecalled", "true"))).Count);
        Assert.Equal(calls.Count, (await AuditCallsAsync(server, auditor)).Count);
        Assert.Equal(platformMessages.Count, (await AuditMessagesAsync(server, superadmin, ("includeRecalled", "true"))).Count);
        Assert.Equal(platform.Count, (await MineAsync(server, superadmin)).Count);
    }

    private async Task<BasicAppTestServer> StartAsync()
    {
        var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new("BasicApp:Seed:EnableDemoData", "true")]);
        await server.RunSeedersAsync();
        return server;
    }

    private static async Task<string> LoginAsync(BasicAppTestServer server, string userName)
        => (await AuthFlowTests.LoginAsync(server, userName, Password, "demo")).GetProperty("accessToken").GetString()!;

    private static async Task<(HttpStatusCode Status, JsonElement Body)> CallAsync(BasicAppTestServer server, HttpMethod method, string path, object? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body is null ? null : JsonSerializer.Serialize(body), token));
        return (response.StatusCode, json);
    }

    private static async Task<List<JsonElement>> MineAsync(BasicAppTestServer server, string token)
    {
        var (status, body) = await CallAsync(server, HttpMethod.Get, "/api/chat-conversations:mine", null, token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static async Task<List<JsonElement>> HistoryAsync(BasicAppTestServer server, string conversationId, string token)
    {
        var (status, body) = await CallAsync(server, HttpMethod.Get, $"/api/chat-messages:history?conversationId={conversationId}&take=100", null, token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        Assert.False(body.GetProperty("hasMore").GetBoolean());
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static async Task<List<JsonElement>> AuditMessagesAsync(BasicAppTestServer server, string token, params (string Field, string Value)[] filters)
    {
        var request = new { page = new { index = 1, size = 500 }, filters = filters.Select(static f => new { field = f.Field, @operator = "eq", value = f.Value }) };
        var (status, body) = await CallAsync(server, HttpMethod.Post, "/api/chat-audit:list", request, token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static async Task<List<JsonElement>> AuditCallsAsync(BasicAppTestServer server, string token)
    {
        var (status, body) = await CallAsync(server, HttpMethod.Post, "/api/chat-audit:list-calls", new { page = new { index = 1, size = 100 } }, token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
        return [.. body.GetProperty("items").EnumerateArray()];
    }

    private static string? Name(JsonElement conversation) => conversation.GetProperty("displayName").GetString();

    private static string Id(JsonElement conversation) => conversation.GetProperty("conversationId").GetString()!;

    private static JsonElement Find(List<JsonElement> conversations, string name) => conversations.Single(c => Name(c) == name);

    private static int Unread(List<JsonElement> conversations, string name) => Find(conversations, name).GetProperty("unreadCount").GetInt32();

    private static string? RoleOf(List<JsonElement> members, string userName)
        => members.Single(m => m.GetProperty("userName").GetString() == userName).GetProperty("memberRole").GetString();
}
