// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// <see cref="IInboxDelivery"/> 的实现
/// </summary>
/// <remarks>
/// 待办提醒与账号通知：在调用所在的一侧建一条指定用户的系统投递（纯文本、普通优先级，不进通知公告管理）并立即发布，实时推送在提交之后发出（<see cref="NotificationService.PublishAsync"/>）
/// 待办与系统提醒按收件人的站内偏好过滤；账号安全不看偏好。要求一并发邮件、短信的，通道可用时加上那个渠道（按收件人对应渠道的偏好筛），不可用只走站内
/// </remarks>
/// <param name="notifications">通知域服务</param>
/// <param name="sender">邮件与短信发送</param>
public sealed class InboxDelivery(NotificationService notifications, IMessageSender sender) : IInboxDelivery
{
    /// <inheritdoc />
    public async Task<Result<int>> DeliverAsync(InvocationContext context, InboxMessage message)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(message);
        // 去掉空 ID 与重复，没有人可发就不建通知
        var recipients = message.UserIds.Where(static id => id != Guid.Empty).Distinct().ToList();
        if (recipients.Count == 0)
        {
            return 0;
        }

        // 站内必发；要求一并发邮件、短信的，通道可用才加上，不可用不算失败
        var security = message.Kind == InboxMessageKind.Security;
        var channels = MessageChannels.InApp;
        if (message.AlsoEmail && await sender.CanSendAsync(context, MessageKind.Email, NotificationService.EmailTemplate).ConfigureAwait(false))
        {
            channels |= MessageChannels.Email;
        }

        if (message.AlsoSms && await sender.CanSendAsync(context, MessageKind.Sms, NotificationService.SmsTemplate).ConfigureAwait(false))
        {
            channels |= MessageChannels.Sms;
        }
        var draft = new NotificationDraft(
            message.Title,
            message.Content,
            NotificationContentFormat.Text,
            message.Kind switch
            {
                InboxMessageKind.Security => NotificationType.Security,
                InboxMessageKind.System => NotificationType.System,
                _ => NotificationType.Todo,
            },
            NotificationPriority.Normal,
            NotificationTargetType.User,
            recipients,
            Icon: null,
            message.Link,
            message.BusinessType,
            message.BusinessId,
            NeedConfirm: false,
            IsMandatory: false,
            IsBanner: false,
            IsPopup: false,
            StartsAt: null,
            ExpiresAt: null,
            Remark: null,
            channels);
        // 建一条系统投递并当场发布；账号安全不看站内偏好
        var created = await notifications.CreateAsync(context, draft, system: true).ConfigureAwait(false);
        return created.TryGetValue(out var notification)
            ? await notifications.PublishAsync(context, notification, ignorePreferences: security).ConfigureAwait(false)
            : created.Error!;
    }
}
