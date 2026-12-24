// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Assistants;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 群里的中英互译
/// </summary>
/// <remarks>
/// 机器人开了互译才做：含汉字的译成英文，其余译成中文，引用原消息回复译文。排在别的消息处理器之后，已经被接手的消息不再翻译
/// 不译：命令、私聊、频道贴文、编辑过的消息、机器人发的、太长的，以及去掉网址、邮箱、用户名、单号与数字之后没有文字的
/// 翻译失败只记日志、不回群里：人们聊着天，每条都回一句失败更碍事
/// </remarks>
/// <param name="translators">翻译，AI 模块关掉时没有</param>
/// <param name="logger">日志</param>
public sealed partial class GroupTranslationHandler(IEnumerable<ITextTranslator> translators, ILogger<GroupTranslationHandler> logger) : ITelegramMessageHandler
{
    /// <summary>
    /// 最长翻译多少字
    /// </summary>
    public const int MaxTextLength = 2000;

    // Telegram 一条消息的上限
    private const int MaxReplyLength = 4096;

    // 最多等多久：每条在处理的消息占一个分发名额，模型太慢时不能把命令也堵住
    private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

    /// <inheritdoc />
    /// <remarks>
    /// 排在最后
    /// </remarks>
    public int Order => int.MaxValue;

    /// <inheritdoc />
    public async Task<bool> HandleAsync(TelegramContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var update = context.Update;
        if (!context.Bot.EnableTranslation
            || update is not { Kind: TelegramUpdateKind.Message, ChatType: "group" or "supergroup", IsCommand: false, IsFromBot: false, Text: { Length: > 0 and <= MaxTextLength } text }
            || !HasWords(text)
            || translators.LastOrDefault() is not { } translator)
        {
            return false;
        }

        using var limited = CancellationTokenSource.CreateLinkedTokenSource(context.CancellationToken);
        limited.CancelAfter(_timeout);
        Result<string> translated;
        try
        {
            translated = await translator.TranslateAsync(text, Han().IsMatch(text) ? "en-US" : "zh-CN", limited.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!context.CancellationToken.IsCancellationRequested)
        {
            // 是等太久、不是停机：当作没译成
            LogTranslationFailed(logger, context.Bot.Name, update.ChatId, "timeout");
            return true;
        }

        if (!translated.TryGetValue(out var reply))
        {
            LogTranslationFailed(logger, context.Bot.Name, update.ChatId, translated.Error!.Code);
            return true;
        }

        // 译文与原文一样，多半是人名或专有名词，不用再说一遍
        if (string.Equals(reply, text.Trim(), StringComparison.Ordinal))
        {
            return true;
        }

        // 译文可能比原文长得多，超过一条的上限就分几条发
        foreach (var part in Split(reply))
        {
            // 前一条没发出去，后面的也不发，免得只剩半截
            if (await context.ReplyAsync(part).ConfigureAwait(false) is not { Ok: true })
            {
                break;
            }
        }

        return true;
    }

    /// <summary>
    /// 去掉不用翻译的部分之后还有没有文字
    /// </summary>
    /// <param name="text">正文</param>
    /// <returns>有文字为真</returns>
    private static bool HasWords(string text) => Untranslatable().Replace(text, " ").Any(char.IsLetter);

    /// <summary>
    /// 按一条消息的上限切开，尽量断在换行或空格处
    /// </summary>
    /// <param name="text">译文</param>
    /// <returns>依次要发的各段</returns>
    private static IEnumerable<string> Split(string text)
    {
        while (text.Length > MaxReplyLength)
        {
            var cut = text.LastIndexOfAny(['\n', ' '], MaxReplyLength - 1);
            // 没有可断的地方就硬切，不切开一个代理对
            if (cut <= 0)
            {
                cut = char.IsHighSurrogate(text[MaxReplyLength - 1]) ? MaxReplyLength - 1 : MaxReplyLength;
            }

            yield return text[..cut];
            text = text[cut..].TrimStart();
        }

        yield return text;
    }

    /// <summary>
    /// 汉字
    /// </summary>
    [GeneratedRegex(@"\p{IsCJKUnifiedIdeographs}", RegexOptions.CultureInvariant)]
    private static partial Regex Han();

    /// <summary>
    /// 不用翻译的部分：网址，以及带数字或 @ 的一段（单号、金额、邮箱、用户名）
    /// </summary>
    /// <remarks>
    /// 只认半角字符连成的一段，中文里夹着的单号不会把两边的字一起去掉
    /// </remarks>
    [GeneratedRegex(@"(?:https?://|www\.)[!-~]+|[!-~]*[0-9@][!-~]*", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex Untranslatable();

    /// <summary>
    /// 记下一条消息没译成
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="chatId">会话</param>
    /// <param name="code">错误码，等太久是 <c>timeout</c></param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {Bot} could not translate a message in chat {ChatId}: {Code}.")]
    private static partial void LogTranslationFailed(ILogger logger, string bot, long chatId, string code);
}
