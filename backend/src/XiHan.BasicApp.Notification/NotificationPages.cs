// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Pages;

namespace XiHan.BasicApp.Notification;

/// <summary>
/// 通知包的页面登记
/// </summary>
public static class NotificationPages
{
    /// <summary>
    /// 通知公告页
    /// </summary>
    public static PageDescriptor Notifications { get; } = new("notification.notifications", "/notification/notifications", "notification.notifications.title", "lucide:megaphone", 481, NotificationPermissions.NotificationsRead, directory: MenuDirectories.MessageCenter);

    /// <summary>
    /// 邮件短信记录页
    /// </summary>
    public static PageDescriptor Messages { get; } = new("notification.messages", "/notification/messages", "notification.messages.title", "lucide:send", 483, NotificationPermissions.EmailsRead, directory: MenuDirectories.MessageCenter);

    /// <summary>
    /// 消息模板页
    /// </summary>
    public static PageDescriptor Templates { get; } = new("notification.templates", "/notification/templates", "notification.templates.title", "lucide:file-code-2", 482, NotificationPermissions.TemplatesRead, directory: MenuDirectories.MessageCenter);

    /// <summary>
    /// 邮件配置页
    /// </summary>
    public static PageDescriptor EmailConfigs { get; } = new("notification.email-configs", "/notification/email-configs", "notification.email_configs.title", "lucide:mail-plus", 486, NotificationPermissions.EmailConfigsRead, directory: MenuDirectories.IntegrationCenter);

    /// <summary>
    /// 短信配置页
    /// </summary>
    public static PageDescriptor SmsConfigs { get; } = new("notification.sms-configs", "/notification/sms-configs", "notification.sms_configs.title", "lucide:message-square-code", 488, NotificationPermissions.SmsConfigsRead, directory: MenuDirectories.IntegrationCenter);

    /// <summary>
    /// 机器人配置页
    /// </summary>
    public static PageDescriptor BotConfigs { get; } = new("notification.bot-configs", "/notification/bot-configs", "notification.bot_configs.title", "lucide:bot", 489, NotificationPermissions.BotConfigsRead, directory: MenuDirectories.PushService);

    /// <summary>
    /// Telegram 机器人页（平台）
    /// </summary>
    public static PageDescriptor TelegramBots { get; } = new("notification.telegram-bots", "/notification/telegram-bots", "notification.telegram_bots.title", "lucide:bot-message-square", 490, NotificationPermissions.TelegramBotsRead, directory: MenuDirectories.PushService);

    /// <summary>
    /// Telegram 群绑定页（两侧各管自己的）
    /// </summary>
    public static PageDescriptor TelegramChatBindings { get; } = new("notification.telegram-chat-bindings", "/notification/telegram-chat-bindings", "notification.telegram_chat_bindings.title", "lucide:link", 491, NotificationPermissions.TelegramChatBindingsRead, directory: MenuDirectories.PushService);

    /// <summary>
    /// Telegram 中转页（平台）
    /// </summary>
    public static PageDescriptor TelegramRelayRules { get; } = new("notification.telegram-relay-rules", "/notification/telegram-relay-rules", "notification.telegram_relay_rules.title", "lucide:arrow-left-right", 492, NotificationPermissions.TelegramRelayRulesRead, directory: MenuDirectories.PushService);

    /// <summary>
    /// 我的消息页（本人的收件箱）
    /// </summary>
    /// <remarks>
    /// 登录即可，不设权限
    /// </remarks>
    public static PageDescriptor Inbox { get; } = new("notification.inbox", "/notification/inbox", "notification.inbox.title", "lucide:inbox", 480, directory: MenuDirectories.MessageCenter);

    /// <summary>
    /// 本包全部页面
    /// </summary>
    public static IReadOnlyList<PageDescriptor> All { get; } = [Notifications, Messages, Templates, EmailConfigs, SmsConfigs, BotConfigs, TelegramBots, TelegramChatBindings, TelegramRelayRules, Inbox];
}
