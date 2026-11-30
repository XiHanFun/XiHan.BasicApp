// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.OpenPlatform.Domain.Entities;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.OpenPlatform.Domain.Services;

/// <summary>
/// Webhook 订阅的内容（新建与修改共用）
/// </summary>
/// <param name="Name">名称</param>
/// <param name="Url">推送地址</param>
/// <param name="EventTypes">订阅的事件类型</param>
/// <param name="SuccessText">成功判定的约定文本</param>
/// <param name="FailureThreshold">自动停用的连续失败阈值</param>
/// <param name="Remark">备注</param>
public sealed record WebhookSubscriptionDraft(string Name, string Url, IReadOnlyList<string> EventTypes, string? SuccessText, int FailureThreshold, string? Remark);

/// <summary>
/// Webhook 订阅的维护与规则校验
/// </summary>
/// <remarks>
/// 只认调用所在一侧的订阅，别的侧的当作不存在；事件类型只能是公开事件的主题（去重后按主题排序存）；推送地址经 <see cref="WebhookUrls"/> 核对
/// 签名密钥只在新建与重置时返回明文，存的是 <see cref="ISecretProtector"/> 的密文；启用会把连续失败清零
/// </remarks>
/// <param name="subscriptions">订阅仓储</param>
/// <param name="ids">标识生成器</param>
/// <param name="urls">推送地址的核对</param>
/// <param name="secrets">加密与解开签名密钥</param>
public sealed class WebhookSubscriptionService(IRepository<SysWebhookSubscription, Guid> subscriptions, IIdGenerator<Guid> ids, WebhookUrls urls, ISecretProtector secrets)
{
    /// <summary>
    /// 签名密钥的加密用途
    /// </summary>
    public const string SecretPurpose = "XiHan.BasicApp.OpenPlatform.WebhookSecret";

    /// <summary>
    /// 调用所在的一侧
    /// </summary>
    public static string SideOf(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.GetSecurity().Tenant?.Id ?? TenantIds.Platform;
    }

    /// <summary>
    /// 拆开存下的事件类型
    /// </summary>
    public static IReadOnlyList<string> EventTypesOf(SysWebhookSubscription subscription)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        return subscription.EventTypes.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>
    /// 取本侧的一个订阅
    /// </summary>
    /// <param name="side">一侧</param>
    /// <param name="id">订阅 ID</param>
    /// <param name="ownerUserId">只认这个账号的；为空即本侧任一</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>订阅；别的侧、别人的与不存在的都是 <c>OPENPLATFORM_NOTFOUND_005</c></returns>
    public async Task<Result<SysWebhookSubscription>> FindAsync(string side, Guid id, Guid? ownerUserId, CancellationToken cancellationToken)
    {
        var found = await subscriptions.FindAsync(id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var subscription)
            && string.Equals(subscription.OwnerTenantId, side, StringComparison.Ordinal)
            && (ownerUserId is null || subscription.UserId == ownerUserId)
            ? subscription
            : NotFound(id);
    }

    /// <summary>
    /// 本侧一个账号的全部订阅（按创建先后）
    /// </summary>
    public async Task<IReadOnlyList<SysWebhookSubscription>> ListOwnedAsync(string side, Guid userId, CancellationToken cancellationToken)
    {
        var rows = await subscriptions.ListAsync(EntityQuery.All<SysWebhookSubscription>().Where(new Specification<SysWebhookSubscription>(s => s.OwnerTenantId == side && s.UserId == userId)), cancellationToken).ConfigureAwait(false);
        return [.. rows.OrderBy(static s => s.CreatedAt).ThenBy(static s => s.Id)];
    }

    /// <summary>
    /// 新建订阅
    /// </summary>
    /// <param name="side">一侧</param>
    /// <param name="userId">所属账号</param>
    /// <param name="draft">内容</param>
    /// <param name="enabled">建好即启用</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>订阅与密钥明文（只此一次）</returns>
    public async Task<Result<(SysWebhookSubscription Subscription, string Secret)>> CreateAsync(string side, Guid userId, WebhookSubscriptionDraft draft, bool enabled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var secret = WebhookProtocol.NewSecret();
        var subscription = new SysWebhookSubscription
        {
            Id = ids.NewId(),
            OwnerTenantId = side,
            UserId = userId,
            Status = enabled ? WebhookSubscriptionStatus.Enabled : WebhookSubscriptionStatus.Disabled,
            SigningSecret = secrets.Protect(SecretPurpose, secret),
        };
        var applied = Apply(subscription, draft);
        if (applied.IsFailure)
        {
            return applied.Error!;
        }

        var added = await subscriptions.AddAsync(subscription, cancellationToken).ConfigureAwait(false);
        return added.IsFailure ? added.Error! : (subscription, secret);
    }

    /// <summary>
    /// 修改订阅（整体覆盖内容，状态与密钥不变）
    /// </summary>
    public async Task<Result> UpdateAsync(SysWebhookSubscription subscription, WebhookSubscriptionDraft draft, Guid? userId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var applied = Apply(subscription, draft);
        if (applied.IsFailure)
        {
            return applied;
        }

        if (userId is { } owner)
        {
            subscription.UserId = owner;
        }

        return await subscriptions.UpdateAsync(subscription, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 启用或停用
    /// </summary>
    /// <remarks>
    /// 启用即把连续失败清零，自动停用的也由此恢复
    /// </remarks>
    public async Task<Result> SetEnabledAsync(SysWebhookSubscription subscription, bool enabled, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        if (enabled)
        {
            subscription.Status = WebhookSubscriptionStatus.Enabled;
            subscription.ConsecutiveFailures = 0;
            subscription.AutoDisabledAt = null;
        }
        else
        {
            subscription.Status = WebhookSubscriptionStatus.Disabled;
        }

        return await subscriptions.UpdateAsync(subscription, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 重置签名密钥
    /// </summary>
    /// <remarks>
    /// 旧密钥立即不再用于签名：还在重试的投递下一次按新密钥签
    /// </remarks>
    /// <returns>新密钥明文（只此一次）</returns>
    public async Task<Result<string>> ResetSecretAsync(SysWebhookSubscription subscription, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscription);
        var secret = WebhookProtocol.NewSecret();
        subscription.SigningSecret = secrets.Protect(SecretPurpose, secret);
        var updated = await subscriptions.UpdateAsync(subscription, cancellationToken).ConfigureAwait(false);
        return updated.IsFailure ? updated.Error! : secret;
    }

    /// <summary>
    /// 批量删除（软删除）
    /// </summary>
    /// <remarks>
    /// 还在等待的投递轮到时取消；<paramref name="ownerUserId"/> 不为空时只删这个账号的，别人的逐项 <c>OPENPLATFORM_NOTFOUND_005</c>
    /// </remarks>
    public async Task<BatchResult> DeleteAsync(string side, IReadOnlyList<Guid> subscriptionIds, Guid? ownerUserId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(subscriptionIds);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        foreach (var id in subscriptionIds.Distinct())
        {
            var found = await FindAsync(side, id, ownerUserId, cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var subscription))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
            }
            else if ((await subscriptions.RemoveAsync(subscription, cancellationToken).ConfigureAwait(false)) is { IsFailure: true } removed)
            {
                failed.Add(BatchFailure.From(id, removed.Error!));
            }
            else
            {
                succeeded.Add(id);
            }
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 订阅不存在
    /// </summary>
    public static Error NotFound(Guid id)
        => Error.NotFound(OpenPlatformErrors.WebhookSubscriptionNotFound, OpenPlatformMessages.WebhookSubscriptionNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 核对并写入内容
    /// </summary>
    private Result Apply(SysWebhookSubscription subscription, WebhookSubscriptionDraft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        var url = urls.Check(draft.Url);
        if (!url.TryGetValue(out var uri))
        {
            return url.Error!;
        }

        var eventTypes = draft.EventTypes.Select(static t => t?.Trim() ?? string.Empty).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        if (eventTypes.Count == 0)
        {
            return Error.Validation(OpenPlatformErrors.WebhookEventTypeUnsupported, OpenPlatformMessages.WebhookEventTypeUnsupported, MessageArguments.Of(("value", string.Empty)));
        }

        if (eventTypes.FirstOrDefault(static t => PublicEvents.Find(t) is null) is { } unsupported)
        {
            return Error.Validation(OpenPlatformErrors.WebhookEventTypeUnsupported, OpenPlatformMessages.WebhookEventTypeUnsupported, MessageArguments.Of(("value", unsupported)));
        }

        subscription.Name = draft.Name.Trim();
        subscription.Url = uri.AbsoluteUri;
        subscription.EventTypes = string.Join(' ', eventTypes);
        subscription.SuccessText = string.IsNullOrWhiteSpace(draft.SuccessText) ? null : draft.SuccessText;
        subscription.FailureThreshold = draft.FailureThreshold;
        subscription.Remark = string.IsNullOrWhiteSpace(draft.Remark) ? null : draft.Remark.Trim();
        return Result.Success();
    }
}
