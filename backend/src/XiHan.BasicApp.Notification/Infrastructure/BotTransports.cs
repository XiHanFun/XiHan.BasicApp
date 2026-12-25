// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Notification.Domain.Entities;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 一个发送目标（密钥已解密）
/// </summary>
/// <param name="Channel">通道</param>
/// <param name="WebhookUrl">完整的 Webhook 地址（Telegram 不用：根地址在平台设置里）</param>
/// <param name="Secret">签名密钥（Telegram 为机器人令牌）；为空即不签名</param>
/// <param name="Keyword">安全关键词；为空即不加</param>
/// <param name="ChatId">目标会话（只有 Telegram 用）</param>
/// <param name="BotId">Telegram 机器人 ID（出站审计用）</param>
/// <param name="BotName">Telegram 机器人名称（出站审计用）</param>
public sealed record BotEndpoint(BotChannel Channel, string WebhookUrl, string? Secret, string? Keyword, string? ChatId = null, Guid? BotId = null, string? BotName = null);

/// <summary>
/// 机器人的发送通道
/// </summary>
/// <remarks>
/// 每个通道一个实现；测试换成假的。正文都是 Markdown，按各平台自己的 Markdown 消息发出
/// </remarks>
public interface IBotTransport
{
    /// <summary>
    /// 通道
    /// </summary>
    BotChannel Channel { get; }

    /// <summary>
    /// 发一条消息
    /// </summary>
    /// <param name="endpoint">机器人</param>
    /// <param name="text">正文（Markdown）</param>
    /// <param name="keyboard">消息下面的按钮（Bot API 的 <c>reply_markup</c>，只有 Telegram 用）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    Task<TransportResult> SendAsync(BotEndpoint endpoint, string text, JsonObject? keyboard, CancellationToken cancellationToken);
}

/// <summary>
/// 三家群机器人的共同做法
/// </summary>
/// <remarks>
/// 按服务商拼地址与载荷、POST JSON、读返回的错误码
/// </remarks>
/// <param name="http">HTTP 客户端工厂</param>
public abstract class WebhookBotTransport(IHttpClientFactory http) : IBotTransport
{
    /// <inheritdoc />
    public abstract BotChannel Channel { get; }

    /// <inheritdoc />
    public async Task<TransportResult> SendAsync(BotEndpoint endpoint, string text, JsonObject? keyboard, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var (uri, payload) = Build(endpoint, text);
        try
        {
            using var client = http.CreateClient(GetType().Name);
            using var response = await client.PostAsJsonAsync(uri, payload, NotificationJsonContext.Default.JsonObject, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                // 地址是租户填的，不把对方的响应正文回显进发送记录
                return TransportResult.Failed($"HTTP {(int)response.StatusCode}");
            }

            var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var json = JsonDocument.Parse(body);
            return Read(json.RootElement) is { } error ? TransportResult.Failed(error) : TransportResult.Sent(null);
        }
#pragma warning disable CA1031 // 网络错误与服务商拒绝记进发件箱
        catch (Exception exception) when (exception is not OperationCanceledException)
#pragma warning restore CA1031
        {
            return TransportResult.Failed(exception);
        }
    }

    /// <summary>
    /// 拼出请求地址与载荷
    /// </summary>
    /// <param name="endpoint">机器人</param>
    /// <param name="text">正文，还没带安全关键词</param>
    /// <returns>地址与载荷</returns>
    protected abstract (Uri Uri, JsonObject Payload) Build(BotEndpoint endpoint, string text);

    /// <summary>
    /// 读返回体：成功为 <see langword="null"/>，否则是错误说明
    /// </summary>
    /// <param name="body">返回体</param>
    /// <returns>错误说明</returns>
    protected virtual string? Read(JsonElement body)
    {
        // 没有错误码字段的当作成功
        var code = body.TryGetProperty("errcode", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0;
        return code == 0 ? null : $"{code}: {(body.TryGetProperty("errmsg", out var m) ? m.GetString() : body.GetRawText())}";
    }

    /// <summary>
    /// 把安全关键词放在第一行
    /// </summary>
    /// <param name="endpoint">机器人</param>
    /// <param name="text">正文</param>
    /// <returns>带关键词的正文，没配关键词原样返回</returns>
    protected static string WithKeyword(BotEndpoint endpoint, string text)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        return string.IsNullOrWhiteSpace(endpoint.Keyword) ? text : endpoint.Keyword + "\n" + text;
    }
}

/// <summary>
/// 钉钉自定义机器人
/// </summary>
/// <remarks>
/// 有签名密钥时在地址后加 <c>timestamp</c>（毫秒）与 <c>sign</c>（以密钥对「时间戳\n密钥」做 HMAC-SHA256，Base64 后百分号编码）
/// 发 <c>markdown</c> 消息：换行前后都要有两个空格，会话列表里显示的标题取正文第一行
/// </remarks>
/// <param name="http">HTTP 客户端工厂</param>
/// <param name="clock">时钟</param>
public sealed class DingTalkBotTransport(IHttpClientFactory http, TimeProvider clock) : WebhookBotTransport(http)
{
    /// <inheritdoc />
    public override BotChannel Channel => BotChannel.DingTalk;

    /// <inheritdoc />
    protected override (Uri Uri, JsonObject Payload) Build(BotEndpoint endpoint, string text)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(text);
        var url = endpoint.WebhookUrl;
        // 配了签名密钥才签名，时间戳与签名拼在地址后面
        if (!string.IsNullOrEmpty(endpoint.Secret))
        {
            var timestamp = clock.GetUtcNow().ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
            var sign = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(endpoint.Secret), Encoding.UTF8.GetBytes(timestamp + "\n" + endpoint.Secret)));
            url += (url.Contains('?', StringComparison.Ordinal) ? "&" : "?") + $"timestamp={timestamp}&sign={Uri.EscapeDataString(sign)}";
        }

        // 标题不认 Markdown，去掉两头的记号；整行都是记号的（如分隔线）原样用，标题不能为空
        var firstLine = text.Split('\n', 2)[0].Trim();
        var title = firstLine.Trim('#', '>', '*', '_', '~', '`', ' ');
        return (new Uri(url), new JsonObject
        {
            ["msgtype"] = "markdown",
            ["markdown"] = new JsonObject { ["title"] = title.Length == 0 ? firstLine : title, ["text"] = WithKeyword(endpoint, text).ReplaceLineEndings("  \n  ") },
        });
    }
}

/// <summary>
/// 飞书自定义机器人
/// </summary>
/// <remarks>
/// 有签名密钥时载荷里带 <c>timestamp</c>（秒）与 <c>sign</c>（以「时间戳\n密钥」为密钥对空串做 HMAC-SHA256，Base64）；返回 <c>code</c> 为 0 即成功
/// 发只有一个 Markdown 组件的卡片；安全关键词只认标题这类文字，配了就放在卡片标题里
/// </remarks>
/// <param name="http">HTTP 客户端工厂</param>
/// <param name="clock">时钟</param>
public sealed class LarkBotTransport(IHttpClientFactory http, TimeProvider clock) : WebhookBotTransport(http)
{
    /// <inheritdoc />
    public override BotChannel Channel => BotChannel.Lark;

    /// <inheritdoc />
    protected override (Uri Uri, JsonObject Payload) Build(BotEndpoint endpoint, string text)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        var card = new JsonObject
        {
            ["schema"] = "2.0",
            ["body"] = new JsonObject { ["elements"] = new JsonArray(new JsonObject { ["tag"] = "markdown", ["content"] = BotMarkdown.HardBreaks(text) }) },
        };
        if (!string.IsNullOrWhiteSpace(endpoint.Keyword))
        {
            card["header"] = new JsonObject { ["title"] = new JsonObject { ["tag"] = "plain_text", ["content"] = endpoint.Keyword } };
        }

        var payload = new JsonObject { ["msg_type"] = "interactive", ["card"] = card };
        // 配了签名密钥才签名，时间戳与签名放在载荷里
        if (!string.IsNullOrEmpty(endpoint.Secret))
        {
            var timestamp = clock.GetUtcNow().ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);
            payload["timestamp"] = timestamp;
            payload["sign"] = Convert.ToBase64String(HMACSHA256.HashData(Encoding.UTF8.GetBytes(timestamp + "\n" + endpoint.Secret), Array.Empty<byte>()));
        }

        return (new Uri(endpoint.WebhookUrl), payload);
    }

    /// <inheritdoc />
    protected override string? Read(JsonElement body)
    {
        // 新版返回 code / msg，旧版返回 StatusCode / StatusMessage
        var code = body.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32()
            : body.TryGetProperty("StatusCode", out var s) && s.ValueKind == JsonValueKind.Number ? s.GetInt32() : 0;
        return code == 0 ? null : $"{code}: {(body.TryGetProperty("msg", out var m) ? m.GetString() : body.GetRawText())}";
    }
}

/// <summary>
/// Telegram 广播
/// </summary>
/// <remarks>
/// 经 <see cref="Telegram.TelegramNotifier"/> 发 <c>sendMessage</c>（与交互用同一套网络设置、重试与出站审计）；返回的消息 ID 随发送结果带回，机器人消息的发件箱不记它
/// </remarks>
/// <param name="notifier">Telegram 出站</param>
public sealed class TelegramBotTransport(Telegram.TelegramNotifier notifier) : IBotTransport
{
    /// <inheritdoc />
    public BotChannel Channel => BotChannel.Telegram;

    /// <inheritdoc />
    public async Task<TransportResult> SendAsync(BotEndpoint endpoint, string text, JsonObject? keyboard, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        // 没有令牌，或会话 ID 不是整数，没法发
        if (string.IsNullOrEmpty(endpoint.Secret) || !long.TryParse(endpoint.ChatId, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var chatId))
        {
            return TransportResult.Failed("The Telegram bot token or chat ID is missing.");
        }

        // 拼一个只用来发送的机器人：管理员、群组与命令名单只管收消息，留空即可
        var bot = new Telegram.TelegramBot(endpoint.BotId ?? Guid.Empty, endpoint.BotName ?? "broadcast", endpoint.Secret, [], [], [], false);
        var result = await notifier.SendTextAsync(bot, chatId, text, parseMode: "markdown", replyMarkup: keyboard, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (result.Ok)
        {
            return TransportResult.Sent(result.MessageId?.ToString(CultureInfo.InvariantCulture));
        }

        // 限流、服务端与网络错误稍后再试；其余是内容、令牌或群的问题，再发几次都一样
        var error = $"{result.ErrorCode?.ToString(CultureInfo.InvariantCulture) ?? "network"}: {result.Description}";
        return result.Transient ? TransportResult.Failed(error) : TransportResult.Rejected(error);
    }
}

/// <summary>
/// 企业微信群机器人：地址里已带 <c>key</c>，没有签名
/// </summary>
/// <param name="http">HTTP 客户端工厂</param>
public sealed class WeComBotTransport(IHttpClientFactory http) : WebhookBotTransport(http)
{
    /// <inheritdoc />
    public override BotChannel Channel => BotChannel.WeCom;

    /// <inheritdoc />
    protected override (Uri Uri, JsonObject Payload) Build(BotEndpoint endpoint, string text)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        return (new Uri(endpoint.WebhookUrl), new JsonObject { ["msgtype"] = "markdown", ["markdown"] = new JsonObject { ["content"] = WithKeyword(endpoint, text) } });
    }
}
