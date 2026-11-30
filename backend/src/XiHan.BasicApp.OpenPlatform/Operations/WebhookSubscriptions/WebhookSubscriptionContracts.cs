// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Domain.Services;

namespace XiHan.BasicApp.OpenPlatform.Operations.WebhookSubscriptions;

/// <summary>
/// 一个 Webhook 订阅（密钥不回显）
/// </summary>
/// <param name="Id">订阅 ID</param>
/// <param name="Name">名称</param>
/// <param name="Url">推送地址</param>
/// <param name="EventTypes">订阅的事件类型（公开事件的主题）</param>
/// <param name="Status">状态</param>
/// <param name="SuccessText">成功判定的约定文本；为空即响应 2xx 算成功</param>
/// <param name="FailureThreshold">自动停用的连续失败阈值</param>
/// <param name="ConsecutiveFailures">当前的连续失败次数</param>
/// <param name="UserId">所属账号</param>
/// <param name="UserName">所属账号的登录名</param>
/// <param name="AutoDisabledAt">自动停用的时间</param>
/// <param name="Remark">备注</param>
/// <param name="CreatedAt">创建时间</param>
/// <param name="ModifiedAt">修改时间</param>
public sealed record WebhookSubscriptionResponse(
    Guid Id,
    string Name,
    string Url,
    IReadOnlyList<string> EventTypes,
    WebhookSubscriptionStatus Status,
    string? SuccessText,
    int FailureThreshold,
    int ConsecutiveFailures,
    Guid UserId,
    string? UserName,
    DateTimeOffset? AutoDisabledAt,
    string? Remark,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt)
{
    /// <summary>
    /// 从实体投影
    /// </summary>
    /// <param name="subscription">订阅</param>
    /// <param name="userName">所属账号的登录名</param>
    public static WebhookSubscriptionResponse From(SysWebhookSubscription subscription, string? userName)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return new WebhookSubscriptionResponse(
            subscription.Id,
            subscription.Name,
            subscription.Url,
            WebhookSubscriptionService.EventTypesOf(subscription),
            subscription.Status,
            subscription.SuccessText,
            subscription.FailureThreshold,
            subscription.ConsecutiveFailures,
            subscription.UserId,
            userName,
            subscription.AutoDisabledAt,
            subscription.Remark,
            subscription.CreatedAt,
            subscription.ModifiedAt);
    }
}

/// <summary>
/// 新建或重置密钥后的订阅：签名密钥只在这一次返回
/// </summary>
/// <param name="Id">订阅 ID</param>
/// <param name="Secret">签名密钥明文</param>
public sealed record WebhookSubscriptionSecretResponse(Guid Id, string Secret);

/// <summary>
/// <c>webhook-subscriptions.create</c> 的请求
/// </summary>
/// <param name="Name">名称</param>
/// <param name="Url">推送地址（http / https，不带用户信息与片段）</param>
/// <param name="EventTypes">订阅的事件类型（公开事件的主题，至少一个）</param>
/// <param name="SuccessText">成功判定的约定文本；为空即响应 2xx 算成功，不为空时还要响应体包含它</param>
/// <param name="FailureThreshold">自动停用的连续失败阈值（1 到 1000）</param>
/// <param name="IsEnabled">建好即启用</param>
/// <param name="UserId">所属账号（本侧在用的账号）；为空即调用人</param>
/// <param name="Remark">备注</param>
public sealed record CreateWebhookSubscriptionRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, StringLength(2000, MinimumLength = 1)] string Url,
    [Required, MinLength(1), MaxLength(50)] IReadOnlyList<string> EventTypes,
    [StringLength(256)] string? SuccessText,
    [Range(1, 1000)] int FailureThreshold,
    bool IsEnabled,
    Guid? UserId,
    [StringLength(500)] string? Remark)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    public WebhookSubscriptionDraft ToDraft() => new(Name, Url, EventTypes, SuccessText, FailureThreshold, Remark);
}

/// <summary>
/// <c>webhook-subscriptions.update</c> 的请求（整体覆盖内容，状态与密钥不变）
/// </summary>
/// <param name="Id">订阅 ID</param>
/// <param name="Name">名称</param>
/// <param name="Url">推送地址</param>
/// <param name="EventTypes">订阅的事件类型</param>
/// <param name="SuccessText">成功判定的约定文本</param>
/// <param name="FailureThreshold">自动停用的连续失败阈值（1 到 1000）</param>
/// <param name="UserId">所属账号（本侧在用的账号）；为空即不变</param>
/// <param name="Remark">备注</param>
public sealed record UpdateWebhookSubscriptionRequest(
    Guid Id,
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, StringLength(2000, MinimumLength = 1)] string Url,
    [Required, MinLength(1), MaxLength(50)] IReadOnlyList<string> EventTypes,
    [StringLength(256)] string? SuccessText,
    [Range(1, 1000)] int FailureThreshold,
    Guid? UserId,
    [StringLength(500)] string? Remark)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    public WebhookSubscriptionDraft ToDraft() => new(Name, Url, EventTypes, SuccessText, FailureThreshold, Remark);
}

/// <summary>
/// 启用或停用一个订阅的请求
/// </summary>
/// <param name="Id">订阅 ID</param>
/// <param name="IsEnabled">启用；启用会把连续失败清零</param>
public sealed record SetWebhookSubscriptionStatusRequest(Guid Id, bool IsEnabled);

/// <summary>
/// 按 ID 取或重置一个订阅的请求
/// </summary>
/// <param name="Id">订阅 ID</param>
public sealed record WebhookSubscriptionIdRequest(Guid Id);

/// <summary>
/// 批量删除的请求
/// </summary>
/// <param name="Ids">订阅 ID，1 到 100 个</param>
public sealed record WebhookSubscriptionIdsRequest([Required, MinLength(1), MaxLength(100)] IReadOnlyList<Guid> Ids);

/// <summary>
/// <c>webhook-subscriptions.event-types</c> 的请求：没有输入
/// </summary>
public sealed record WebhookEventTypesRequest;

/// <summary>
/// 一种可订阅的事件
/// </summary>
/// <param name="Type">事件类型（主题）</param>
/// <param name="Name">名称（按调用方区域）</param>
/// <param name="Package">发出它的包</param>
/// <param name="Description">说明（英文）</param>
public sealed record WebhookEventTypeResponse(string Type, string Name, string Package, string Description);

/// <summary>
/// 可订阅的事件（按主题）
/// </summary>
/// <param name="Items">事件</param>
public sealed record WebhookEventTypesResponse(IReadOnlyList<WebhookEventTypeResponse> Items);
