// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Webhooks;

/// <summary>
/// 出站 Webhook 的入队（OpenPlatform 实现）
/// </summary>
/// <remarks>
/// 业务在自己的调用里给订阅了某个事件的 Webhook 订阅入队一次投递：投递记录写在调用方的工作单元里、随业务一起提交或回滚，首次投递经延迟消息排期、提交之后才发出
/// 只匹配调用所在一侧的启用中的订阅；事件类型须是 <see cref="Events.PublicEvents"/> 里的主题，订阅也只能选它们。公开事件发生时 OpenPlatform 自己就会入队，业务不用为它们再调一次
/// 没装 OpenPlatform 即没有实现，调用方按「不发」处理
/// </remarks>
public interface IWebhookDispatcher
{
    /// <summary>
    /// 入队
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="owner">只投给谁的订阅</param>
    /// <param name="eventType">事件类型（公开事件的主题）</param>
    /// <param name="payload">事件数据，作为请求体信封的 <c>data</c></param>
    /// <param name="urlOverride">这一次改投的地址；为空即各订阅自己的地址</param>
    /// <returns>入队的投递 ID，没有匹配的订阅时为空集合</returns>
    ValueTask<Result<IReadOnlyList<Guid>>> EnqueueAsync(InvocationContext context, WebhookOwner owner, string eventType, JsonElement payload, Uri? urlOverride = null);
}

/// <summary>
/// 投递对象：调用所在一侧的哪些订阅
/// </summary>
/// <param name="UserId">只投给这个账号的订阅；为空即这一侧的全部订阅</param>
public sealed record WebhookOwner(Guid? UserId)
{
    /// <summary>
    /// 这一侧的全部订阅
    /// </summary>
    public static WebhookOwner Side { get; } = new((Guid?)null);

    /// <summary>
    /// 一个账号的订阅
    /// </summary>
    /// <param name="userId">所属账号</param>
    /// <returns>投递对象</returns>
    public static WebhookOwner User(Guid userId) => new(userId);
}
