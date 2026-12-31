// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// 内置 <c>/language</c>（别名 <c>/lang</c>）：看与改本会话的语言
/// </summary>
/// <remarks>
/// 不带参数回当前语言并给出各语言的按钮；带语言代码即改成它，<c>auto</c>、<c>default</c>、<c>clear</c> 清除设置、回到机器人的缺省语言
/// 群里只有机器人管理员能用，别人发来只回一句提示、不给按钮；私聊随意；改完用新语言回复。按钮的回调也由它处理，选好就把按钮去掉
/// </remarks>
/// <param name="languages">会话语言</param>
/// <param name="logger">日志</param>
public sealed partial class LanguageCommandHandler(TelegramChatLanguages languages, ILogger<LanguageCommandHandler> logger) : ITelegramCommandHandler, ITelegramCallbackHandler
{
    /// <summary>
    /// 换语言按钮的 action
    /// </summary>
    public const string CallbackAction = "lang";

    /// <summary>
    /// 表示清除设置的写法
    /// </summary>
    private static readonly string[] _clear = ["auto", "default", "clear"];

    /// <inheritdoc />
    public TelegramCommand Command { get; } = new("/language", NotificationMessages.TelegramLanguageDescription, ["/lang"]);

    /// <inheritdoc />
    public string Action => CallbackAction;

    /// <inheritdoc />
    public bool AdminOnly => false;

    /// <inheritdoc />
    public async Task HandleAsync(TelegramContext context, IReadOnlyList<string> arguments)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(arguments);
        // 改不了的人只回一句提示，不带参数也一样：给了按钮他也点不动
        if (!CanChange(context))
        {
            await context.ReplyTemplateAsync(NotificationBotTemplates.CommandAdminOnly).ConfigureAwait(false);
            return;
        }

        // 不带参数：回当前语言，附上按钮
        if (arguments.Count == 0)
        {
            await context.ReplyTemplateAsync(NotificationBotTemplates.LanguageCurrent, Named(context.Language), TelegramKeyboard.Languages(CallbackAction, context.Language)).ConfigureAwait(false);
            return;
        }

        var clear = _clear.Contains(arguments[0], StringComparer.OrdinalIgnoreCase);
        var language = clear ? null : MessageLanguages.Parse(arguments[0]);
        // 认不出的语言：回一条写法说明，附上按钮让人直接点
        if (!clear && language is null)
        {
            await context.ReplyTemplateAsync(NotificationBotTemplates.LanguageUnknown, MessageArguments.Of(("language", arguments[0])), TelegramKeyboard.Languages(CallbackAction, context.Language)).ConfigureAwait(false);
            return;
        }

        if (!await ChangeAsync(context, language).ConfigureAwait(false))
        {
            await context.ReplyAsync(context.Text(NotificationMessages.TelegramInternalError)).ConfigureAwait(false);
            return;
        }

        await context.ReplyTemplateAsync(NotificationBotTemplates.LanguageChanged, Named(context.Language)).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task HandleAsync(TelegramContext context, string data)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(data);
        if (!CanChange(context))
        {
            context.SetCallbackAnswer(context.Text(NotificationMessages.TelegramCallbackAdminOnly), showAlert: true);
            return;
        }

        // 回调数据是「lang:语言」，认不出的当没点
        if (MessageLanguages.Parse(data[(data.IndexOf(':', StringComparison.Ordinal) + 1)..]) is not { } language)
        {
            return;
        }

        if (!await ChangeAsync(context, language).ConfigureAwait(false))
        {
            context.SetCallbackAnswer(context.Text(NotificationMessages.TelegramInternalError), showAlert: true);
            return;
        }

        // 按钮所在的那条改成「已换成」、不再带按钮：留着的话群里没权限的人会一直点
        var changed = (await context.RenderAsync(NotificationBotTemplates.LanguageChanged, Named(language)).ConfigureAwait(false)).ValueOrThrow();
        await context.Notifier.EditMessageTextAsync(context.Bot, context.Update.ChatId, context.Update.MessageId, changed, TelegramNotifier.Markdown, cancellationToken: context.CancellationToken).ConfigureAwait(false);
        context.SetCallbackAnswer(context.Text(NotificationMessages.TelegramLanguageChanged, ("language", MessageLanguages.NameOf(language))));
    }

    /// <summary>
    /// 这个人能不能改本会话的语言
    /// </summary>
    /// <param name="context">上下文</param>
    /// <returns>私聊都能改，群与频道只有机器人管理员能改</returns>
    private static bool CanChange(TelegramContext context) => !context.Update.IsGroupOrChannel || context.IsAdmin;

    /// <summary>
    /// 模板变量：语言的本地名称
    /// </summary>
    /// <param name="language">语言代码</param>
    /// <returns>变量</returns>
    private static IReadOnlyDictionary<string, object?> Named(string language) => MessageArguments.Of(("language", MessageLanguages.NameOf(language)));

    /// <summary>
    /// 存下会话的语言，并让这次处理余下的文字用新语言
    /// </summary>
    /// <param name="context">上下文，语言会换成新的</param>
    /// <param name="language">新语言；<see langword="null"/> 即回到机器人的缺省语言</param>
    /// <returns>是否存下了；没写进库只记日志</returns>
    private async Task<bool> ChangeAsync(TelegramContext context, string? language)
    {
        var saved = await languages.SetAsync(context.Bot.Id, context.Update.ChatId, language, context.CancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            LogChangeFailed(logger, context.Bot.Name, context.Update.ChatId, saved.Error!.Code);
            return false;
        }

        context.Language = language ?? context.Bot.Language;
        return true;
    }

    /// <summary>
    /// 记下会话语言没写进库
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="bot">机器人名称</param>
    /// <param name="chatId">会话</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Telegram bot {Bot} failed to save the language of chat {ChatId}: {Code}.")]
    private static partial void LogChangeFailed(ILogger logger, string bot, long chatId, string code);
}
