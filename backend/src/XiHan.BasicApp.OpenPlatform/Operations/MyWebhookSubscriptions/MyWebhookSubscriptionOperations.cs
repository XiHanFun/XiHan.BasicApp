// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.ComponentModel.DataAnnotations;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.OpenPlatform.Operations.MyOauthApps;
using XiHan.BasicApp.OpenPlatform.Operations.WebhookSubscriptions;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Operations.MyWebhookSubscriptions;

/// <summary>
/// <c>my-webhook-subscriptions.list</c> 的请求：没有输入
/// </summary>
public sealed record MyWebhookSubscriptionsRequest;

/// <summary>
/// 本人在当前一侧的全部订阅（按创建先后）
/// </summary>
/// <param name="Items">订阅</param>
public sealed record MyWebhookSubscriptionsResponse(IReadOnlyList<WebhookSubscriptionResponse> Items);

/// <summary>
/// <c>my-webhook-subscriptions.create</c> 的请求
/// </summary>
/// <remarks>
/// 建好即启用，所属账号是本人
/// </remarks>
/// <param name="Name">名称</param>
/// <param name="Url">推送地址（http / https，不带用户信息与片段）</param>
/// <param name="EventTypes">订阅的事件类型（公开事件的主题，至少一个）</param>
/// <param name="SuccessText">成功判定的约定文本；为空即响应 2xx 算成功</param>
/// <param name="FailureThreshold">自动停用的连续失败阈值（1 到 1000）</param>
/// <param name="Remark">备注</param>
public sealed record CreateMyWebhookSubscriptionRequest(
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, StringLength(2000, MinimumLength = 1)] string Url,
    [Required, MinLength(1), MaxLength(50)] IReadOnlyList<string> EventTypes,
    [StringLength(256)] string? SuccessText,
    [Range(1, 1000)] int FailureThreshold,
    [StringLength(500)] string? Remark)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    /// <returns>订阅的内容</returns>
    public WebhookSubscriptionDraft ToDraft() => new(Name, Url, EventTypes, SuccessText, FailureThreshold, Remark);
}

/// <summary>
/// <c>my-webhook-subscriptions.update</c> 的请求（整体覆盖内容，状态与密钥不变）
/// </summary>
/// <param name="Id">订阅 ID</param>
/// <param name="Name">名称</param>
/// <param name="Url">推送地址</param>
/// <param name="EventTypes">订阅的事件类型</param>
/// <param name="SuccessText">成功判定的约定文本</param>
/// <param name="FailureThreshold">自动停用的连续失败阈值（1 到 1000）</param>
/// <param name="Remark">备注</param>
public sealed record UpdateMyWebhookSubscriptionRequest(
    Guid Id,
    [Required, StringLength(100, MinimumLength = 1)] string Name,
    [Required, StringLength(2000, MinimumLength = 1)] string Url,
    [Required, MinLength(1), MaxLength(50)] IReadOnlyList<string> EventTypes,
    [StringLength(256)] string? SuccessText,
    [Range(1, 1000)] int FailureThreshold,
    [StringLength(500)] string? Remark)
{
    /// <summary>
    /// 转成内容
    /// </summary>
    /// <returns>订阅的内容</returns>
    public WebhookSubscriptionDraft ToDraft() => new(Name, Url, EventTypes, SuccessText, FailureThreshold, Remark);
}

/// <summary>
/// 列出本人的 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>GET /api/my-webhook-subscriptions</c>。已登录即可，只看本人在当前一侧的；模仿会话看到的是被模仿人的
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ListMyWebhookSubscriptions(WebhookSubscriptionService service) : IOperation<MyWebhookSubscriptionsRequest, MyWebhookSubscriptionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-webhook-subscriptions.list";

    /// <inheritdoc />
    public async ValueTask<Result<MyWebhookSubscriptionsResponse>> HandleAsync(MyWebhookSubscriptionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只读，不拦模仿会话，看到的是被模仿人的订阅
        var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: false);
        if (!subject.TryGetValue(out var user))
        {
            return subject.Error!;
        }

        // 订阅按侧分开，只列本人在当前一侧的
        var rows = await service.ListOwnedAsync(WebhookSubscriptionService.SideOf(context), user.UserId, context.CancellationToken).ConfigureAwait(false);
        return new MyWebhookSubscriptionsResponse([.. rows.Select(row => WebhookSubscriptionResponse.From(row, user.UserName))]);
    }
}

/// <summary>
/// 取本人的一个 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>GET /api/my-webhook-subscriptions/{id}</c>（别人的与别的侧的当作不存在）
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class GetMyWebhookSubscription(WebhookSubscriptionService service) : IOperation<WebhookSubscriptionIdRequest, WebhookSubscriptionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-webhook-subscriptions.get";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionResponse>> HandleAsync(WebhookSubscriptionIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 只读，不拦模仿会话，看到的是被模仿人的订阅
        var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: false);
        if (!subject.TryGetValue(out var user))
        {
            return subject.Error!;
        }

        // 别人的、别的侧的都当作不存在
        var found = await service.FindAsync(WebhookSubscriptionService.SideOf(context), request.Id, user.UserId, context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var subscription) ? WebhookSubscriptionResponse.From(subscription, user.UserName) : found.Error!;
    }
}

/// <summary>
/// 新建本人的 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>POST /api/my-webhook-subscriptions</c>。建好即启用，签名密钥只在这一次返回。模仿会话不能做
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class CreateMyWebhookSubscription(WebhookSubscriptionService service) : IOperation<CreateMyWebhookSubscriptionRequest, WebhookSubscriptionSecretResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-webhook-subscriptions.create";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionSecretResponse>> HandleAsync(CreateMyWebhookSubscriptionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 写操作，模仿会话不能做
        var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: true);
        if (!subject.TryGetValue(out var user))
        {
            return subject.Error!;
        }

        // 建好即启用，所属账号是本人；密钥明文只有这一次返回
        var created = await service.CreateAsync(WebhookSubscriptionService.SideOf(context), user.UserId, request.ToDraft(), enabled: true, context.CancellationToken).ConfigureAwait(false);
        return created.TryGetValue(out var pair) ? new WebhookSubscriptionSecretResponse(pair.Subscription.Id, pair.Secret) : created.Error!;
    }
}

/// <summary>
/// 修改本人的 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>PUT /api/my-webhook-subscriptions/{id}</c>。状态与密钥不变。模仿会话不能做
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class UpdateMyWebhookSubscription(WebhookSubscriptionService service) : IOperation<UpdateMyWebhookSubscriptionRequest, WebhookSubscriptionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-webhook-subscriptions.update";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionResponse>> HandleAsync(UpdateMyWebhookSubscriptionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 写操作，模仿会话不能做
        var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: true);
        if (!subject.TryGetValue(out var user))
        {
            return subject.Error!;
        }

        // 别人的、别的侧的都当作不存在
        var found = await service.FindAsync(WebhookSubscriptionService.SideOf(context), request.Id, user.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var subscription))
        {
            return found.Error!;
        }

        // 所属账号传空即不变：在个人中心不能把订阅转给别人
        var updated = await service.UpdateAsync(subscription, request.ToDraft(), null, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : WebhookSubscriptionResponse.From(subscription, user.UserName);
    }
}

/// <summary>
/// 启用或停用本人的 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>POST /api/my-webhook-subscriptions/{id}:set-status</c>。启用会把连续失败清零。模仿会话不能做
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class SetMyWebhookSubscriptionStatus(WebhookSubscriptionService service) : IOperation<SetWebhookSubscriptionStatusRequest, WebhookSubscriptionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-webhook-subscriptions.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionResponse>> HandleAsync(SetWebhookSubscriptionStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 写操作，模仿会话不能做
        var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: true);
        if (!subject.TryGetValue(out var user))
        {
            return subject.Error!;
        }

        // 别人的、别的侧的都当作不存在
        var found = await service.FindAsync(WebhookSubscriptionService.SideOf(context), request.Id, user.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var subscription))
        {
            return found.Error!;
        }

        // 启用会把连续失败清零，自动停用的也由此恢复
        var updated = await service.SetEnabledAsync(subscription, request.IsEnabled, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : WebhookSubscriptionResponse.From(subscription, user.UserName);
    }
}

/// <summary>
/// 重置本人 Webhook 订阅的签名密钥
/// </summary>
/// <remarks>
/// <c>POST /api/my-webhook-subscriptions/{id}:reset-secret</c>。新密钥只在这一次返回。模仿会话不能做
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class ResetMyWebhookSubscriptionSecret(WebhookSubscriptionService service) : IOperation<WebhookSubscriptionIdRequest, WebhookSubscriptionSecretResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-webhook-subscriptions.reset-secret";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionSecretResponse>> HandleAsync(WebhookSubscriptionIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 写操作，模仿会话不能做
        var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: true);
        if (!subject.TryGetValue(out var user))
        {
            return subject.Error!;
        }

        // 别人的、别的侧的都当作不存在
        var found = await service.FindAsync(WebhookSubscriptionService.SideOf(context), request.Id, user.UserId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var subscription))
        {
            return found.Error!;
        }

        // 旧密钥立即不再用于签名，还在重试的投递改用新密钥
        var reset = await service.ResetSecretAsync(subscription, context.CancellationToken).ConfigureAwait(false);
        return reset.TryGetValue(out var secret) ? new WebhookSubscriptionSecretResponse(subscription.Id, secret) : reset.Error!;
    }
}

/// <summary>
/// 删除本人的 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>DELETE /api/my-webhook-subscriptions?ids=</c>（别人的逐项不存在）。模仿会话不能做
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class DeleteMyWebhookSubscriptions(WebhookSubscriptionService service) : IOperation<WebhookSubscriptionIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "my-webhook-subscriptions.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(WebhookSubscriptionIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 写操作，模仿会话不能做
        var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: true);
        if (!subject.TryGetValue(out var user))
        {
            return subject.Error!;
        }

        // 带上本人的 ID：只删自己的，别人的逐项记成不存在
        return await service.DeleteAsync(WebhookSubscriptionService.SideOf(context), request.Ids, user.UserId, context.CancellationToken).ConfigureAwait(false);
    }
}
