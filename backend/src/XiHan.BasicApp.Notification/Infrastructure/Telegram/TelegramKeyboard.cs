// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 拼消息下面的按钮（Bot API 的 <c>inline_keyboard</c>）
/// </summary>
/// <remarks>
/// 回调数据最长 64 字节，只放消息记录的 ID 与按钮的序号或语言，动作与参数留在记录里按 ID 取
/// </remarks>
public static class TelegramKeyboard
{
    private const int ButtonColumns = 2;
    private const int LanguageColumns = 3;

    /// <summary>
    /// 换语言的按钮，当前语言不列
    /// </summary>
    /// <param name="prefix">回调数据里语言前面的部分</param>
    /// <param name="current">当前语言</param>
    /// <returns>按钮</returns>
    public static JsonObject Languages(string prefix, string current) => new() { ["inline_keyboard"] = LanguageRows(prefix, current, BotLanguages.All.Select(static l => l.Code)) };

    /// <summary>
    /// 一条机器人消息的按钮
    /// </summary>
    /// <remarks>
    /// 先是消息带的链接与动作，处理过的不再列动作；模板有别的语言版本时最后是换语言的按钮
    /// </remarks>
    /// <param name="message">消息记录</param>
    /// <param name="versions">模板的各语言版本</param>
    /// <param name="localizer">按消息的语言翻译按钮文字</param>
    /// <returns>按钮；一个都没有为 <see langword="null"/></returns>
    public static JsonObject? Of(SysBotMessage message, IReadOnlyList<ResolvedTemplate> versions, IMessageLocalizer localizer)
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(versions);
        ArgumentNullException.ThrowIfNull(localizer);
        var language = message.Language ?? BotLanguages.Default;
        var buttons = ButtonsOf(message)
            .Select((button, index) => (Button: button, Index: index))
            .Where(b => b.Button.Url is { } url ? IsAccepted(url) : message.HandledAt is null)
            .Select(b => ButtonOf(b.Button, string.Create(CultureInfo.InvariantCulture, $"{BotMessageActionHandler.CallbackAction}:{message.Id:N}:{b.Index}"), localizer.TextOf(b.Button.Label, language)));
        var rows = RowsOf(buttons, ButtonColumns);
        // 只有一种语言就不用换
        if (versions.Count > 1)
        {
            foreach (var row in LanguageRows($"{BotMessageLanguageHandler.CallbackAction}:{message.Id:N}", language, versions.Select(static v => v.Language)).ToList())
            {
                rows.Add(row?.DeepClone());
            }
        }

        return rows.Count == 0 ? null : new JsonObject { ["inline_keyboard"] = rows };
    }

    /// <summary>
    /// 消息记录里存的按钮
    /// </summary>
    /// <param name="message">消息记录</param>
    /// <returns>按钮；没有为空</returns>
    public static IReadOnlyList<BotButton> ButtonsOf(SysBotMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return message.Buttons is null ? [] : JsonSerializer.Deserialize(message.Buttons, NotificationJsonContext.Default.ListBotButton) ?? [];
    }

    /// <summary>
    /// 换语言的按钮，按清单的次序每行三个
    /// </summary>
    /// <param name="prefix">回调数据里语言前面的部分</param>
    /// <param name="current">当前语言，不列</param>
    /// <param name="available">可选的语言</param>
    /// <returns>各行</returns>
    private static JsonArray LanguageRows(string prefix, string current, IEnumerable<string> available)
    {
        var offered = available.ToHashSet(StringComparer.OrdinalIgnoreCase);
        return RowsOf(BotLanguages.All
            .Where(l => offered.Contains(l.Code) && !string.Equals(l.Code, current, StringComparison.OrdinalIgnoreCase))
            .Select(l => new JsonObject { ["text"] = l.Name, ["callback_data"] = $"{prefix}:{l.Code}" }), LanguageColumns);
    }

    /// <summary>
    /// 一个链接或动作按钮
    /// </summary>
    /// <param name="button">按钮</param>
    /// <param name="data">动作按钮的回调数据</param>
    /// <param name="text">翻译好的文字</param>
    /// <returns>Bot API 的按钮</returns>
    private static JsonObject ButtonOf(BotButton button, string data, string text)
    {
        var node = new JsonObject { ["text"] = text };
        node[button.Url is null ? "callback_data" : "url"] = button.Url ?? data;
        if (button.Style != BotButtonStyle.Default)
        {
            node["style"] = button.Style.ToString().ToLowerInvariant();
        }

        return node;
    }

    /// <summary>
    /// Telegram 收不收这个网址
    /// </summary>
    /// <remarks>
    /// 主机名里没有点的（<c>localhost</c>、内网短名）Telegram 会连整条消息一起拒收，这种按钮不带；网址在正文里照样看得到
    /// </remarks>
    /// <param name="url">网址</param>
    /// <returns>收不收</returns>
    private static bool IsAccepted(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.HostNameType == UriHostNameType.IPv6 || uri.Host.Contains('.', StringComparison.Ordinal));

    /// <summary>
    /// 按列数分行
    /// </summary>
    /// <param name="buttons">按钮</param>
    /// <param name="columns">一行几个</param>
    /// <returns>各行</returns>
    private static JsonArray RowsOf(IEnumerable<JsonObject> buttons, int columns)
        => new([.. buttons.Chunk(columns).Select(static row => (JsonNode)new JsonArray([.. row]))]);
}
