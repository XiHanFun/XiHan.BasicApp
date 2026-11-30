// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;

namespace XiHan.BasicApp.OpenPlatform.Operations.WebhookDeliveries;

/// <summary>
/// Webhook 投递列表项
/// </summary>
/// <remarks>
/// 不含请求体与响应体，详情才有
/// </remarks>
/// <param name="Id">投递 ID</param>
/// <param name="SubscriptionId">订阅 ID</param>
/// <param name="SubscriptionName">订阅名称（订阅删了也照样显示）</param>
/// <param name="EventId">事件 ID</param>
/// <param name="EventType">事件类型</param>
/// <param name="TargetUrl">目标地址</param>
/// <param name="BusinessKey">业务键</param>
/// <param name="Status">状态</param>
/// <param name="Attempts">已尝试次数</param>
/// <param name="NextAt">下一次尝试的时间；等待中才有</param>
/// <param name="LastAttemptAt">最近一次尝试的时间</param>
/// <param name="ResponseStatus">最近一次响应的状态码</param>
/// <param name="ElapsedMs">最近一次尝试的耗时（毫秒）</param>
/// <param name="Failure">最近一次失败的原因；成功为空</param>
/// <param name="ErrorMessage">最近一次失败的说明（异常信息）</param>
/// <param name="RedeliveryOf">重推自哪条投递</param>
/// <param name="CreatedAt">入队时间</param>
public sealed record WebhookDeliveryResponse(
    Guid Id,
    Guid SubscriptionId,
    string? SubscriptionName,
    string EventId,
    string EventType,
    string TargetUrl,
    string? BusinessKey,
    WebhookDeliveryStatus Status,
    int Attempts,
    DateTimeOffset? NextAt,
    DateTimeOffset? LastAttemptAt,
    int? ResponseStatus,
    int? ElapsedMs,
    WebhookDeliveryFailure? Failure,
    string? ErrorMessage,
    Guid? RedeliveryOf,
    DateTimeOffset CreatedAt)
{
    /// <summary>
    /// 从表行投影
    /// </summary>
    /// <param name="row">表行</param>
    /// <param name="subscriptionName">订阅名称</param>
    public static WebhookDeliveryResponse From(SysWebhookDelivery row, string? subscriptionName)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new WebhookDeliveryResponse(
            row.Id,
            row.SubscriptionId,
            subscriptionName,
            row.EventId,
            row.EventType,
            row.TargetUrl,
            row.BusinessKey,
            row.Status,
            row.Attempts,
            row.NextAt,
            row.LastAttemptAt,
            row.ResponseStatus,
            row.ElapsedMs,
            row.Failure,
            row.ErrorMessage,
            row.RedeliveryOf,
            new DateTimeOffset(DateTime.SpecifyKind(row.CreatedAt, DateTimeKind.Utc)));
    }
}

/// <summary>
/// Webhook 投递详情
/// </summary>
/// <param name="Id">投递 ID</param>
/// <param name="SubscriptionId">订阅 ID</param>
/// <param name="SubscriptionName">订阅名称</param>
/// <param name="EventId">事件 ID</param>
/// <param name="EventType">事件类型</param>
/// <param name="TargetUrl">目标地址</param>
/// <param name="BusinessKey">业务键</param>
/// <param name="Status">状态</param>
/// <param name="Attempts">已尝试次数</param>
/// <param name="NextAt">下一次尝试的时间</param>
/// <param name="LastAttemptAt">最近一次尝试的时间</param>
/// <param name="ResponseStatus">最近一次响应的状态码</param>
/// <param name="ElapsedMs">最近一次尝试的耗时（毫秒）</param>
/// <param name="Failure">最近一次失败的原因</param>
/// <param name="ErrorMessage">最近一次失败的说明</param>
/// <param name="RedeliveryOf">重推自哪条投递</param>
/// <param name="CreatedAt">入队时间</param>
/// <param name="Payload">请求体（事件信封 JSON）</param>
/// <param name="ResponseBody">最近一次响应体（截断）</param>
public sealed record WebhookDeliveryDetailResponse(
    Guid Id,
    Guid SubscriptionId,
    string? SubscriptionName,
    string EventId,
    string EventType,
    string TargetUrl,
    string? BusinessKey,
    WebhookDeliveryStatus Status,
    int Attempts,
    DateTimeOffset? NextAt,
    DateTimeOffset? LastAttemptAt,
    int? ResponseStatus,
    int? ElapsedMs,
    WebhookDeliveryFailure? Failure,
    string? ErrorMessage,
    Guid? RedeliveryOf,
    DateTimeOffset CreatedAt,
    string Payload,
    string? ResponseBody)
{
    /// <summary>
    /// 从表行投影
    /// </summary>
    /// <param name="row">表行</param>
    /// <param name="subscriptionName">订阅名称</param>
    public static WebhookDeliveryDetailResponse From(SysWebhookDelivery row, string? subscriptionName)
    {
        var item = WebhookDeliveryResponse.From(row, subscriptionName);
        return new WebhookDeliveryDetailResponse(
            item.Id,
            item.SubscriptionId,
            item.SubscriptionName,
            item.EventId,
            item.EventType,
            item.TargetUrl,
            item.BusinessKey,
            item.Status,
            item.Attempts,
            item.NextAt,
            item.LastAttemptAt,
            item.ResponseStatus,
            item.ElapsedMs,
            item.Failure,
            item.ErrorMessage,
            item.RedeliveryOf,
            item.CreatedAt,
            row.Payload,
            row.ResponseBody);
    }
}

/// <summary>
/// 按 ID 取一条投递的请求
/// </summary>
/// <param name="Id">投递 ID</param>
public sealed record WebhookDeliveryIdRequest(Guid Id);

/// <summary>
/// 批量重推的请求
/// </summary>
/// <param name="Ids">投递 ID，1 到 100 个</param>
public sealed record RedeliverWebhookDeliveriesRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);
