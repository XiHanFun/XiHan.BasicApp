// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Handlers;

/// <summary>
/// 公开事件转成出站 Webhook 投递
/// </summary>
/// <remarks>
/// 订阅 Contracts 的全部 <see cref="PublicEvents"/>（竞争消费，信封带租户），为事件所在一侧订阅了它的启用中的订阅入队；没有租户的事件（如开通租户）投给平台一侧的订阅
/// 请求体的 <c>data</c> 是事件的原样载荷，事件 ID 取消息 ID、业务键取信封的主题标识；同一条消息重投时按派生的主键跳过已入队的
/// 种子引起的事件（见 <see cref="SeedCorrelation"/>）是初始化与演示的历史，不入队
/// </remarks>
/// <param name="dispatcher">入队与排期</param>
public sealed class PublicEventWebhookRelay(WebhookDispatcher dispatcher) : IMessageHandler
{
    /// <inheritdoc />
    public async ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(delivery);
        ArgumentNullException.ThrowIfNull(context);
        // 种子写的是初始化与演示的历史，不对外推送，当作已处理
        if (SeedCorrelation.IsSeeding(context))
        {
            return Result.Success();
        }

        return await dispatcher.RelayAsync(context, delivery.Topic, delivery.Envelope).ConfigureAwait(false);
    }
}
