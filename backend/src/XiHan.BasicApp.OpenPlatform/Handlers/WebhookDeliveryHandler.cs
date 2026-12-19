// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Handlers;

/// <summary>
/// 出站 Webhook 到点的一次尝试
/// </summary>
/// <remarks>
/// 订阅内部主题 <see cref="WebhookDispatcher.DeliverTopic"/>（竞争消费，信封带订阅那一侧的租户），交给 <see cref="WebhookSender"/> 发出并回写
/// 消息里的尝试次数与投递记录对不上即忽略，先后重投的只发一次，同时重投的可能各发一次、只记先写下的结果；写库或排期失败即投递失败、由代理重试
/// </remarks>
/// <param name="sender">一次尝试</param>
public sealed class WebhookDeliveryHandler(WebhookSender sender) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        var (deliveryId, attempt) = WebhookDispatcher.ReadMessage(delivery.Envelope.Data);
        return await sender.AttemptAsync(deliveryId, attempt, context).ConfigureAwait(false);
    }
}
