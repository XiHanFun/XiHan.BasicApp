// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.OpenPlatform;

/// <summary>
/// 开放平台包的权限码
/// </summary>
/// <remarks>
/// OAuth 应用与入站 Webhook 报文只在平台一侧管理，出站 Webhook 的订阅与投递两侧各管各的。签名开放接口不走权限（调用方不成为主体），我的应用与我的订阅是自助的、只要求已登录，都不在这里
/// </remarks>
public static class OpenPlatformPermissions
{
    /// <summary>
    /// 查看 OAuth 应用
    /// </summary>
    public const string OAuthAppsRead = "openplatform.oauth-apps.read";

    /// <summary>
    /// 新建 OAuth 应用
    /// </summary>
    public const string OAuthAppsCreate = "openplatform.oauth-apps.create";

    /// <summary>
    /// 修改 OAuth 应用（含启停与重置密钥）
    /// </summary>
    public const string OAuthAppsUpdate = "openplatform.oauth-apps.update";

    /// <summary>
    /// 删除 OAuth 应用
    /// </summary>
    public const string OAuthAppsDelete = "openplatform.oauth-apps.delete";

    /// <summary>
    /// 查看 id_token 的签名密钥
    /// </summary>
    public const string OAuthSigningKeysRead = "openplatform.oauth-signing-keys.read";

    /// <summary>
    /// 轮换 id_token 的签名密钥
    /// </summary>
    public const string OAuthSigningKeysRotate = "openplatform.oauth-signing-keys.rotate";

    /// <summary>
    /// 停用 id_token 的签名密钥
    /// </summary>
    public const string OAuthSigningKeysRetire = "openplatform.oauth-signing-keys.retire";

    /// <summary>
    /// 查看入站 Webhook 报文
    /// </summary>
    public const string InboundWebhooksRead = "openplatform.inbound-webhooks.read";

    /// <summary>
    /// 重放入站 Webhook 报文
    /// </summary>
    public const string InboundWebhooksReplay = "openplatform.inbound-webhooks.replay";

    /// <summary>
    /// 查看 Webhook 订阅
    /// </summary>
    public const string WebhookSubscriptionsRead = "openplatform.webhook-subscriptions.read";

    /// <summary>
    /// 新建 Webhook 订阅
    /// </summary>
    public const string WebhookSubscriptionsCreate = "openplatform.webhook-subscriptions.create";

    /// <summary>
    /// 修改 Webhook 订阅（含启停与重置密钥）
    /// </summary>
    public const string WebhookSubscriptionsUpdate = "openplatform.webhook-subscriptions.update";

    /// <summary>
    /// 删除 Webhook 订阅
    /// </summary>
    public const string WebhookSubscriptionsDelete = "openplatform.webhook-subscriptions.delete";

    /// <summary>
    /// 查看 Webhook 投递
    /// </summary>
    public const string WebhookDeliveriesRead = "openplatform.webhook-deliveries.read";

    /// <summary>
    /// 重推 Webhook 投递
    /// </summary>
    public const string WebhookDeliveriesRedeliver = "openplatform.webhook-deliveries.redeliver";

    /// <summary>
    /// 本包全部权限码
    /// </summary>
    public static IReadOnlyList<PermissionDescriptor> All { get; } =
    [
        new(OAuthAppsRead, "Read OAuth apps", PermissionScope.Platform, description: "View the OAuth apps created by the platform and by users; client secrets are never shown."),
        new(OAuthAppsCreate, "Create OAuth apps", PermissionScope.Platform, audited: true, description: "Create OAuth apps for single sign-on."),
        new(OAuthAppsUpdate, "Update OAuth apps", PermissionScope.Platform, audited: true, description: "Edit, enable and disable OAuth apps and reset their client secrets."),
        new(OAuthAppsDelete, "Delete OAuth apps", PermissionScope.Platform, audited: true, description: "Delete OAuth apps; tokens issued to them stop working."),
        new(OAuthSigningKeysRead, "Read OAuth signing keys", PermissionScope.Platform, description: "View the id_token signing keys and which one signs now; private keys are never shown."),
        new(OAuthSigningKeysRotate, "Rotate OAuth signing keys", PermissionScope.Platform, audited: true, description: "Generate a new id_token signing key; it is published at once and takes over signing after a short lead."),
        new(OAuthSigningKeysRetire, "Retire OAuth signing keys", PermissionScope.Platform, audited: true, description: "Stop publishing an id_token signing key that no longer signs; id_tokens it signed no longer validate."),
        new(InboundWebhooksRead, "Read inbound webhooks", PermissionScope.Platform, description: "View the callbacks received from third parties, their headers and bodies with secrets masked, and how they were verified and processed."),
        new(InboundWebhooksReplay, "Replay inbound webhooks", PermissionScope.Platform, audited: true, description: "Hand stored callbacks to their receivers again to verify and process them; the handlers must be idempotent."),
        new(WebhookSubscriptionsRead, "Read webhook subscriptions", PermissionScope.Both, description: "View the webhook subscriptions of this side, including those subscribers manage in their profiles; signing secrets are never shown."),
        new(WebhookSubscriptionsCreate, "Create webhook subscriptions", PermissionScope.Both, audited: true, description: "Create webhook subscriptions that push public events to an address."),
        new(WebhookSubscriptionsUpdate, "Update webhook subscriptions", PermissionScope.Both, audited: true, description: "Edit, enable and disable webhook subscriptions and reset their signing secrets."),
        new(WebhookSubscriptionsDelete, "Delete webhook subscriptions", PermissionScope.Both, audited: true, description: "Delete webhook subscriptions; their pending deliveries are canceled."),
        new(WebhookDeliveriesRead, "Read webhook deliveries", PermissionScope.Both, description: "View the webhook deliveries of this side with their payloads and the last response of each."),
        new(WebhookDeliveriesRedeliver, "Redeliver webhooks", PermissionScope.Both, audited: true, description: "Send finished webhook deliveries again as new deliveries with the same event."),
    ];
}
