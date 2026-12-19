// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using XiHan.BasicApp.Chat.Domain.Entities;
using XiHan.BasicApp.Chat.Operations.ChatMessages;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Chat.Domain.Services;

/// <summary>
/// 发起调用的用户与所在的一侧
/// </summary>
/// <param name="UserId">用户</param>
/// <param name="Side">侧（租户 ID，平台为 <c>platform</c>）</param>
public sealed record ChatCaller(Guid UserId, string Side)
{
    /// <summary>
    /// 取调用方
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <returns>调用方，主体 ID 不是用户 ID 为失败</returns>
    public static Result<ChatCaller> Of(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var principal = context.GetSecurity().Principal;
        // 聊天只认用户：主体 ID 解析不成用户 ID 的没法聊天
        return Guid.TryParse(principal.Id, out var userId)
            ? new ChatCaller(userId, SideRows.SideOf(context))
            : Error.NotFound(ChatErrors.UserNotFound, ChatMessages.UserNotFound, MessageArguments.Of(("id", principal.Id)));
    }
}

/// <summary>
/// 部门群对齐到部门的结果
/// </summary>
/// <param name="Conversation">对齐之后的会话</param>
/// <param name="Changed">这次改了名称、群主或成员角色为真</param>
public sealed record DepartmentAlignment(SysChatConversation Conversation, bool Changed);

/// <summary>
/// 聊天的规则常量
/// </summary>
public static class ChatRules
{
    /// <summary>
    /// 撤回时限（分钟）
    /// </summary>
    public const int RecallWindowMinutes = 2;

    /// <summary>
    /// 编辑时限（分钟）
    /// </summary>
    public const int EditWindowMinutes = 5;

    /// <summary>
    /// 文本正文的长度上限
    /// </summary>
    public const int MaxContentLength = 4000;

    /// <summary>
    /// 助手回复的长度上限
    /// </summary>
    /// <remarks>
    /// 超长截断
    /// </remarks>
    public const int MaxAssistantContentLength = 20000;

    /// <summary>
    /// 会话预览的长度上限
    /// </summary>
    public const int MaxPreviewLength = 200;

    /// <summary>
    /// 回复快照的长度上限
    /// </summary>
    public const int MaxReplyPreviewLength = 300;

    /// <summary>
    /// 每会话置顶消息的上限
    /// </summary>
    public const int MaxPinnedMessages = 10;

    /// <summary>
    /// 一条消息提及人数的上限
    /// </summary>
    public const int MaxMentionCount = 20;

    /// <summary>
    /// 一次转发消息条数的上限
    /// </summary>
    public const int MaxForwardMessages = 50;

    /// <summary>
    /// 一条聊天记录正文（JSON）的长度上限
    /// </summary>
    /// <remarks>
    /// 套了几层聊天记录、每条又很长时会超：超了拒绝，不截断
    /// </remarks>
    public const int MaxRecordLength = 500000;

    /// <summary>
    /// 语音时长的上限（秒）
    /// </summary>
    public const int MaxVoiceSeconds = 60;

    /// <summary>
    /// 系统提示里直接列出的名字上限
    /// </summary>
    public const int MaxNamesInSystemMessage = 3;

    /// <summary>
    /// 聊天附件在文件里的来源
    /// </summary>
    public const string AttachmentSource = "chat";

    /// <summary>
    /// 助手会话的唯一键：一个用户对一个助手只有一个会话
    /// </summary>
    /// <param name="assistantId">助手</param>
    /// <param name="userId">用户</param>
    /// <returns>唯一键</returns>
    public static string AssistantPairKeyOf(Guid assistantId, Guid userId) => $"ai:{assistantId:N}:{userId:N}";

    /// <summary>
    /// 单聊的唯一键（两个用户 ID 小者在前）
    /// </summary>
    /// <param name="userId">一方</param>
    /// <param name="peerUserId">另一方</param>
    /// <returns>唯一键，谁发起都一样</returns>
    public static string PairKeyOf(Guid userId, Guid peerUserId)
    {
        var (first, second) = string.CompareOrdinal(userId.ToString("N"), peerUserId.ToString("N")) <= 0 ? (userId, peerUserId) : (peerUserId, userId);
        return $"{first:N}_{second:N}";
    }

    /// <summary>
    /// 截断到上限
    /// </summary>
    /// <param name="value">原文</param>
    /// <param name="maxLength">长度上限</param>
    /// <returns>不超过上限的文本</returns>
    public static string Truncate(string value, int maxLength) => value.Length <= maxLength ? value : value[..maxLength];

    /// <summary>
    /// 可选文本：空白为空，超长截断
    /// </summary>
    /// <param name="value">原文，可能为空</param>
    /// <param name="maxLength">长度上限</param>
    /// <returns>去掉首尾空白的文本，空白为空</returns>
    public static string? Optional(string? value, int maxLength) => string.IsNullOrWhiteSpace(value) ? null : Truncate(value.Trim(), maxLength);
}

/// <summary>
/// 写进库里的系统提示与会话预览文案（作用域）
/// </summary>
/// <remarks>
/// 按发起调用的区域取消息目录里的文案；键都在 10 种区域里，取不到是缺陷，直接抛出
/// </remarks>
/// <param name="localizer">消息本地化</param>
public sealed class ChatTexts(IMessageLocalizer localizer)
{
    /// <summary>
    /// 取一条文案
    /// </summary>
    /// <param name="context">调用上下文，按它的区域取文案</param>
    /// <param name="key">消息键</param>
    /// <param name="arguments">填进文案的参数</param>
    /// <returns>渲染好的文案</returns>
    public string Render(InvocationContext context, string key, params (string Name, object? Value)[] arguments)
    {
        ArgumentNullException.ThrowIfNull(context);
        var locale = localizer.Options.Resolve(context);
        var values = arguments.ToDictionary(static a => a.Name, static a => a.Value, StringComparer.Ordinal);
        return localizer.Resolve(key, locale, values).TryGetValue(out var text)
            ? text.Text
            : throw new InvalidOperationException($"Chat text '{key}' is missing for locale '{locale}'.");
    }

    /// <summary>
    /// 系统提示里的一串名字（超过三个折叠为「等 N 人」）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="names">名字，查不到的为空</param>
    /// <returns>连成一串的名字，一个都没有时只说人数</returns>
    public string Names(InvocationContext context, IReadOnlyList<string?> names)
    {
        var valid = names.Where(static n => !string.IsNullOrWhiteSpace(n)).Select(static n => n!).ToList();
        // 一个名字都查不到，只报人数
        if (valid.Count == 0)
        {
            return Render(context, ChatMessages.SystemNamesCount, ("count", names.Count));
        }

        var separator = Render(context, ChatMessages.SystemNamesSeparator);
        // 没超过上限的全部列出，超过的只列前几个、再写总人数
        return valid.Count <= ChatRules.MaxNamesInSystemMessage
            ? string.Join(separator, valid)
            : Render(context, ChatMessages.SystemNamesMore, ("names", string.Join(separator, valid.Take(ChatRules.MaxNamesInSystemMessage))), ("count", valid.Count));
    }

    /// <summary>
    /// 会话里最后一条消息的预览
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="type">消息类型</param>
    /// <param name="content">正文，通话记录是 JSON</param>
    /// <param name="attachments">附件</param>
    /// <returns>预览，超长截断</returns>
    public string Preview(InvocationContext context, ChatMessageType type, string? content, IReadOnlyList<ChatMessageAttachment> attachments)
    {
        // 图片、语音、文件、通话与聊天记录出固定文案；文本、助手回复与系统提示直接取正文
        var preview = type switch
        {
            ChatMessageType.Image => attachments.Count > 1 ? Render(context, ChatMessages.PreviewImages, ("count", attachments.Count)) : Render(context, ChatMessages.PreviewImage),
            ChatMessageType.Voice => Render(context, ChatMessages.PreviewVoice, ("seconds", attachments.Count > 0 ? attachments[0].DurationSeconds ?? 0 : 0)),
            ChatMessageType.File => attachments.Count > 1 ? Render(context, ChatMessages.PreviewFiles, ("count", attachments.Count)) : Render(context, ChatMessages.PreviewFile, ("name", attachments.Count > 0 ? attachments[0].FileName : string.Empty)),
            ChatMessageType.Call => CallPreview(context, MediaOf(content)),
            ChatMessageType.Record => Render(context, ChatMessages.PreviewRecord),
            _ => content ?? string.Empty,
        };
        return ChatRules.Truncate(preview.Trim(), ChatRules.MaxPreviewLength);
    }

    /// <summary>
    /// 通话记录的预览
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="media">媒体</param>
    /// <returns>预览文案</returns>
    public string CallPreview(InvocationContext context, ChatCallMedia media)
        => Render(context, media switch
        {
            ChatCallMedia.Video => ChatMessages.PreviewVideoCall,
            ChatCallMedia.Screen => ChatMessages.PreviewScreenShare,
            _ => ChatMessages.PreviewVoiceCall,
        });

    /// <summary>
    /// 通话记录消息记的媒体
    /// </summary>
    /// <remarks>
    /// 通话记录只由服务端写，正文读不出记录是缺陷，直接抛出
    /// </remarks>
    /// <param name="content">通话记录的 JSON</param>
    /// <returns>媒体</returns>
    private static ChatCallMedia MediaOf(string? content)
        => (string.IsNullOrEmpty(content) ? null : JsonSerializer.Deserialize(content, ChatJsonContext.Default.ChatCallRecord))?.Media
           ?? throw new InvalidOperationException("A call record message carries no call record in its content.");
}

/// <summary>
/// 聊天策略参数 <c>chat.policy</c> 的值
/// </summary>
/// <remarks>
/// 保留天数只读平台值，敏感词、响铃秒数与通话人数上限租户可以覆盖（读参数时当前租户的同键参数优先）
/// </remarks>
public sealed record ChatPolicySettings
{
    /// <summary>
    /// 通话响铃秒数
    /// </summary>
    /// <remarks>
    /// 响铃这么久还没人接即未接听
    /// </remarks>
    public int CallRingSeconds { get; set; } = ChatPolicy.DefaultCallRingSeconds;

    /// <summary>
    /// 语音通话的人数上限（含发起人）
    /// </summary>
    public int CallMaxVoiceParticipants { get; set; } = ChatPolicy.DefaultMaxVoiceCallParticipants;

    /// <summary>
    /// 视频通话与屏幕共享的人数上限（含发起人）
    /// </summary>
    /// <remarks>
    /// 多人通话是全互联：每两个人之间一条连接，人越多每个人的上行越重，带画面的比语音更早到头
    /// </remarks>
    public int CallMaxVideoParticipants { get; set; } = ChatPolicy.DefaultMaxVideoCallParticipants;

    /// <summary>
    /// 这种媒体的通话最多几个人
    /// </summary>
    /// <param name="media">媒体，屏幕共享按视频算</param>
    /// <returns>人数上限，含发起人</returns>
    public int MaxCallParticipants(ChatCallMedia media) => media == ChatCallMedia.Voice ? CallMaxVoiceParticipants : CallMaxVideoParticipants;

    /// <summary>
    /// 消息保留天数
    /// </summary>
    public int RetentionDays { get; set; } = ChatPolicy.DefaultRetentionDays;

    /// <summary>
    /// 敏感词（不区分大小写的包含匹配）
    /// </summary>
    public IReadOnlyList<string> SensitiveWords { get; set; } = [];
}

/// <summary>
/// 聊天策略（作用域）
/// </summary>
/// <remarks>
/// 参数 <c>chat.policy</c>（JSON，<c>{"retentionDays":365,"sensitiveWords":[],"callRingSeconds":60,"callMaxVoiceParticipants":8,"callMaxVideoParticipants":6}</c>），没建即用缺省值；
/// 建了而 JSON 不合法或有取值越界（保留天数 1 到 3650、响铃秒数 10 到 300、语音通话人数 2 到 12、视频通话人数 2 到 8）即失败（不按错误的值删数据或放过敏感词）
/// 敏感词管发送与编辑的正文（含图片与文件的说明），不管群名、公告与文件名
/// </remarks>
/// <param name="readers">参数读取（Settings 实现）</param>
public sealed class ChatPolicy(IEnumerable<IConfigValueReader> readers)
{
    /// <summary>
    /// 参数键
    /// </summary>
    public const string ConfigKey = "chat.policy";

    /// <summary>
    /// 缺省保留天数
    /// </summary>
    public const int DefaultRetentionDays = 365;

    /// <summary>
    /// 保留天数的上限（十年）
    /// </summary>
    public const int MaxRetentionDays = 3650;

    /// <summary>
    /// 缺省响铃秒数
    /// </summary>
    public const int DefaultCallRingSeconds = 60;

    /// <summary>
    /// 响铃秒数的下限
    /// </summary>
    public const int MinCallRingSeconds = 10;

    /// <summary>
    /// 响铃秒数的上限
    /// </summary>
    public const int MaxCallRingSeconds = 300;

    /// <summary>
    /// 缺省的语音通话人数上限
    /// </summary>
    public const int DefaultMaxVoiceCallParticipants = 8;

    /// <summary>
    /// 缺省的视频通话人数上限
    /// </summary>
    public const int DefaultMaxVideoCallParticipants = 6;

    /// <summary>
    /// 语音通话人数上限能配到的最大值
    /// </summary>
    public const int VoiceCallParticipantsCeiling = 12;

    /// <summary>
    /// 视频通话人数上限能配到的最大值
    /// </summary>
    public const int VideoCallParticipantsCeiling = 8;

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "聊天策略",
        "在线聊天",
        ConfigDataType.Json,
        """{"retentionDays":365,"sensitiveWords":[],"callRingSeconds":60,"callMaxVoiceParticipants":8,"callMaxVideoParticipants":6}""",
        "retentionDays：消息保留天数（1–3650，只读平台的）；sensitiveWords：敏感词，发送与编辑的正文含有即拒绝；callRingSeconds：通话响铃秒数（10–300），到点没人接即未接听；callMaxVoiceParticipants、callMaxVideoParticipants：语音（2–12）与视频（2–8，屏幕共享同它）通话的人数上限，含发起人；除保留天数外租户可建同键参数覆盖；写错即发送、通话与清理都失败，不按错误的值删数据或放过敏感词",
        AllowTenantOverride: true,
        Order: 500);

    /// <summary>
    /// 读当前上下文的策略
    /// </summary>
    /// <param name="context">调用上下文，决定当前租户</param>
    /// <returns>生效的策略，没建参数即缺省值，参数不合法为失败</returns>
    public async ValueTask<Result<ChatPolicySettings>> ReadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没装 Settings 就没有参数可读，用缺省值
        if (readers.FirstOrDefault() is not { } reader)
        {
            return new ChatPolicySettings();
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        // 参数没建、停用或没有值，同样用缺省值
        if (!value.TryGetValue(out var json))
        {
            return new ChatPolicySettings();
        }

        // 读不出来的 JSON 当作空，与取值越界走下面同一个失败
        ChatPolicySettings? settings;
        try
        {
            settings = JsonSerializer.Deserialize(json, ChatJsonContext.Default.ChatPolicySettings);
        }
        catch (JsonException)
        {
            settings = null;
        }

        return settings is
        {
            RetentionDays: >= 1 and <= MaxRetentionDays,
            CallRingSeconds: >= MinCallRingSeconds and <= MaxCallRingSeconds,
            CallMaxVoiceParticipants: >= 2 and <= VoiceCallParticipantsCeiling,
            CallMaxVideoParticipants: >= 2 and <= VideoCallParticipantsCeiling,
        }
            ? settings
            : Error.Validation(ChatErrors.PolicyInvalid, ChatMessages.PolicyInvalid, MessageArguments.Of(("key", ConfigKey)));
    }

    /// <summary>
    /// 核对正文不含敏感词
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="content">正文，可能为空</param>
    /// <returns>含敏感词或策略不合法为失败</returns>
    public async ValueTask<Result> EnsureAllowedAsync(InvocationContext context, string? content)
    {
        // 只有附件、没有说明文字的，没什么可核对
        if (string.IsNullOrWhiteSpace(content))
        {
            return Result.Success();
        }

        var policy = await ReadAsync(context).ConfigureAwait(false);
        if (!policy.TryGetValue(out var settings))
        {
            return policy.Error!;
        }

        // 空白的词条跳过：空串会匹配所有正文
        return settings.SensitiveWords.Where(static w => !string.IsNullOrWhiteSpace(w)).Any(w => content.Contains(w.Trim(), StringComparison.OrdinalIgnoreCase))
            ? Error.Validation(ChatErrors.SensitiveWord, ChatMessages.SensitiveWord)
            : Result.Success();
    }
}

/// <summary>
/// 消息附件的存取（JSON 数组）
/// </summary>
public static class ChatAttachmentsJson
{
    /// <summary>
    /// 写成 JSON
    /// </summary>
    /// <remarks>
    /// 没有附件为空
    /// </remarks>
    /// <param name="attachments">附件</param>
    /// <returns>JSON，没有附件为空</returns>
    public static string? Serialize(IReadOnlyList<ChatMessageAttachment> attachments)
        => attachments.Count == 0 ? null : JsonSerializer.Serialize(attachments, ChatJsonContext.Default.IReadOnlyListChatMessageAttachment);

    /// <summary>
    /// 从 JSON 读出
    /// </summary>
    /// <param name="json">附件列的 JSON，可能为空</param>
    /// <returns>附件，没有为空集合</returns>
    public static IReadOnlyList<ChatMessageAttachment> Deserialize(string? json)
        => string.IsNullOrWhiteSpace(json) ? [] : JsonSerializer.Deserialize(json, ChatJsonContext.Default.IReadOnlyListChatMessageAttachment) ?? [];

    /// <summary>
    /// 提及的用户（逗号分隔）读出
    /// </summary>
    /// <param name="value">逗号分隔的用户 ID，可能为空</param>
    /// <returns>提及的用户，没有为空集合</returns>
    public static IReadOnlyList<Guid> MentionsOf(string? value)
        => string.IsNullOrWhiteSpace(value) ? [] : value.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(static v => Guid.Parse(v, CultureInfo.InvariantCulture)).ToList();

    /// <summary>
    /// 提及的用户写成逗号分隔
    /// </summary>
    /// <param name="userIds">提及的用户</param>
    /// <returns>逗号分隔的用户 ID，没有提及为空</returns>
    public static string? MentionsText(IReadOnlyList<Guid> userIds) => userIds.Count == 0 ? null : string.Join(',', userIds.Select(static id => id.ToString("N")));
}
