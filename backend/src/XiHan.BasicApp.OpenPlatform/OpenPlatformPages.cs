// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Pages;

namespace XiHan.BasicApp.OpenPlatform;

/// <summary>
/// 开放平台包的页面登记（方案 D4）
/// </summary>
public static class OpenPlatformPages
{
    /// <summary>
    /// 应用管理页（平台）
    /// </summary>
    public static PageDescriptor OAuthApps { get; } = new("openplatform.oauth-apps", "/openplatform/oauth-apps", "openplatform.oauth_apps.title", "lucide:blocks", 600, OpenPlatformPermissions.OAuthAppsRead, directory: MenuDirectories.OpenApi);

    /// <summary>
    /// 入站 Webhook 报文页（平台）
    /// </summary>
    public static PageDescriptor InboundWebhooks { get; } = new("openplatform.inbound-webhooks", "/openplatform/inbound-webhooks", "openplatform.inbound_webhooks.title", "lucide:webhook", 620, OpenPlatformPermissions.InboundWebhooksRead, directory: MenuDirectories.OpenApi);

    /// <summary>
    /// Webhook 订阅页（两侧）
    /// </summary>
    public static PageDescriptor WebhookSubscriptions { get; } = new("openplatform.webhook-subscriptions", "/openplatform/webhook-subscriptions", "openplatform.webhook_subscriptions.title", "lucide:send", 630, OpenPlatformPermissions.WebhookSubscriptionsRead, directory: MenuDirectories.OpenApi);

    /// <summary>
    /// Webhook 投递记录页（两侧）
    /// </summary>
    public static PageDescriptor WebhookDeliveries { get; } = new("openplatform.webhook-deliveries", "/openplatform/webhook-deliveries", "openplatform.webhook_deliveries.title", "lucide:send-horizontal", 640, OpenPlatformPermissions.WebhookDeliveriesRead, directory: MenuDirectories.OpenApi);

    /// <summary>
    /// 本包全部页面
    /// </summary>
    public static IReadOnlyList<PageDescriptor> All { get; } = [OAuthApps, InboundWebhooks, WebhookSubscriptions, WebhookDeliveries];
}
