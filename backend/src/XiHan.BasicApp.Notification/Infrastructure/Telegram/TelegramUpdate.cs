// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// Update 的种类
/// </summary>
/// <remarks>
/// Webhook 与长轮询都只订这几种
/// </remarks>
public enum TelegramUpdateKind
{
    /// <summary>
    /// 其他（不处理）
    /// </summary>
    Other = 0,

    /// <summary>
    /// 新消息
    /// </summary>
    Message = 1,

    /// <summary>
    /// 编辑过的消息
    /// </summary>
    EditedMessage = 2,

    /// <summary>
    /// 频道贴文
    /// </summary>
    ChannelPost = 3,

    /// <summary>
    /// 编辑过的频道贴文
    /// </summary>
    EditedChannelPost = 4,

    /// <summary>
    /// 回调（内联键盘按钮）
    /// </summary>
    CallbackQuery = 5,

    /// <summary>
    /// 内联查询
    /// </summary>
    InlineQuery = 6,
}

/// <summary>
/// 一条 Update 里路由要用的字段（从原始 JSON 读，不引 SDK）
/// </summary>
public sealed record TelegramUpdate
{
    /// <summary>
    /// 订阅的种类（<c>allowed_updates</c>）
    /// </summary>
    public static IReadOnlyList<string> AllowedUpdates { get; } = ["message", "edited_message", "channel_post", "edited_channel_post", "callback_query", "inline_query"];

    /// <summary>
    /// Update ID
    /// </summary>
    public long UpdateId { get; init; }

    /// <summary>
    /// 种类
    /// </summary>
    public TelegramUpdateKind Kind { get; init; }

    /// <summary>
    /// 会话 ID（没有为 0）
    /// </summary>
    public long ChatId { get; init; }

    /// <summary>
    /// 会话类型（<c>private</c>、<c>group</c>、<c>supergroup</c>、<c>channel</c>）
    /// </summary>
    public string? ChatType { get; init; }

    /// <summary>
    /// 群、超级群与频道的名称
    /// </summary>
    public string? ChatTitle { get; init; }

    /// <summary>
    /// 发送人 ID（频道贴文为 0）
    /// </summary>
    public long UserId { get; init; }

    /// <summary>
    /// 发送人的名字（频道贴文为空）
    /// </summary>
    public string? UserName { get; init; }

    /// <summary>
    /// 发送人是不是机器人（频道贴文为否）
    /// </summary>
    public bool IsFromBot { get; init; }

    /// <summary>
    /// 发送人的语言（缺省 <c>zh-CN</c>）
    /// </summary>
    public string LanguageCode { get; init; } = "zh-CN";

    /// <summary>
    /// 消息 ID（回调为按钮所在消息的 ID）
    /// </summary>
    public long MessageId { get; init; }

    /// <summary>
    /// 文本（或图片等的说明文字）
    /// </summary>
    public string? Text { get; init; }

    /// <summary>
    /// 消息带的图片（取最大的一张）或文件的 <c>file_id</c>
    /// </summary>
    public string? FileId { get; init; }

    /// <summary>
    /// 文件名（图片没有）
    /// </summary>
    public string? FileName { get; init; }

    /// <summary>
    /// 是否回复了别的消息
    /// </summary>
    public bool IsReply { get; init; }

    /// <summary>
    /// 被回复的消息 ID
    /// </summary>
    public long? ReplyToMessageId { get; init; }

    /// <summary>
    /// 回调 ID
    /// </summary>
    public string? CallbackQueryId { get; init; }

    /// <summary>
    /// 回调数据
    /// </summary>
    public string? CallbackData { get; init; }

    /// <summary>
    /// 内联查询 ID
    /// </summary>
    public string? InlineQueryId { get; init; }

    /// <summary>
    /// 内联查询文本（已去空格）
    /// </summary>
    public string InlineQuery { get; init; } = string.Empty;

    /// <summary>
    /// 有消息（新消息、编辑过的消息与频道贴文）
    /// </summary>
    public bool HasMessage => Kind is TelegramUpdateKind.Message or TelegramUpdateKind.EditedMessage or TelegramUpdateKind.ChannelPost or TelegramUpdateKind.EditedChannelPost;

    /// <summary>
    /// 是群组或频道（白名单管这些）
    /// </summary>
    public bool IsGroupOrChannel => ChatType is "group" or "supergroup" or "channel";

    /// <summary>
    /// 文本以斜杠开头（命令）
    /// </summary>
    public bool IsCommand => HasMessage && Text is { Length: > 1 } text && text[0] == '/';

    /// <summary>
    /// 解析一条 Update
    /// </summary>
    /// <param name="root">原始 JSON</param>
    /// <returns>Update；不是对象，或没有整数的 <c>update_id</c> 即 <see langword="null"/></returns>
    public static TelegramUpdate? Parse(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("update_id", out var idElement) || idElement.ValueKind != JsonValueKind.Number || !idElement.TryGetInt64(out var updateId))
        {
            return null;
        }

        // 新消息、编辑过的消息与两种频道贴文的结构相同，合在一起解析
        foreach (var (name, kind) in new[] { ("message", TelegramUpdateKind.Message), ("edited_message", TelegramUpdateKind.EditedMessage), ("channel_post", TelegramUpdateKind.ChannelPost), ("edited_channel_post", TelegramUpdateKind.EditedChannelPost) })
        {
            if (root.TryGetProperty(name, out var message) && message.ValueKind == JsonValueKind.Object)
            {
                return FromMessage(updateId, kind, message);
            }
        }

        // 按钮回调：会话与消息 ID 取自按钮所在的那条消息，没带那条消息的留 0
        if (root.TryGetProperty("callback_query", out var callback) && callback.ValueKind == JsonValueKind.Object)
        {
            var from = Object(callback, "from");
            var message = Object(callback, "message");
            var chat = message is { } m ? Object(m, "chat") : null;
            return new TelegramUpdate
            {
                UpdateId = updateId,
                Kind = TelegramUpdateKind.CallbackQuery,
                CallbackQueryId = String(callback, "id"),
                CallbackData = String(callback, "data"),
                UserId = from is { } f ? Int64(f, "id") : 0,
                UserName = from is { } named ? NameOf(named) : null,
                LanguageCode = from is { } lf ? String(lf, "language_code") ?? "zh-CN" : "zh-CN",
                ChatId = chat is { } c ? Int64(c, "id") : 0,
                ChatType = chat is { } ct ? String(ct, "type") : null,
                ChatTitle = chat is { } title ? String(title, "title") : null,
                MessageId = message is { } mm ? Int64(mm, "message_id") : 0,
            };
        }

        // 内联查询：在输入框里直接点名机器人，没有会话
        if (root.TryGetProperty("inline_query", out var inline) && inline.ValueKind == JsonValueKind.Object)
        {
            var from = Object(inline, "from");
            return new TelegramUpdate
            {
                UpdateId = updateId,
                Kind = TelegramUpdateKind.InlineQuery,
                InlineQueryId = String(inline, "id"),
                InlineQuery = String(inline, "query")?.Trim() ?? string.Empty,
                UserId = from is { } f ? Int64(f, "id") : 0,
                LanguageCode = from is { } lf ? String(lf, "language_code") ?? "zh-CN" : "zh-CN",
            };
        }

        // 其余种类不处理，但仍交回 Update ID，长轮询要靠它往后推进
        return new TelegramUpdate { UpdateId = updateId, Kind = TelegramUpdateKind.Other };
    }

    /// <summary>
    /// 把一条消息解析成 Update
    /// </summary>
    /// <param name="updateId">Update ID</param>
    /// <param name="kind">种类</param>
    /// <param name="message">消息的 JSON</param>
    /// <returns>Update；缺的成员留 0 或空，没有正文的取图片等的说明文字</returns>
    private static TelegramUpdate FromMessage(long updateId, TelegramUpdateKind kind, JsonElement message)
    {
        var chat = Object(message, "chat");
        var from = Object(message, "from");
        var reply = Object(message, "reply_to_message");
        var file = LargestPhoto(message) ?? Object(message, "document");
        return new TelegramUpdate
        {
            UpdateId = updateId,
            Kind = kind,
            ChatId = chat is { } c ? Int64(c, "id") : 0,
            ChatType = chat is { } ct ? String(ct, "type") : null,
            ChatTitle = chat is { } title ? String(title, "title") : null,
            UserId = from is { } f ? Int64(f, "id") : 0,
            UserName = from is { } person ? NameOf(person) : null,
            IsFromBot = from is { } sender && sender.TryGetProperty("is_bot", out var isBot) && isBot.ValueKind == JsonValueKind.True,
            LanguageCode = from is { } lf ? String(lf, "language_code") ?? "zh-CN" : "zh-CN",
            MessageId = Int64(message, "message_id"),
            Text = String(message, "text") ?? String(message, "caption"),
            FileId = file is { } attached ? String(attached, "file_id") : null,
            FileName = file is { } named ? String(named, "file_name") : null,
            IsReply = reply is not null,
            ReplyToMessageId = reply is { } r ? Int64(r, "message_id") : null,
        };
    }

    /// <summary>
    /// 消息里图片最大的一张
    /// </summary>
    /// <remarks>
    /// 同一张图片的各个尺寸由小到大排列，取最后一个
    /// </remarks>
    /// <param name="message">消息</param>
    /// <returns>没有图片为空</returns>
    private static JsonElement? LargestPhoto(JsonElement message)
        => message.TryGetProperty("photo", out var sizes) && sizes.ValueKind == JsonValueKind.Array && sizes.GetArrayLength() > 0 && sizes[sizes.GetArrayLength() - 1] is { ValueKind: JsonValueKind.Object } largest ? largest : null;

    /// <summary>
    /// 一个用户的名字
    /// </summary>
    /// <param name="user">用户的 JSON</param>
    /// <returns>名与姓连在一起；都没有取用户名，再没有为空</returns>
    private static string? NameOf(JsonElement user)
    {
        var name = $"{String(user, "first_name")} {String(user, "last_name")}".Trim();
        return name.Length > 0 ? name : String(user, "username");
    }

    /// <summary>
    /// 取一个对象成员
    /// </summary>
    /// <param name="parent">上级对象</param>
    /// <param name="name">成员名</param>
    /// <returns>成员；没有或不是对象为空</returns>
    private static JsonElement? Object(JsonElement parent, string name) => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    /// <summary>
    /// 取一个字符串成员
    /// </summary>
    /// <param name="parent">上级对象</param>
    /// <param name="name">成员名</param>
    /// <returns>文本；没有或不是字符串为空</returns>
    private static string? String(JsonElement parent, string name) => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    /// <summary>
    /// 取一个整数成员
    /// </summary>
    /// <param name="parent">上级对象</param>
    /// <param name="name">成员名</param>
    /// <returns>整数；没有这个成员、不是数字或数值超出范围为 0</returns>
    private static long Int64(JsonElement parent, string name) => parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : 0;
}
