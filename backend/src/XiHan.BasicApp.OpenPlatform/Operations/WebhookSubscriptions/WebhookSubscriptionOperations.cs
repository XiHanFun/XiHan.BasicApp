// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.OpenPlatform.Operations.MyOauthApps;
using XiHan.BasicApp.OpenPlatform.Queries;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Operations.WebhookSubscriptions;

/// <summary>
/// 分页列出本侧的 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>POST /api/webhook-subscriptions:list</c>（管理员建的与订阅方在个人中心建的都在内，密钥不回显）
/// </remarks>
/// <param name="queries">查询</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookSubscriptionsRead)]
public sealed class ListWebhookSubscriptions(WebhookQueries queries) : IOperation<PageRequest, PageResult<WebhookSubscriptionResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<WebhookSubscriptionResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListSubscriptionsAsync(request, context);
    }
}

/// <summary>
/// 取本侧的一个 Webhook 订阅：<c>GET /api/webhook-subscriptions/{id}</c>
/// </summary>
/// <param name="service">订阅服务</param>
/// <param name="queries">查询</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookSubscriptionsRead)]
public sealed class GetWebhookSubscription(WebhookSubscriptionService service, WebhookQueries queries) : IOperation<WebhookSubscriptionIdRequest, WebhookSubscriptionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.get";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionResponse>> HandleAsync(WebhookSubscriptionIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 不限所属账号，本侧任一订阅都能取
        var found = await service.FindAsync(WebhookSubscriptionService.SideOf(context), request.Id, null, context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var subscription) ? await queries.ProjectAsync(subscription, context).ConfigureAwait(false) : found.Error!;
    }
}

/// <summary>
/// 新建 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>POST /api/webhook-subscriptions</c>。签名密钥只在这一次返回；所属账号不填即调用人，填了须是本侧在用的账号
/// </remarks>
/// <param name="service">订阅服务</param>
/// <param name="users">用户目录</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookSubscriptionsCreate, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class CreateWebhookSubscription(WebhookSubscriptionService service, IUserDirectory users) : IOperation<CreateWebhookSubscriptionRequest, WebhookSubscriptionSecretResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.create";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionSecretResponse>> HandleAsync(CreateWebhookSubscriptionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = WebhookSubscriptionService.SideOf(context);
        Guid owner;
        // 指定了所属账号：须是本侧在用的账号；没指定：归调用人
        if (request.UserId is { } userId)
        {
            var checkedOwner = await WebhookOwners.CheckAsync(users, side, userId, context.CancellationToken).ConfigureAwait(false);
            if (checkedOwner.IsFailure)
            {
                return checkedOwner.Error!;
            }

            owner = userId;
        }
        else
        {
            var subject = MyOAuthAppSubject.Resolve(context, rejectImpersonation: false);
            if (!subject.TryGetValue(out var caller))
            {
                return subject.Error!;
            }

            owner = caller.UserId;
        }

        // 密钥明文只有这一次返回
        var created = await service.CreateAsync(side, owner, request.ToDraft(), request.IsEnabled, context.CancellationToken).ConfigureAwait(false);
        return created.TryGetValue(out var pair) ? new WebhookSubscriptionSecretResponse(pair.Subscription.Id, pair.Secret) : created.Error!;
    }
}

/// <summary>
/// 修改 Webhook 订阅（整体覆盖内容）
/// </summary>
/// <remarks>
/// <c>PUT /api/webhook-subscriptions/{id}</c>。状态与密钥不变；所属账号不填即不变，换人时须是本侧在用的账号
/// </remarks>
/// <param name="service">订阅服务</param>
/// <param name="queries">查询</param>
/// <param name="users">用户目录</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookSubscriptionsUpdate)]
public sealed class UpdateWebhookSubscription(WebhookSubscriptionService service, WebhookQueries queries, IUserDirectory users) : IOperation<UpdateWebhookSubscriptionRequest, WebhookSubscriptionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.update";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionResponse>> HandleAsync(UpdateWebhookSubscriptionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = WebhookSubscriptionService.SideOf(context);
        var found = await service.FindAsync(side, request.Id, null, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var subscription))
        {
            return found.Error!;
        }

        // 换人才核对，原来的账号后来停用了也不妨碍改别的内容
        if (request.UserId is { } userId && userId != subscription.UserId)
        {
            var checkedOwner = await WebhookOwners.CheckAsync(users, side, userId, context.CancellationToken).ConfigureAwait(false);
            if (checkedOwner.IsFailure)
            {
                return checkedOwner.Error!;
            }
        }

        var updated = await service.UpdateAsync(subscription, request.ToDraft(), request.UserId, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : await queries.ProjectAsync(subscription, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 启用或停用 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>POST /api/webhook-subscriptions/{id}:set-status</c>。启用会把连续失败清零，自动停用的也由此恢复；停用之后还在等待的投递轮到时取消
/// </remarks>
/// <param name="service">订阅服务</param>
/// <param name="queries">查询</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookSubscriptionsUpdate)]
public sealed class SetWebhookSubscriptionStatus(WebhookSubscriptionService service, WebhookQueries queries) : IOperation<SetWebhookSubscriptionStatusRequest, WebhookSubscriptionResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionResponse>> HandleAsync(SetWebhookSubscriptionStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(WebhookSubscriptionService.SideOf(context), request.Id, null, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var subscription))
        {
            return found.Error!;
        }

        // 启用会把连续失败清零；停用后还在等待的投递轮到时取消
        var updated = await service.SetEnabledAsync(subscription, request.IsEnabled, context.CancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : await queries.ProjectAsync(subscription, context).ConfigureAwait(false);
    }
}

/// <summary>
/// 重置 Webhook 订阅的签名密钥
/// </summary>
/// <remarks>
/// <c>POST /api/webhook-subscriptions/{id}:reset-secret</c>。旧密钥立即不再用于签名，新密钥只在这一次返回
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookSubscriptionsUpdate, StepUpMaxAge = StepUpMaxAges.Sensitive)]
public sealed class ResetWebhookSubscriptionSecret(WebhookSubscriptionService service) : IOperation<WebhookSubscriptionIdRequest, WebhookSubscriptionSecretResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.reset-secret";

    /// <inheritdoc />
    public async ValueTask<Result<WebhookSubscriptionSecretResponse>> HandleAsync(WebhookSubscriptionIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(WebhookSubscriptionService.SideOf(context), request.Id, null, context.CancellationToken).ConfigureAwait(false);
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
/// 批量删除 Webhook 订阅
/// </summary>
/// <remarks>
/// <c>DELETE /api/webhook-subscriptions?ids=</c>（软删除；投递记录保留，还在等待的轮到时取消）
/// </remarks>
/// <param name="service">订阅服务</param>
[Operation(Id, Expose = Expose.Http, Permission = OpenPlatformPermissions.WebhookSubscriptionsDelete)]
public sealed class DeleteWebhookSubscriptions(WebhookSubscriptionService service) : IOperation<WebhookSubscriptionIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(WebhookSubscriptionIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return await service.DeleteAsync(WebhookSubscriptionService.SideOf(context), request.Ids, null, context.CancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// 可订阅的事件类型
/// </summary>
/// <remarks>
/// <c>GET /api/webhook-subscriptions:event-types</c>。即发出它的包登记过的公开事件（可选模块关掉时不在），名称按调用方区域从发出它的包的消息目录取，管理页与个人中心选事件用，已登录即可
/// </remarks>
/// <param name="registered">各包登记的公开事件</param>
[Operation(Id, ReadOnly = true, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class ListWebhookEventTypes(IEnumerable<PublicEvent> registered) : IOperation<WebhookEventTypesRequest, WebhookEventTypesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "webhook-subscriptions.event-types";

    /// <inheritdoc />
    public ValueTask<Result<WebhookEventTypesResponse>> HandleAsync(WebhookEventTypesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var items = registered
            .OrderBy(static e => e.Topic, StringComparer.Ordinal)
            .Select(static e => new WebhookEventTypeResponse(e.Topic, e.NameKey.L(), e.Package, e.Description))
            .ToList();
        return ValueTask.FromResult<Result<WebhookEventTypesResponse>>(new WebhookEventTypesResponse(items));
    }
}

/// <summary>
/// 所属账号的核对
/// </summary>
internal static class WebhookOwners
{
    /// <summary>
    /// 须是这一侧可见的在用账号
    /// </summary>
    /// <remarks>
    /// 别的侧的、停用的、删除的都是同一个校验错误，不区分「不存在」与「不可用」
    /// </remarks>
    /// <param name="users">用户目录</param>
    /// <param name="side">一侧：平台或租户 ID</param>
    /// <param name="userId">要当所属账号的用户</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可用为成功，否则 <c>OPENPLATFORM_VALIDATION_020</c></returns>
    public static async Task<Result> CheckAsync(IUserDirectory users, string side, Guid userId, CancellationToken cancellationToken)
    {
        var active = await users.ActiveInSideAsync(side, [userId], cancellationToken).ConfigureAwait(false);
        return active.Contains(userId)
            ? Result.Success()
            : Error.Validation(OpenPlatformErrors.WebhookOwnerInvalid, OpenPlatformMessages.WebhookOwnerInvalid, MessageArguments.Of(("id", userId)));
    }
}
