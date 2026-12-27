// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Notification;

/// <summary>
/// 通知包的消息键：操作说明与错误文案，十种区域文件在 <c>Localization/</c>
/// </summary>
public static class NotificationMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.notification";

    /// <summary>
    /// 操作 <c>notifications.list</c> 的说明
    /// </summary>
    public const string ListNotificationsDescription = "notifications.list.description";

    /// <summary>
    /// 操作 <c>notifications.get</c> 的说明
    /// </summary>
    public const string GetNotificationDescription = "notifications.get.description";

    /// <summary>
    /// 操作 <c>notifications.create</c> 的说明
    /// </summary>
    public const string CreateNotificationDescription = "notifications.create.description";

    /// <summary>
    /// 操作 <c>notifications.update</c> 的说明
    /// </summary>
    public const string UpdateNotificationDescription = "notifications.update.description";

    /// <summary>
    /// 操作 <c>notifications.delete</c> 的说明
    /// </summary>
    public const string DeleteNotificationsDescription = "notifications.delete.description";

    /// <summary>
    /// 操作 <c>notifications.publish</c> 的说明
    /// </summary>
    public const string PublishNotificationDescription = "notifications.publish.description";

    /// <summary>
    /// 操作 <c>notifications.remind</c> 的说明
    /// </summary>
    public const string RemindNotificationDescription = "notifications.remind.description";

    /// <summary>
    /// 操作 <c>notifications.read-stats</c> 的说明
    /// </summary>
    public const string NotificationReadStatsDescription = "notifications.read_stats.description";

    /// <summary>
    /// 操作 <c>notifications.recipients</c> 的说明
    /// </summary>
    public const string ListNotificationRecipientsDescription = "notifications.recipients.description";

    /// <summary>
    /// 操作 <c>notifications.tenant-deliveries</c> 的说明
    /// </summary>
    public const string ListNotificationTenantDeliveriesDescription = "notifications.tenant_deliveries.description";

    /// <summary>
    /// 操作 <c>notifications.redeliver</c> 的说明
    /// </summary>
    public const string RedeliverNotificationDescription = "notifications.redeliver.description";

    /// <summary>
    /// 操作 <c>inbox.list</c> 的说明
    /// </summary>
    public const string ListInboxDescription = "inbox.list.description";

    /// <summary>
    /// 操作 <c>inbox.banners</c> 的说明
    /// </summary>
    public const string ListInboxBannersDescription = "inbox.banners.description";

    /// <summary>
    /// 操作 <c>inbox.popups</c> 的说明
    /// </summary>
    public const string ListInboxPopupsDescription = "inbox.popups.description";

    /// <summary>
    /// 操作 <c>inbox.mandatory</c> 的说明
    /// </summary>
    public const string ListInboxMandatoryDescription = "inbox.mandatory.description";

    /// <summary>
    /// 操作 <c>inbox.mark-read</c> 的说明
    /// </summary>
    public const string MarkInboxReadDescription = "inbox.mark_read.description";

    /// <summary>
    /// 操作 <c>inbox.mark-all-read</c> 的说明
    /// </summary>
    public const string MarkInboxAllReadDescription = "inbox.mark_all_read.description";

    /// <summary>
    /// 操作 <c>inbox.confirm</c> 的说明
    /// </summary>
    public const string ConfirmInboxDescription = "inbox.confirm.description";

    /// <summary>
    /// 操作 <c>inbox.mark-popup-shown</c> 的说明
    /// </summary>
    public const string MarkInboxPopupShownDescription = "inbox.mark_popup_shown.description";

    /// <summary>
    /// 操作 <c>inbox.delete</c> 的说明
    /// </summary>
    public const string DeleteInboxDescription = "inbox.delete.description";

    /// <summary>
    /// 操作 <c>message-templates.list</c> 的说明
    /// </summary>
    public const string ListMessageTemplatesDescription = "message_templates.list.description";

    /// <summary>
    /// 操作 <c>message-templates.get</c> 的说明
    /// </summary>
    public const string GetMessageTemplateDescription = "message_templates.get.description";

    /// <summary>
    /// 操作 <c>message-templates.create</c> 的说明
    /// </summary>
    public const string CreateMessageTemplateDescription = "message_templates.create.description";

    /// <summary>
    /// 操作 <c>message-templates.update</c> 的说明
    /// </summary>
    public const string UpdateMessageTemplateDescription = "message_templates.update.description";

    /// <summary>
    /// 操作 <c>message-templates.delete</c> 的说明
    /// </summary>
    public const string DeleteMessageTemplatesDescription = "message_templates.delete.description";

    /// <summary>
    /// 操作 <c>email-configs.list</c> 的说明
    /// </summary>
    public const string ListEmailConfigsDescription = "email_configs.list.description";

    /// <summary>
    /// 操作 <c>email-configs.get</c> 的说明
    /// </summary>
    public const string GetEmailConfigDescription = "email_configs.get.description";

    /// <summary>
    /// 操作 <c>email-configs.create</c> 的说明
    /// </summary>
    public const string CreateEmailConfigDescription = "email_configs.create.description";

    /// <summary>
    /// 操作 <c>email-configs.update</c> 的说明
    /// </summary>
    public const string UpdateEmailConfigDescription = "email_configs.update.description";

    /// <summary>
    /// 操作 <c>email-configs.set-default</c> 的说明
    /// </summary>
    public const string SetDefaultEmailConfigDescription = "email_configs.set_default.description";

    /// <summary>
    /// 操作 <c>email-configs.delete</c> 的说明
    /// </summary>
    public const string DeleteEmailConfigsDescription = "email_configs.delete.description";

    /// <summary>
    /// 操作 <c>sms-configs.list</c> 的说明
    /// </summary>
    public const string ListSmsConfigsDescription = "sms_configs.list.description";

    /// <summary>
    /// 操作 <c>sms-configs.get</c> 的说明
    /// </summary>
    public const string GetSmsConfigDescription = "sms_configs.get.description";

    /// <summary>
    /// 操作 <c>sms-configs.create</c> 的说明
    /// </summary>
    public const string CreateSmsConfigDescription = "sms_configs.create.description";

    /// <summary>
    /// 操作 <c>sms-configs.update</c> 的说明
    /// </summary>
    public const string UpdateSmsConfigDescription = "sms_configs.update.description";

    /// <summary>
    /// 操作 <c>sms-configs.set-default</c> 的说明
    /// </summary>
    public const string SetDefaultSmsConfigDescription = "sms_configs.set_default.description";

    /// <summary>
    /// 操作 <c>sms-configs.delete</c> 的说明
    /// </summary>
    public const string DeleteSmsConfigsDescription = "sms_configs.delete.description";

    /// <summary>
    /// 操作 <c>emails.list</c> 的说明
    /// </summary>
    public const string ListEmailsDescription = "emails.list.description";

    /// <summary>
    /// 操作 <c>emails.get</c> 的说明
    /// </summary>
    public const string GetEmailDescription = "emails.get.description";

    /// <summary>
    /// 操作 <c>emails.resend</c> 的说明
    /// </summary>
    public const string ResendEmailsDescription = "emails.resend.description";

    /// <summary>
    /// 操作 <c>emails.cancel</c> 的说明
    /// </summary>
    public const string CancelEmailsDescription = "emails.cancel.description";

    /// <summary>
    /// 操作 <c>emails.delete</c> 的说明
    /// </summary>
    public const string DeleteEmailsDescription = "emails.delete.description";

    /// <summary>
    /// 操作 <c>sms.list</c> 的说明
    /// </summary>
    public const string ListSmsDescription = "sms.list.description";

    /// <summary>
    /// 操作 <c>sms.get</c> 的说明
    /// </summary>
    public const string GetSmsDescription = "sms.get.description";

    /// <summary>
    /// 操作 <c>sms.resend</c> 的说明
    /// </summary>
    public const string ResendSmsDescription = "sms.resend.description";

    /// <summary>
    /// 操作 <c>sms.cancel</c> 的说明
    /// </summary>
    public const string CancelSmsDescription = "sms.cancel.description";

    /// <summary>
    /// 操作 <c>sms.delete</c> 的说明
    /// </summary>
    public const string DeleteSmsDescription = "sms.delete.description";

    /// <summary>
    /// 操作 <c>bot-configs.list</c> 的说明
    /// </summary>
    public const string ListBotConfigsDescription = "bot_configs.list.description";

    /// <summary>
    /// 操作 <c>bot-configs.get</c> 的说明
    /// </summary>
    public const string GetBotConfigDescription = "bot_configs.get.description";

    /// <summary>
    /// 操作 <c>bot-configs.create</c> 的说明
    /// </summary>
    public const string CreateBotConfigDescription = "bot_configs.create.description";

    /// <summary>
    /// 操作 <c>bot-configs.update</c> 的说明
    /// </summary>
    public const string UpdateBotConfigDescription = "bot_configs.update.description";

    /// <summary>
    /// 操作 <c>bot-configs.set-default</c> 的说明
    /// </summary>
    public const string SetDefaultBotConfigDescription = "bot_configs.set_default.description";

    /// <summary>
    /// 操作 <c>bot-configs.delete</c> 的说明
    /// </summary>
    public const string DeleteBotConfigsDescription = "bot_configs.delete.description";

    /// <summary>
    /// 操作 <c>telegram-bots.list</c> 的说明
    /// </summary>
    public const string ListTelegramBotsDescription = "telegram_bots.list.description";

    /// <summary>
    /// 操作 <c>telegram-bots.get</c> 的说明
    /// </summary>
    public const string GetTelegramBotDescription = "telegram_bots.get.description";

    /// <summary>
    /// 操作 <c>telegram-bots.options</c> 的说明
    /// </summary>
    public const string GetTelegramBotOptionsDescription = "telegram_bots.options.description";

    /// <summary>
    /// 操作 <c>telegram-bots.create</c> 的说明
    /// </summary>
    public const string CreateTelegramBotDescription = "telegram_bots.create.description";

    /// <summary>
    /// 操作 <c>telegram-bots.update</c> 的说明
    /// </summary>
    public const string UpdateTelegramBotDescription = "telegram_bots.update.description";

    /// <summary>
    /// 操作 <c>telegram-bots.delete</c> 的说明
    /// </summary>
    public const string DeleteTelegramBotsDescription = "telegram_bots.delete.description";

    /// <summary>
    /// 操作 <c>telegram-chat-bindings.list</c> 的说明
    /// </summary>
    public const string ListTelegramChatBindingsDescription = "telegram_chat_bindings.list.description";

    /// <summary>
    /// 操作 <c>telegram-chat-bindings.create</c> 的说明
    /// </summary>
    public const string CreateTelegramChatBindingDescription = "telegram_chat_bindings.create.description";

    /// <summary>
    /// 操作 <c>telegram-chat-bindings.confirm</c> 的说明
    /// </summary>
    public const string ConfirmTelegramChatBindingsDescription = "telegram_chat_bindings.confirm.description";

    /// <summary>
    /// 操作 <c>telegram-chat-bindings.delete</c> 的说明
    /// </summary>
    public const string DeleteTelegramChatBindingsDescription = "telegram_chat_bindings.delete.description";

    /// <summary>
    /// 操作 <c>telegram-chat-bindings.options</c> 的说明
    /// </summary>
    public const string TelegramChatBindingOptionsDescription = "telegram_chat_bindings.options.description";

    /// <summary>
    /// 操作 <c>telegram-chat-bindings.owners</c> 的说明
    /// </summary>
    public const string SearchTelegramChatBindingOwnersDescription = "telegram_chat_bindings.owners.description";

    /// <summary>
    /// 通知不存在（或不在当前一侧）
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string NotificationNotFound = "notification.notification.not_found";

    /// <summary>
    /// 收件箱里没有这一条（或不是本人的）
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string InboxItemNotFound = "notification.inbox.not_found";

    /// <summary>
    /// 通知已经发布，不能再改或重复发布
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>、<c>title</c>
    /// </remarks>
    public const string AlreadyPublished = "notification.notification.published";

    /// <summary>
    /// 通知还没发布（提醒与接收人只对已发布的）
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>、<c>title</c>
    /// </remarks>
    public const string NotPublished = "notification.notification.not_published";

    /// <summary>
    /// 目标为角色、部门或用户时至少要指定一个
    /// </summary>
    /// <remarks>
    /// 参数 <c>targetType</c>
    /// </remarks>
    public const string TargetsRequired = "notification.target.required";

    /// <summary>
    /// 平台一侧没有部门，不能按部门投递
    /// </summary>
    public const string DepartmentNeedsTenant = "notification.target.department_platform";

    /// <summary>
    /// 到期时间须晚于可见起始时间
    /// </summary>
    public const string WindowInvalid = "notification.window.invalid";

    /// <summary>
    /// 按目标解析不出任何正常的接收人，不能发布
    /// </summary>
    public const string NoRecipients = "notification.recipients.none";

    /// <summary>
    /// Telegram 平台设置的 JSON 写错了
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>、<c>detail</c>
    /// </remarks>
    public const string TelegramSettingsInvalid = "notification.telegram.settings_invalid";

    /// <summary>
    /// Telegram 推来的报文不是合法的 Update
    /// </summary>
    public const string TelegramUpdateInvalid = "notification.telegram.update_invalid";

    /// <summary>
    /// 收到 Update 的机器人没在运行
    /// </summary>
    /// <remarks>
    /// 参数 <c>bot</c>
    /// </remarks>
    public const string TelegramBotNotRunning = "notification.telegram.bot_not_running";

    /// <summary>
    /// Telegram 机器人不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string TelegramBotNotFound = "notification.telegram_bot.not_found";

    /// <summary>
    /// 已有这个名称的 Telegram 机器人
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string TelegramBotNameTaken = "notification.telegram_bot.name_taken";

    /// <summary>
    /// 令牌须形如「数字:字符串」（BotFather 给的）
    /// </summary>
    public const string TelegramTokenInvalid = "notification.telegram_bot.token_invalid";

    /// <summary>
    /// ID 列表里有不是整数的项
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>、<c>item</c>
    /// </remarks>
    public const string TelegramIdsInvalid = "notification.telegram_bot.ids_invalid";

    /// <summary>
    /// 命令名只能是小写字母、数字与下划线，最长 32
    /// </summary>
    /// <remarks>
    /// 参数 <c>item</c>
    /// </remarks>
    public const string TelegramCommandsInvalid = "notification.telegram_bot.commands_invalid";

    /// <summary>
    /// 没有登记这类绑定主体
    /// </summary>
    /// <remarks>
    /// 参数 <c>kind</c>
    /// </remarks>
    public const string TelegramBindingOwnerKindNotFound = "notification.telegram_binding.owner_kind_not_found";

    /// <summary>
    /// 当前一侧没有这个绑定主体
    /// </summary>
    /// <remarks>
    /// 参数 <c>kind</c>、<c>key</c>
    /// </remarks>
    public const string TelegramBindingOwnerNotFound = "notification.telegram_binding.owner_not_found";

    /// <summary>
    /// Telegram 群绑定不存在（或不在当前一侧）
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string TelegramChatBindingNotFound = "notification.telegram_binding.not_found";

    /// <summary>
    /// 只有待确认的群绑定能确认
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string TelegramChatBindingNotAwaiting = "notification.telegram_binding.not_awaiting";

    /// <summary>
    /// 这个群在这个机器人里已有生效的绑定
    /// </summary>
    /// <remarks>
    /// 参数 <c>chat</c>
    /// </remarks>
    public const string TelegramChatAlreadyBound = "notification.telegram_binding.chat_taken";

    /// <summary>
    /// 机器人配置不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string BotConfigNotFound = "notification.bot_config.not_found";

    /// <summary>
    /// Webhook 地址须是所选服务商的官方 https 地址
    /// </summary>
    /// <remarks>
    /// 参数 <c>url</c>
    /// </remarks>
    public const string BotWebhookInvalid = "notification.bot_config.webhook_invalid";

    /// <summary>
    /// 机器人的 Webhook 地址解不开（密钥环变了，或库里是没加密的旧值）
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string BotWebhookUnreadable = "notification.bot_config.webhook_unreadable";

    /// <summary>
    /// 消息模板不存在（或不在当前一侧）
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string TemplateNotFound = "notification.template.not_found";

    /// <summary>
    /// 平台的模板只能在平台维护
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>、<c>name</c>（模板名）
    /// </remarks>
    public const string TemplateOtherSide = "notification.template.other_side";

    /// <summary>
    /// 邮件配置不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string EmailConfigNotFound = "notification.email_config.not_found";

    /// <summary>
    /// 短信配置不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SmsConfigNotFound = "notification.sms_config.not_found";

    /// <summary>
    /// 邮件发送记录不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string EmailRecordNotFound = "notification.email.not_found";

    /// <summary>
    /// 短信发送记录不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SmsRecordNotFound = "notification.sms.not_found";

    /// <summary>
    /// 同一侧、同一渠道里已有这个编码的模板
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string TemplateCodeTaken = "notification.template.code_taken";

    /// <summary>
    /// 机器人渠道已有这个编码与语言的模板
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>、<c>language</c>
    /// </remarks>
    public const string TemplateLanguageTaken = "notification.template.language_taken";

    /// <summary>
    /// 本侧已有这个编码的配置
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string ConfigCodeTaken = "notification.config.code_taken";

    /// <summary>
    /// 缺省配置须启用，不能停用或删除
    /// </summary>
    /// <remarks>
    /// 停用的配置不能设为缺省；参数 <c>code</c>
    /// </remarks>
    public const string DefaultConfigLocked = "notification.config.default_locked";

    /// <summary>
    /// 记录正在排队或发送中
    /// </summary>
    public const string RecordBusy = "notification.record.busy";

    /// <summary>
    /// 只有排队中的记录能取消
    /// </summary>
    public const string RecordNotPending = "notification.record.not_pending";

    /// <summary>
    /// 验证码记录不能重发
    /// </summary>
    /// <remarks>
    /// 批量结果的逐项错误码 <c>NOTIFICATION_CONFLICT_009</c> 的文案
    /// </remarks>
    public const string RecordNotResendable = "notification.record.not_resendable";

    /// <summary>
    /// 模板语法错误或渲染失败
    /// </summary>
    /// <remarks>
    /// 参数 <c>detail</c>
    /// </remarks>
    public const string TemplateInvalid = "notification.template.invalid";

    /// <summary>
    /// 邮件地址格式不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>address</c>
    /// </remarks>
    public const string EmailAddressInvalid = "notification.email.address_invalid";

    /// <summary>
    /// 模板映射须是字符串到字符串的 JSON 对象
    /// </summary>
    public const string TemplateMapInvalid = "notification.sms_config.template_map_invalid";

    /// <summary>
    /// 投递渠道须包含站内信
    /// </summary>
    public const string ChannelsInvalid = "notification.channels.invalid";

    /// <summary>
    /// 当前一侧与平台都没有启用的这个模板
    /// </summary>
    /// <remarks>
    /// 参数 <c>code</c>
    /// </remarks>
    public const string TemplateMissing = "notification.template.missing";

    /// <summary>
    /// 当前一侧与平台都没有启用的缺省配置
    /// </summary>
    /// <remarks>
    /// 参数 <c>kind</c>
    /// </remarks>
    public const string ChannelUnavailable = "notification.channel.unavailable";

    /// <summary>
    /// 改了通道的地址要重新填写密钥
    /// </summary>
    public const string ChannelSecretRequired = "notification.channel.secret_required";

    /// <summary>
    /// 标题不能只有空白
    /// </summary>
    public const string TitleBlank = "notification.notification.title_blank";

    /// <summary>
    /// 建好即发布需要发布权限
    /// </summary>
    /// <remarks>
    /// 权限码 <c>notification.notifications.publish</c>
    /// </remarks>
    public const string PublishDenied = "notification.notification.publish_denied";

    /// <summary>
    /// 发布进度：进行中
    /// </summary>
    public const string PublishProgressRunning = "notification.notification.publish_progress_running";

    /// <summary>
    /// 发布进度：成功
    /// </summary>
    public const string PublishProgressSucceeded = "notification.notification.publish_progress_succeeded";

    /// <summary>
    /// 发布进度：成功的副文本（{count}）
    /// </summary>
    public const string PublishProgressSucceededDetail = "notification.notification.publish_progress_succeeded_detail";

    /// <summary>
    /// 投给租户的发布成功的进度说明
    /// </summary>
    /// <remarks>
    /// 参数 <c>count</c>（排队投递的租户数）
    /// </remarks>
    public const string PublishProgressQueuedDetail = "notification.notification.publish_progress_queued_detail";

    /// <summary>
    /// 发布进度：失败
    /// </summary>
    public const string PublishProgressFailed = "notification.notification.publish_progress_failed";

    /// <summary>
    /// 没有装解析这类目标的包
    /// </summary>
    /// <remarks>
    /// 参数 <c>targetType</c>
    /// </remarks>
    public const string RecipientSourceMissing = "notification.recipients.source_missing";

    /// <summary>
    /// 不支持该筛选
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>、<c>operator</c>
    /// </remarks>
    public const string FilterUnsupported = "notification.query.filter_unsupported";

    /// <summary>
    /// 不支持按该字段排序
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string SortUnsupported = "notification.query.sort_unsupported";

    /// <summary>
    /// 发送记录保留天数的参数值不合法
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string RetentionInvalid = "notification.retention.invalid";

    /// <summary>
    /// 作业 <c>notification.messages.cleanup</c> 的显示名
    /// </summary>
    public const string RetentionJobTitle = "jobs.notification.messages.cleanup.title";

    /// <summary>
    /// 作业 <c>notification.messages.cleanup</c> 的说明
    /// </summary>
    public const string RetentionJobDescription = "jobs.notification.messages.cleanup.description";

    /// <summary>
    /// 投给租户的目标只能在平台一侧用
    /// </summary>
    public const string TenantTargetPlatformOnly = "notification.broadcast.platform_only";

    /// <summary>
    /// 投给租户的通知不能走机器人渠道
    /// </summary>
    public const string TenantTargetBotChannel = "notification.broadcast.bot_channel";

    /// <summary>
    /// 指定的套餐或租户不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>ids</c>
    /// </remarks>
    public const string TenantTargetsUnknown = "notification.broadcast.targets_unknown";

    /// <summary>
    /// 不是投给租户的通知
    /// </summary>
    /// <remarks>
    /// 参数 <c>title</c>
    /// </remarks>
    public const string NotTenantBroadcast = "notification.broadcast.not_broadcast";

    /// <summary>
    /// 投给租户的通知不在平台这边逐人提醒、列接收人
    /// </summary>
    /// <remarks>
    /// 参数 <c>title</c>
    /// </remarks>
    public const string BroadcastPerTenant = "notification.broadcast.per_tenant";

    /// <summary>
    /// 投给租户的通知要另有群发权限
    /// </summary>
    public const string BroadcastDenied = "notification.broadcast.denied";

    /// <summary>
    /// 没有租户目录
    /// </summary>
    public const string TenantDirectoryMissing = "notification.broadcast.directory_missing";

    /// <summary>
    /// 投递作业 <c>notification.broadcasts.deliver</c> 的显示名
    /// </summary>
    public const string BroadcastDeliveryJobTitle = "jobs.notification.broadcasts.deliver.title";

    /// <summary>
    /// 投递作业 <c>notification.broadcasts.deliver</c> 的说明
    /// </summary>
    public const string BroadcastDeliveryJobDescription = "jobs.notification.broadcasts.deliver.description";

    /// <summary>
    /// 统计作业 <c>notification.broadcasts.stats</c> 的显示名
    /// </summary>
    public const string BroadcastStatsJobTitle = "jobs.notification.broadcasts.stats.title";

    /// <summary>
    /// 统计作业 <c>notification.broadcasts.stats</c> 的说明
    /// </summary>
    public const string BroadcastStatsJobDescription = "jobs.notification.broadcasts.stats.description";

    /// <summary>
    /// 机器人消息上打开通知链接的按钮
    /// </summary>
    public const string BotButtonDetails = "notification.bot.button_details";

    /// <summary>
    /// 机器人对 <c>/start</c> 的回复
    /// </summary>
    /// <remarks>
    /// 参数 <c>bot</c>（机器人用户名）
    /// </remarks>
    public const string TelegramStart = "notification.telegram.start";

    /// <summary>
    /// 机器人对 <c>/help</c> 的回复的标题
    /// </summary>
    public const string TelegramHelpTitle = "notification.telegram.help_title";

    /// <summary>
    /// 机器人对 <c>/myid</c> 的回复
    /// </summary>
    /// <remarks>
    /// 参数 <c>chatId</c>、<c>userId</c>；按 Markdown 发出
    /// </remarks>
    public const string TelegramMyId = "notification.telegram.my_id";

    /// <summary>
    /// 命令不在机器人的命令白名单里
    /// </summary>
    public const string TelegramCommandDisabled = "notification.telegram.command_disabled";

    /// <summary>
    /// 命令只给机器人的管理员
    /// </summary>
    public const string TelegramCommandAdminOnly = "notification.telegram.command_admin_only";

    /// <summary>
    /// 按钮只给机器人的管理员
    /// </summary>
    public const string TelegramCallbackAdminOnly = "notification.telegram.callback_admin_only";

    /// <summary>
    /// 没有处理器接手时的兜底回复
    /// </summary>
    public const string TelegramFallback = "notification.telegram.fallback";

    /// <summary>
    /// 处理消息时出错
    /// </summary>
    public const string TelegramInternalError = "notification.telegram.internal_error";

    /// <summary>
    /// 消息最终没发出去时私发给管理员的告警标题
    /// </summary>
    public const string TelegramSendFailed = "notification.telegram.send_failed";

    /// <summary>
    /// 命令菜单里 <c>/start</c> 的说明
    /// </summary>
    public const string TelegramStartDescription = "notification.telegram.start_description";

    /// <summary>
    /// 命令菜单里 <c>/help</c> 的说明
    /// </summary>
    public const string TelegramHelpDescription = "notification.telegram.help_description";

    /// <summary>
    /// 命令菜单里 <c>/myid</c> 的说明
    /// </summary>
    public const string TelegramMyIdDescription = "notification.telegram.my_id_description";

    /// <summary>
    /// 命令菜单里 <c>/bind</c> 的说明
    /// </summary>
    public const string TelegramBindDescription = "notification.telegram.bind_description";

    /// <summary>
    /// 命令菜单里 <c>/language</c> 的说明
    /// </summary>
    public const string TelegramLanguageDescription = "notification.telegram.language_description";

    /// <summary>
    /// <c>/bind</c> 没带绑定码
    /// </summary>
    public const string TelegramBindUsage = "notification.telegram.bind_usage";

    /// <summary>
    /// <c>/bind</c> 不是在群里发的
    /// </summary>
    public const string TelegramBindGroupOnly = "notification.telegram.bind_group_only";

    /// <summary>
    /// <c>/bind</c> 已记下、等管理员确认
    /// </summary>
    public const string TelegramBindRequested = "notification.telegram.bind_requested";

    /// <summary>
    /// 管理员确认了绑定
    /// </summary>
    /// <remarks>
    /// 发到绑定的群里，按 Markdown 发出
    /// </remarks>
    public const string TelegramBindConfirmed = "notification.telegram.bind_confirmed";

    /// <summary>
    /// 管理员解除了已生效的绑定
    /// </summary>
    /// <remarks>
    /// 发到原来绑定的群里，按 Markdown 发出
    /// </remarks>
    public const string TelegramBindRemoved = "notification.telegram.bind_removed";

    /// <summary>
    /// 管理员没有确认、直接取消了绑定请求
    /// </summary>
    /// <remarks>
    /// 发到提交请求的群里，按 Markdown 发出
    /// </remarks>
    public const string TelegramBindCancelled = "notification.telegram.bind_cancelled";

    /// <summary>
    /// 绑定码不对、用过或过期
    /// </summary>
    public const string TelegramBindCodeInvalid = "notification.telegram.bind_code_invalid";

    /// <summary>
    /// 本群已有待确认或已生效的绑定
    /// </summary>
    public const string TelegramBindChatTaken = "notification.telegram.bind_chat_taken";

    /// <summary>
    /// 机器人对不带参数的 <c>/language</c> 的回复
    /// </summary>
    /// <remarks>
    /// 参数 <c>language</c>（语言的本地名称）；按 Markdown 发出，带参数的命令写进反引号里
    /// </remarks>
    public const string TelegramLanguageCurrent = "notification.telegram.language_current";

    /// <summary>
    /// 会话的语言换好了
    /// </summary>
    /// <remarks>
    /// 参数 <c>language</c>（语言的本地名称）
    /// </remarks>
    public const string TelegramLanguageChanged = "notification.telegram.language_changed";

    /// <summary>
    /// <c>/language</c> 带的语言认不出
    /// </summary>
    /// <remarks>
    /// 参数 <c>language</c>（发来的写法）；按 Markdown 发出，带参数的命令写进反引号里
    /// </remarks>
    public const string TelegramLanguageUnknown = "notification.telegram.language_unknown";

    /// <summary>
    /// 按钮对应的消息记录、模板或动作已经没有了
    /// </summary>
    public const string TelegramButtonExpired = "notification.telegram.button_expired";

    /// <summary>
    /// 消息上的动作已被处理过
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>（处理人）
    /// </remarks>
    public const string TelegramButtonHandled = "notification.telegram.button_handled";

    /// <summary>
    /// 动作做完后回到群里的结果
    /// </summary>
    /// <remarks>
    /// 参数 <c>result</c>、<c>name</c>（处理人）；按 Markdown 发出
    /// </remarks>
    public const string TelegramButtonDone = "notification.telegram.button_done";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(NotificationMessages)));

    /// <summary>
    /// 本包的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
