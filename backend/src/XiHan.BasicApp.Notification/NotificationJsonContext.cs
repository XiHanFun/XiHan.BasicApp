// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Notification.Operations.BotConfigs;
using XiHan.BasicApp.Notification.Operations.Inbox;
using XiHan.BasicApp.Notification.Operations.Messaging;
using XiHan.BasicApp.Notification.Operations.Notifications;
using XiHan.BasicApp.Notification.Operations.TelegramBots;
using XiHan.BasicApp.Notification.Operations.TelegramChatBindings;
using XiHan.BasicApp.Notification.Operations.TelegramRelayRules;

namespace XiHan.BasicApp.Notification;

/// <summary>
/// 通知包操作的请求 / 响应与推送载荷的序列化上下文
/// </summary>
/// <remarks>
/// 源生成；枚举按字符串
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(BatchResult))]
[JsonSerializable(typeof(List<Guid>))]
[JsonSerializable(typeof(Dictionary<string, string>))]
[JsonSerializable(typeof(List<BotButton>))]
[JsonSerializable(typeof(NotificationResponse))]
[JsonSerializable(typeof(PageResult<NotificationResponse>))]
[JsonSerializable(typeof(CreateNotificationRequest))]
[JsonSerializable(typeof(UpdateNotificationRequest))]
[JsonSerializable(typeof(NotificationIdRequest))]
[JsonSerializable(typeof(NotificationIdsRequest))]
[JsonSerializable(typeof(NotificationDeliveryResponse))]
[JsonSerializable(typeof(NotificationReadStatsResponse))]
[JsonSerializable(typeof(NotificationRecipientsRequest))]
[JsonSerializable(typeof(NotificationRecipientResponse))]
[JsonSerializable(typeof(PageResult<NotificationRecipientResponse>))]
[JsonSerializable(typeof(NotificationTenantSummary))]
[JsonSerializable(typeof(NotificationTenantDeliveriesRequest))]
[JsonSerializable(typeof(NotificationTenantDeliveryResponse))]
[JsonSerializable(typeof(PageResult<NotificationTenantDeliveryResponse>))]
[JsonSerializable(typeof(RedeliverNotificationRequest))]
[JsonSerializable(typeof(NotificationRedeliverResponse))]
[JsonSerializable(typeof(InboxItemResponse))]
[JsonSerializable(typeof(PageResult<InboxItemResponse>))]
[JsonSerializable(typeof(InboxShowcaseRequest))]
[JsonSerializable(typeof(InboxItemsResponse))]
[JsonSerializable(typeof(InboxIdRequest))]
[JsonSerializable(typeof(InboxIdsRequest))]
[JsonSerializable(typeof(MarkAllInboxReadRequest))]
[JsonSerializable(typeof(InboxCountResponse))]
[JsonSerializable(typeof(NotificationPushPayload))]
[JsonSerializable(typeof(TaskProgressPayload))]
[JsonSerializable(typeof(MessagingIdRequest))]
[JsonSerializable(typeof(MessagingIdsRequest))]
[JsonSerializable(typeof(MessageTemplateResponse))]
[JsonSerializable(typeof(List<ResolvedTemplate>))]
[JsonSerializable(typeof(PageResult<MessageTemplateResponse>))]
[JsonSerializable(typeof(CreateMessageTemplateRequest))]
[JsonSerializable(typeof(UpdateMessageTemplateRequest))]
[JsonSerializable(typeof(EmailConfigResponse))]
[JsonSerializable(typeof(PageResult<EmailConfigResponse>))]
[JsonSerializable(typeof(CreateEmailConfigRequest))]
[JsonSerializable(typeof(UpdateEmailConfigRequest))]
[JsonSerializable(typeof(SmsConfigResponse))]
[JsonSerializable(typeof(PageResult<SmsConfigResponse>))]
[JsonSerializable(typeof(CreateSmsConfigRequest))]
[JsonSerializable(typeof(UpdateSmsConfigRequest))]
[JsonSerializable(typeof(EmailRecordResponse))]
[JsonSerializable(typeof(PageResult<EmailRecordResponse>))]
[JsonSerializable(typeof(SmsRecordResponse))]
[JsonSerializable(typeof(PageResult<SmsRecordResponse>))]
[JsonSerializable(typeof(BotConfigResponse))]
[JsonSerializable(typeof(PageResult<BotConfigResponse>))]
[JsonSerializable(typeof(CreateBotConfigRequest))]
[JsonSerializable(typeof(UpdateBotConfigRequest))]
[JsonSerializable(typeof(JsonObject))]
[JsonSerializable(typeof(TelegramBotResponse))]
[JsonSerializable(typeof(PageResult<TelegramBotResponse>))]
[JsonSerializable(typeof(CreateTelegramBotRequest))]
[JsonSerializable(typeof(UpdateTelegramBotRequest))]
[JsonSerializable(typeof(TelegramBotOptionsRequest))]
[JsonSerializable(typeof(TelegramBotOptionsResponse))]
[JsonSerializable(typeof(TelegramSettings))]
[JsonSerializable(typeof(TelegramConversationState))]
[JsonSerializable(typeof(TelegramChatBinding))]
[JsonSerializable(typeof(TelegramChatBindingResponse))]
[JsonSerializable(typeof(PageResult<TelegramChatBindingResponse>))]
[JsonSerializable(typeof(CreateTelegramChatBindingRequest))]
[JsonSerializable(typeof(TelegramChatBindingCodeResponse))]
[JsonSerializable(typeof(TelegramChatBindingOptionsRequest))]
[JsonSerializable(typeof(TelegramChatBindingOptionsResponse))]
[JsonSerializable(typeof(SearchTelegramChatBindingOwnersRequest))]
[JsonSerializable(typeof(TelegramChatBindingOwnersResponse))]
[JsonSerializable(typeof(IReadOnlyList<TelegramRelayRule>))]
[JsonSerializable(typeof(TelegramRelayRuleResponse))]
[JsonSerializable(typeof(PageResult<TelegramRelayRuleResponse>))]
[JsonSerializable(typeof(CreateTelegramRelayRuleRequest))]
[JsonSerializable(typeof(UpdateTelegramRelayRuleRequest))]
[JsonSerializable(typeof(TelegramRelayRuleOptionsRequest))]
[JsonSerializable(typeof(TelegramRelayRuleOptionsResponse))]
public sealed partial class NotificationJsonContext : JsonSerializerContext;
