// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// Telegram 的出站
/// </summary>
/// <remarks>
/// 发消息、发图片 / 文件、复制、改与删消息、改按钮会重试并审计——429、5xx 与网络错误按退避重试
/// （429 等 <c>retry_after</c>，超过 <see cref="TelegramRetryOptions.MaxRetryAfterSeconds"/> 即按失败处理），成功或最终失败各记一条 <see cref="SysTelegramMessage"/>，
/// 最终失败再私发每个管理员一条告警（告警本身不再告警）；回调应答、内联查询应答与管理调用（getMe、setWebhook 等）直接调用，不重试不审计
/// </remarks>
/// <param name="api">Bot API</param>
/// <param name="runtime">当前设置（网络）</param>
/// <param name="scopes">作用域工厂（写审计）</param>
/// <param name="options">选项</param>
/// <param name="localizer">告警标题的翻译</param>
/// <param name="clock">时钟</param>
/// <param name="logger">日志</param>
public sealed partial class TelegramNotifier(TelegramApi api, TelegramRuntime runtime, IServiceScopeFactory scopes, TelegramOptions options, IMessageLocalizer localizer, TimeProvider clock, ILogger<TelegramNotifier> logger)
{
    /// <summary>
    /// 解析模式：Markdown
    /// </summary>
    public const string Markdown = "Markdown";

    private const string RichMessage = "rich_message";

    /// <summary>
    /// 发一条文本消息
    /// </summary>
    /// <remarks>
    /// 解析模式给 <c>markdown</c> 即发富消息：标准 Markdown 原样交给 Telegram，标题、列表、表格与正文里的按钮都认，不用转义
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="text">正文</param>
    /// <param name="replyToMessageId">要引用的消息</param>
    /// <param name="parseMode">解析模式（<c>none</c> / <c>markdown</c> / <c>html</c>，认不出按纯文本）</param>
    /// <param name="replyMarkup">按钮（Bot API 的 <c>reply_markup</c>）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> SendTextAsync(TelegramBot bot, long chatId, string text, long? replyToMessageId = null, string? parseMode = null, JsonObject? replyMarkup = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var payload = Worded(chatId, text, parseMode);
        return SendAsync(bot, chatId, payload.ContainsKey(RichMessage) ? "sendRichMessage" : "sendMessage", "text", text, parseMode, payload, null, replyToMessageId, replyMarkup, alert: true, cancellationToken);
    }

    /// <summary>
    /// 发一张图片（URL 或 Telegram 的 file_id）
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="photo">图片地址或 file_id</param>
    /// <param name="caption">说明</param>
    /// <param name="replyToMessageId">要引用的消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> SendPhotoAsync(TelegramBot bot, long chatId, string photo, string? caption = null, long? replyToMessageId = null, CancellationToken cancellationToken = default)
    {
        var payload = Captioned(chatId, caption);
        payload["photo"] = photo;
        return SendAsync(bot, chatId, "sendPhoto", "photo", caption, null, payload, null, replyToMessageId, null, alert: true, cancellationToken);
    }

    /// <summary>
    /// 上传并发一张图片
    /// </summary>
    /// <remarks>
    /// Bot API 的上限：图片 10 MB，说明 1024 个字符
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="photo">图片</param>
    /// <param name="caption">说明（审计里没有说明时记文件名）</param>
    /// <param name="replyToMessageId">要引用的消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> SendPhotoAsync(TelegramBot bot, long chatId, TelegramFile photo, string? caption = null, long? replyToMessageId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(photo);
        return SendAsync(bot, chatId, "sendPhoto", "photo", caption ?? photo.Name, null, Captioned(chatId, caption), ("photo", photo), replyToMessageId, null, alert: true, cancellationToken);
    }

    /// <summary>
    /// 发一个文件（URL 或 Telegram 的 file_id）
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="document">文件地址或 file_id</param>
    /// <param name="caption">说明（审计里没有说明时记文件）</param>
    /// <param name="replyToMessageId">要引用的消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> SendDocumentAsync(TelegramBot bot, long chatId, string document, string? caption = null, long? replyToMessageId = null, CancellationToken cancellationToken = default)
    {
        var payload = Captioned(chatId, caption);
        payload["document"] = document;
        return SendAsync(bot, chatId, "sendDocument", "document", caption ?? document, null, payload, null, replyToMessageId, null, alert: true, cancellationToken);
    }

    /// <summary>
    /// 上传并发一个文件
    /// </summary>
    /// <remarks>
    /// Bot API 的上限：文件 50 MB，说明 1024 个字符
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="document">文件</param>
    /// <param name="caption">说明（审计里没有说明时记文件名）</param>
    /// <param name="replyToMessageId">要引用的消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> SendDocumentAsync(TelegramBot bot, long chatId, TelegramFile document, string? caption = null, long? replyToMessageId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(document);
        return SendAsync(bot, chatId, "sendDocument", "document", caption ?? document.Name, null, Captioned(chatId, caption), ("document", document), replyToMessageId, null, alert: true, cancellationToken);
    }

    /// <summary>
    /// 把一条消息复制到另一个会话
    /// </summary>
    /// <remarks>
    /// 以机器人的名义发，不显示「转发自」；服务消息与禁止保存内容的群里的消息复制不了
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">复制到的会话</param>
    /// <param name="fromChatId">消息所在的会话</param>
    /// <param name="messageId">消息</param>
    /// <param name="caption">换上的说明；为空即保留原来的，空串即去掉</param>
    /// <param name="replyToMessageId">要引用的消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> CopyMessageAsync(TelegramBot bot, long chatId, long fromChatId, long messageId, string? caption = null, long? replyToMessageId = null, CancellationToken cancellationToken = default)
    {
        var payload = Captioned(chatId, caption);
        payload["from_chat_id"] = fromChatId;
        payload["message_id"] = messageId;
        return SendAsync(bot, chatId, "copyMessage", "copy", caption, null, payload, null, replyToMessageId, null, alert: true, cancellationToken);
    }

    /// <summary>
    /// 删一条消息
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="messageId">消息</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> DeleteMessageAsync(TelegramBot bot, long chatId, long messageId, CancellationToken cancellationToken = default)
        => SendAsync(bot, chatId, "deleteMessage", "delete", null, null, new JsonObject { ["chat_id"] = chatId, ["message_id"] = messageId }, null, null, null, alert: true, cancellationToken);

    /// <summary>
    /// 按原样的格式改一条消息的文字
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="messageId">消息</param>
    /// <param name="text">新正文</param>
    /// <param name="entities">正文的格式（Bot API 的 <c>entities</c>，JSON 数组），没有为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> EditMessageEntitiesAsync(TelegramBot bot, long chatId, long messageId, string text, string? entities, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var payload = Worded(chatId, text, null);
        payload["message_id"] = messageId;
        if (entities is not null)
        {
            payload["entities"] = JsonNode.Parse(entities);
        }

        return SendAsync(bot, chatId, "editMessageText", "text", text, null, payload, null, null, null, alert: true, cancellationToken);
    }

    /// <summary>
    /// 改一条消息的文字
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="messageId">消息</param>
    /// <param name="text">新正文</param>
    /// <param name="parseMode">解析模式</param>
    /// <param name="replyMarkup">按钮</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> EditMessageTextAsync(TelegramBot bot, long chatId, long messageId, string text, string? parseMode = null, JsonObject? replyMarkup = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(text);
        var payload = Worded(chatId, text, parseMode);
        payload["message_id"] = messageId;
        return SendAsync(bot, chatId, "editMessageText", "text", text, parseMode, payload, null, null, replyMarkup, alert: true, cancellationToken);
    }

    /// <summary>
    /// 改一条消息的按钮
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="messageId">消息</param>
    /// <param name="replyMarkup">新按钮（为空即去掉）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> EditMessageReplyMarkupAsync(TelegramBot bot, long chatId, long messageId, JsonObject? replyMarkup, CancellationToken cancellationToken = default)
    {
        var payload = new JsonObject { ["chat_id"] = chatId, ["message_id"] = messageId };
        return SendAsync(bot, chatId, "editMessageReplyMarkup", "reply_markup", null, null, payload, null, null, replyMarkup, alert: true, cancellationToken);
    }

    /// <summary>
    /// 应答回调（不重试、不审计）
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="callbackQueryId">回调 ID</param>
    /// <param name="text">提示文字（为空即只停止转圈）</param>
    /// <param name="showAlert">是否弹窗</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> AnswerCallbackQueryAsync(TelegramBot bot, string callbackQueryId, string? text = null, bool showAlert = false, CancellationToken cancellationToken = default)
    {
        var payload = new JsonObject { ["callback_query_id"] = callbackQueryId };
        if (!string.IsNullOrEmpty(text))
        {
            payload["text"] = text;
            payload["show_alert"] = showAlert;
        }

        return CallAsync(bot, "answerCallbackQuery", payload, cancellationToken);
    }

    /// <summary>
    /// 应答内联查询（缓存 300 秒）
    /// </summary>
    /// <remarks>
    /// 不重试、不审计
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="inlineQueryId">内联查询 ID</param>
    /// <param name="results">结果（Bot API 的 InlineQueryResult 数组）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> AnswerInlineQueryAsync(TelegramBot bot, string inlineQueryId, JsonArray results, CancellationToken cancellationToken = default)
        => CallAsync(bot, "answerInlineQuery", new JsonObject { ["inline_query_id"] = inlineQueryId, ["results"] = results, ["cache_time"] = 300 }, cancellationToken);

    /// <summary>
    /// 直接调一个方法（管理调用）
    /// </summary>
    /// <remarks>
    /// 不重试、不审计
    /// </remarks>
    /// <param name="bot">机器人</param>
    /// <param name="method">方法</param>
    /// <param name="payload">载荷</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public Task<TelegramApiResult> CallAsync(TelegramBot bot, string method, JsonObject payload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(bot);
        return api.CallAsync(runtime.Settings.Network, bot.Token, method, payload, cancellationToken);
    }

    /// <summary>
    /// 解析模式的规整：认得的返回统一的写法，其余为 <see langword="null"/>（纯文本）
    /// </summary>
    /// <param name="parseMode">原值</param>
    /// <returns>解析模式</returns>
    public static string? ParseModeOf(string? parseMode) => parseMode?.Trim().ToLowerInvariant() switch
    {
        "markdown" => Markdown,
        "html" => "HTML",
        _ => null,
    };

    /// <summary>
    /// 文本消息的载荷：会话与正文
    /// </summary>
    /// <param name="chatId">会话</param>
    /// <param name="text">正文</param>
    /// <param name="parseMode">解析模式，Markdown 放进富消息，其余放进普通正文</param>
    /// <returns>载荷</returns>
    private static JsonObject Worded(long chatId, string text, string? parseMode)
    {
        var payload = new JsonObject { ["chat_id"] = chatId };
        if (ParseModeOf(parseMode) == Markdown)
        {
            payload[RichMessage] = new JsonObject { ["markdown"] = BotMarkdown.HardBreaks(text) };
        }
        else
        {
            payload["text"] = text;
        }

        return payload;
    }

    /// <summary>
    /// 图片与文件消息共用的载荷：会话与说明
    /// </summary>
    /// <param name="chatId">会话</param>
    /// <param name="caption">说明，没有即不写</param>
    /// <returns>载荷</returns>
    private static JsonObject Captioned(long chatId, string? caption)
    {
        var payload = new JsonObject { ["chat_id"] = chatId };
        if (caption is not null)
        {
            payload["caption"] = caption;
        }

        return payload;
    }

    /// <summary>
    /// 发出一条消息：失败退避重试，最后记审计、告警管理员
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="method">Bot API 的方法名</param>
    /// <param name="messageType">审计里记的消息类型</param>
    /// <param name="content">审计里记的内容</param>
    /// <param name="parseMode">解析模式，认不出按纯文本</param>
    /// <param name="payload">载荷，方法里补上解析模式、引用与按钮</param>
    /// <param name="upload">要上传的文件与它的参数名，不上传为空</param>
    /// <param name="replyToMessageId">要引用的消息，不引用为空</param>
    /// <param name="replyMarkup">按钮，没有为空</param>
    /// <param name="alert">最终失败时是否告警管理员，发告警本身传假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最后一次调用的结果</returns>
    private async Task<TelegramApiResult> SendAsync(TelegramBot bot, long chatId, string method, string messageType, string? content, string? parseMode, JsonObject payload, (string Field, TelegramFile File)? upload, long? replyToMessageId, JsonObject? replyMarkup, bool alert, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(bot);
        // 补上可选的部分：解析模式（富消息不用）、引用（原消息已不在也照发）、按钮
        var mode = ParseModeOf(parseMode);
        if (mode is not null && !payload.ContainsKey(RichMessage))
        {
            payload["parse_mode"] = mode;
        }

        if (replyToMessageId is { } replyTo)
        {
            payload["reply_parameters"] = new JsonObject { ["message_id"] = replyTo, ["allow_sending_without_reply"] = true };
        }

        if (replyMarkup is not null)
        {
            payload["reply_markup"] = replyMarkup;
        }

        var watch = Stopwatch.StartNew();
        var retry = options.Retry;
        TelegramApiResult result;
        var attempt = 0;
        while (true)
        {
            attempt++;
            result = await api.CallAsync(runtime.Settings.Network, bot.Token, method, payload, upload, cancellationToken).ConfigureAwait(false);
            // 成功、重试也没用的失败（参数不对、机器人被移出等）或次数用完，都到此为止
            if (result.Ok || !result.Transient || attempt > retry.MaxRetries)
            {
                break;
            }

            // 429 按对方给的秒数等，其余每次翻倍、不超过上限
            var delay = result.ErrorCode == 429 && result.RetryAfter is { } after
                ? TimeSpan.FromSeconds(after)
                : TimeSpan.FromMilliseconds(Math.Min(retry.MaxDelayMs, retry.BaseDelayMs * Math.Pow(2, attempt - 1)));
            // 要等太久就按失败处理，不占着分发的并发
            if (delay > TimeSpan.FromSeconds(retry.MaxRetryAfterSeconds))
            {
                break;
            }

            await Task.Delay(delay, clock, cancellationToken).ConfigureAwait(false);
        }

        // 消息已经是要改成的样子（几个人同时点了同一个按钮）：不算失败，不用告警
        if (result is { Ok: false, ErrorCode: 400, Description: { } reason } && reason.Contains("message is not modified", StringComparison.OrdinalIgnoreCase))
        {
            result = result with { Ok = true };
        }

        watch.Stop();
        // 成功与最终失败都只记一条审计，中间的重试不单独记
        await AuditAsync(bot, chatId, method, messageType, content, mode ?? "None", result, watch.ElapsedMilliseconds, cancellationToken).ConfigureAwait(false);
        if (!result.Ok)
        {
            LogSendFailed(logger, bot.Name, method, chatId, result.ErrorCode, result.Description);
            if (alert && retry.NotifyAdminOnFinalFailure)
            {
                await AlertAdminsAsync(bot, chatId, method, result, cancellationToken).ConfigureAwait(false);
            }
        }

        return result;
    }

    /// <summary>
    /// 最终失败时私发每个管理员一条告警
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">没发出去的会话</param>
    /// <param name="method">失败的方法名</param>
    /// <param name="failure">最后一次的结果</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task AlertAdminsAsync(TelegramBot bot, long chatId, string method, TelegramApiResult failure, CancellationToken cancellationToken)
    {
        var text = string.Create(CultureInfo.InvariantCulture, $"{localizer.Localize(NotificationMessages.TelegramSendFailed, bot.Language, null)}\nBot: {BotText.Escape(bot.Name)}\nChatId: {BotText.Code(chatId.ToString(CultureInfo.InvariantCulture))}\nApi: {method}\nError: {BotText.Code(failure.Description)}");
        // 没发出去的就是给这个管理员的，告警也到不了他，跳过
        foreach (var admin in bot.AdminUsers.Where(a => a != chatId))
        {
            // 告警失败不再告警，免得越发越多
            await SendAsync(bot, admin, "sendRichMessage", "text", text, Markdown, Worded(admin, text, Markdown), null, null, null, alert: false, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 记一条出站审计
    /// </summary>
    /// <param name="bot">机器人</param>
    /// <param name="chatId">会话</param>
    /// <param name="method">Bot API 的方法名</param>
    /// <param name="messageType">消息类型</param>
    /// <param name="content">内容</param>
    /// <param name="parseMode">解析模式，纯文本记 <c>None</c></param>
    /// <param name="result">发送结果</param>
    /// <param name="elapsed">连同重试与等待的总毫秒数</param>
    /// <param name="cancellationToken">取消令牌；写库不跟它取消</param>
    private async Task AuditAsync(TelegramBot bot, long chatId, string method, string messageType, string? content, string parseMode, TelegramApiResult result, long elapsed, CancellationToken cancellationToken)
    {
        try
        {
            var now = clock.GetUtcNow();
            // 在独立工作单元里写，也不跟着取消：消息已经发出去了，记录要留下
            await StoreScope.WriteAsync(scopes, async (services, ct) =>
            {
                var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
                await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
                var row = new SysTelegramMessage
                {
                    Id = services.GetRequiredService<IIdGenerator<Guid>>().NewId(),
                    BotName = bot.Name,
                    BotId = bot.Id,
                    ChatId = chatId,
                    ApiMethod = method,
                    MessageType = messageType,
                    Content = content,
                    ParseMode = parseMode,
                    TelegramMessageId = result.MessageId,
                    Success = result.Ok,
                    ErrorCode = result.Ok ? null : result.ErrorCode,
                    ErrorMessage = result.Ok ? null : Texts.Clip(result.Description, 1000),
                    ElapsedMs = elapsed,
                    SentAt = now,
                    CreatedAt = now,
                };
                await unitOfWork.ConnectionFor(typeof(SysTelegramMessage)).Insertable(row).ExecuteCommandAsync(ct).ConfigureAwait(false);
                return Result.Success();
            }, CancellationToken.None).ConfigureAwait(false);
        }
#pragma warning disable CA1031 // 审计写不进去不影响发送结果
        catch (Exception exception)
#pragma warning restore CA1031
        {
            LogAuditFailed(logger, exception, bot.Name, method);
        }
    }

    /// <summary>
    /// 记下一条消息最终没发出去
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="method">Bot API 的方法名</param>
    /// <param name="chatId">会话</param>
    /// <param name="code">Bot API 的错误码，网络错误为空</param>
    /// <param name="description">失败说明</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {Bot} {Method} to {ChatId} failed: {Code} {Description}")]
    private static partial void LogSendFailed(ILogger logger, string bot, string method, long chatId, int? code, string? description);

    /// <summary>
    /// 记下出站审计没写进库
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">抛出的异常</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="method">Bot API 的方法名</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Writing the Telegram outbound audit of bot {Bot} {Method} failed.")]
    private static partial void LogAuditFailed(ILogger logger, Exception exception, string bot, string method);
}
