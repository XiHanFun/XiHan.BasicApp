// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.OpenPlatform;

/// <summary>
/// 开放平台包的消息键：操作说明与错误文案
/// </summary>
/// <remarks>
/// 十种区域文件在 <c>Localization/</c>
/// </remarks>
public static class OpenPlatformMessages
{
    /// <summary>
    /// 消息目录名
    /// </summary>
    public const string CatalogName = "basicapp.openplatform";

    /// <summary>
    /// 操作 <c>open.ping</c> 的说明
    /// </summary>
    public const string OpenPingDescription = "open.ping.description";

    /// <summary>
    /// 操作 <c>open.echo</c> 的说明
    /// </summary>
    public const string OpenEchoDescription = "open.echo.description";

    /// <summary>
    /// 验签通过的说明（自检与回显的响应）
    /// </summary>
    public const string SignatureVerified = "openplatform.signing.verified";

    /// <summary>
    /// 缺少签名请求头
    /// </summary>
    /// <remarks>
    /// 参数 <c>headers</c>（缺的头）
    /// </remarks>
    public const string SignatureHeadersMissing = "openplatform.signing.headers_missing";

    /// <summary>
    /// 时间戳超出时间窗
    /// </summary>
    /// <remarks>
    /// 参数 <c>seconds</c>（允许的偏差秒数）
    /// </remarks>
    public const string TimestampExpired = "openplatform.signing.timestamp_expired";

    /// <summary>
    /// AppKey 不存在、凭证停用或归属人账号不正常
    /// </summary>
    public const string AccessKeyInvalid = "openplatform.signing.access_key_invalid";

    /// <summary>
    /// 客户端地址不在凭证归属人设定的 IP 白名单内
    /// </summary>
    /// <remarks>
    /// 参数 <c>ip</c>
    /// </remarks>
    public const string IpNotAllowed = "openplatform.signing.ip_not_allowed";

    /// <summary>
    /// 缺少内容签名（<c>X-Content-Sign</c>，GET 也要带空串的散列）
    /// </summary>
    public const string ContentSignMissing = "openplatform.signing.content_sign_missing";

    /// <summary>
    /// 内容签名与请求体明文的散列不符
    /// </summary>
    public const string ContentSignMismatch = "openplatform.signing.content_sign_mismatch";

    /// <summary>
    /// 请求签名不符
    /// </summary>
    public const string SignatureMismatch = "openplatform.signing.signature_mismatch";

    /// <summary>
    /// <c>X-Timestamp</c> 不是 Unix 秒
    /// </summary>
    public const string TimestampInvalid = "openplatform.signing.timestamp_invalid";

    /// <summary>
    /// <c>X-Nonce</c> 太长（最多 128 个字符）
    /// </summary>
    public const string NonceInvalid = "openplatform.signing.nonce_invalid";

    /// <summary>
    /// <c>X-Sign-Algorithm</c> 与凭证归属人设定的算法不一致
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>、<c>expected</c>
    /// </remarks>
    public const string SignAlgorithmMismatch = "openplatform.signing.algorithm_mismatch";

    /// <summary>
    /// 内容签名算法不认识
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string ContentAlgorithmUnsupported = "openplatform.signing.content_algorithm_unsupported";

    /// <summary>
    /// 加密算法不认识
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string EncryptAlgorithmUnsupported = "openplatform.signing.encrypt_algorithm_unsupported";

    /// <summary>
    /// 请求体超过上限
    /// </summary>
    /// <remarks>
    /// 参数 <c>max</c>（字节）
    /// </remarks>
    public const string BodyTooLarge = "openplatform.signing.body_too_large";

    /// <summary>
    /// 加密的请求体解不开（格式不对、IV 不对或密钥不符）
    /// </summary>
    public const string BodyDecryptFailed = "openplatform.signing.body_decrypt_failed";

    /// <summary>
    /// 随机串在时间窗内已经用过（重放）
    /// </summary>
    public const string NonceReplayed = "openplatform.signing.nonce_replayed";

    /// <summary>
    /// 操作 <c>oauth-apps.list</c> 的说明
    /// </summary>
    public const string OAuthAppsListDescription = "oauth_apps.list.description";

    /// <summary>
    /// 操作 <c>oauth-apps.get</c> 的说明
    /// </summary>
    public const string OAuthAppsGetDescription = "oauth_apps.get.description";

    /// <summary>
    /// 操作 <c>oauth-apps.create</c> 的说明
    /// </summary>
    public const string OAuthAppsCreateDescription = "oauth_apps.create.description";

    /// <summary>
    /// 操作 <c>oauth-apps.update</c> 的说明
    /// </summary>
    public const string OAuthAppsUpdateDescription = "oauth_apps.update.description";

    /// <summary>
    /// 操作 <c>oauth-apps.reset-secret</c> 的说明
    /// </summary>
    public const string OAuthAppsResetSecretDescription = "oauth_apps.reset_secret.description";

    /// <summary>
    /// 操作 <c>oauth-apps.delete</c> 的说明
    /// </summary>
    public const string OAuthAppsDeleteDescription = "oauth_apps.delete.description";

    /// <summary>
    /// 操作 <c>my-oauth-apps.list</c> 的说明
    /// </summary>
    public const string MyOAuthAppsListDescription = "my_oauth_apps.list.description";

    /// <summary>
    /// 操作 <c>my-oauth-apps.get</c> 的说明
    /// </summary>
    public const string MyOAuthAppsGetDescription = "my_oauth_apps.get.description";

    /// <summary>
    /// 操作 <c>my-oauth-apps.create</c> 的说明
    /// </summary>
    public const string MyOAuthAppsCreateDescription = "my_oauth_apps.create.description";

    /// <summary>
    /// 操作 <c>my-oauth-apps.update</c> 的说明
    /// </summary>
    public const string MyOAuthAppsUpdateDescription = "my_oauth_apps.update.description";

    /// <summary>
    /// 操作 <c>my-oauth-apps.reset-secret</c> 的说明
    /// </summary>
    public const string MyOAuthAppsResetSecretDescription = "my_oauth_apps.reset_secret.description";

    /// <summary>
    /// 操作 <c>my-oauth-apps.delete</c> 的说明
    /// </summary>
    public const string MyOAuthAppsDeleteDescription = "my_oauth_apps.delete.description";

    /// <summary>
    /// 不支持的筛选
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>、<c>operator</c>
    /// </remarks>
    public const string FilterUnsupported = "openplatform.query.filter_unsupported";

    /// <summary>
    /// 不支持的排序
    /// </summary>
    /// <remarks>
    /// 参数 <c>field</c>
    /// </remarks>
    public const string SortUnsupported = "openplatform.query.sort_unsupported";

    /// <summary>
    /// OAuth 应用不存在
    /// </summary>
    /// <remarks>
    /// 我的应用里也指别人的与平台的。参数 <c>id</c>
    /// </remarks>
    public const string OAuthAppNotFound = "openplatform.oauth_apps.not_found";

    /// <summary>
    /// ClientId 已被占用（全局唯一）
    /// </summary>
    /// <remarks>
    /// 参数 <c>clientId</c>
    /// </remarks>
    public const string ClientIdTaken = "openplatform.oauth_apps.client_id_taken";

    /// <summary>
    /// 公开客户端没有密钥，不能重置
    /// </summary>
    public const string PublicClientHasNoSecret = "openplatform.oauth_apps.public_client_no_secret";

    /// <summary>
    /// ClientId 格式不对
    /// </summary>
    /// <remarks>
    /// 须是 3 到 100 位字母、数字、<c>. _ -</c>。参数 <c>value</c>
    /// </remarks>
    public const string ClientIdInvalid = "openplatform.oauth_apps.client_id_invalid";

    /// <summary>
    /// 授权类型不支持
    /// </summary>
    /// <remarks>
    /// 须含 <c>authorization_code</c>，可加 <c>refresh_token</c>。参数 <c>value</c>
    /// </remarks>
    public const string GrantTypeUnsupported = "openplatform.oauth_apps.grant_type_unsupported";

    /// <summary>
    /// 授权范围不支持
    /// </summary>
    /// <remarks>
    /// 须含 <c>openid</c>，可加 <c>profile email phone</c>。参数 <c>value</c>
    /// </remarks>
    public const string ScopeUnsupported = "openplatform.oauth_apps.scope_unsupported";

    /// <summary>
    /// 回调地址不对
    /// </summary>
    /// <remarks>
    /// 须是 1 到 10 条绝对地址、不带片段，http 只限本机。参数 <c>value</c>
    /// </remarks>
    public const string RedirectUriInvalid = "openplatform.oauth_apps.redirect_uri_invalid";

    /// <summary>
    /// 主页或 Logo 不是 http / https 地址
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string UrlInvalid = "openplatform.oauth_apps.url_invalid";

    /// <summary>
    /// 操作 <c>oauth-consents.resolve</c> 的说明
    /// </summary>
    public const string OAuthConsentsResolveDescription = "oauth_consents.resolve.description";

    /// <summary>
    /// 操作 <c>oauth-consents.approve</c> 的说明
    /// </summary>
    public const string OAuthConsentsApproveDescription = "oauth_consents.approve.description";

    /// <summary>
    /// 操作 <c>oauth-consents.deny</c> 的说明
    /// </summary>
    public const string OAuthConsentsDenyDescription = "oauth_consents.deny.description";

    /// <summary>
    /// 操作 <c>oauth-consents.list</c> 的说明
    /// </summary>
    public const string OAuthConsentsListDescription = "oauth_consents.list.description";

    /// <summary>
    /// 操作 <c>oauth-consents.revoke</c> 的说明
    /// </summary>
    public const string OAuthConsentsRevokeDescription = "oauth_consents.revoke.description";

    /// <summary>
    /// 没有授权过这个应用
    /// </summary>
    /// <remarks>
    /// 参数 <c>clientId</c>
    /// </remarks>
    public const string ConsentNotFound = "openplatform.oauth_consents.not_found";

    /// <summary>
    /// 授权请求不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>error</c>（OAuth 错误码）、<c>description</c>
    /// </remarks>
    public const string AuthorizeRequestInvalid = "openplatform.oauth.authorize_invalid";

    /// <summary>
    /// 操作 <c>oauth-signing-keys.list</c> 的说明
    /// </summary>
    public const string OAuthSigningKeysListDescription = "oauth_signing_keys.list.description";

    /// <summary>
    /// 操作 <c>oauth-signing-keys.rotate</c> 的说明
    /// </summary>
    public const string OAuthSigningKeysRotateDescription = "oauth_signing_keys.rotate.description";

    /// <summary>
    /// 操作 <c>oauth-signing-keys.retire</c> 的说明
    /// </summary>
    public const string OAuthSigningKeysRetireDescription = "oauth_signing_keys.retire.description";

    /// <summary>
    /// 签名密钥不存在
    /// </summary>
    /// <remarks>
    /// 参数 <c>id</c>
    /// </remarks>
    public const string SigningKeyNotFound = "openplatform.oauth_signing_keys.not_found";

    /// <summary>
    /// 已有一把待接替的签名密钥，不能再轮换
    /// </summary>
    /// <remarks>
    /// 参数 <c>keyId</c>（待接替的那把）
    /// </remarks>
    public const string SigningKeyRotationPending = "openplatform.oauth_signing_keys.rotation_pending";

    /// <summary>
    /// 正在签名的密钥不能停用
    /// </summary>
    /// <remarks>
    /// 参数 <c>keyId</c>
    /// </remarks>
    public const string SigningKeyInUse = "openplatform.oauth_signing_keys.in_use";

    /// <summary>
    /// 开放接口凭证的缺省额度参数写错了
    /// </summary>
    /// <remarks>
    /// 参数 <c>key</c>
    /// </remarks>
    public const string ApiRateLimitConfigInvalid = "openplatform.api_rate_limit.config_invalid";

    /// <summary>
    /// 作业 <c>openplatform.oauth-cleanup</c> 的显示名
    /// </summary>
    public const string OAuthCleanupJobTitle = "jobs.openplatform.oauth_cleanup.title";

    /// <summary>
    /// 作业 <c>openplatform.oauth-cleanup</c> 的说明
    /// </summary>
    public const string OAuthCleanupJobDescription = "jobs.openplatform.oauth_cleanup.description";

    /// <summary>
    /// 操作 <c>inbound-webhooks.list</c> 的说明
    /// </summary>
    public const string InboundWebhooksListDescription = "inbound_webhooks.list.description";

    /// <summary>
    /// 操作 <c>inbound-webhooks.get</c> 的说明
    /// </summary>
    public const string InboundWebhooksGetDescription = "inbound_webhooks.get.description";

    /// <summary>
    /// 操作 <c>inbound-webhooks.replay</c> 的说明
    /// </summary>
    public const string InboundWebhooksReplayDescription = "inbound_webhooks.replay.description";

    /// <summary>
    /// 入站报文不存在（或已过保留期删掉）
    /// </summary>
    public const string InboundWebhookNotFound = "openplatform.inbound_webhooks.not_found";

    /// <summary>
    /// 入站报文保留天数的参数值不合法
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string RetentionInvalid = "openplatform.inbound_webhooks.retention_invalid";

    /// <summary>
    /// 作业 <c>openplatform.inbound-webhooks.cleanup</c> 的显示名
    /// </summary>
    public const string InboundWebhookCleanupJobTitle = "jobs.openplatform.inbound_webhooks.cleanup.title";

    /// <summary>
    /// 作业 <c>openplatform.inbound-webhooks.cleanup</c> 的说明
    /// </summary>
    public const string InboundWebhookCleanupJobDescription = "jobs.openplatform.inbound_webhooks.cleanup.description";

    /// <summary>
    /// Webhook 投递记录保留天数的参数值不合法
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string WebhookDeliveryRetentionInvalid = "openplatform.webhook_deliveries.retention_invalid";

    /// <summary>
    /// 作业 <c>openplatform.webhook-deliveries.cleanup</c> 的显示名
    /// </summary>
    public const string WebhookDeliveryCleanupJobTitle = "jobs.openplatform.webhook_deliveries.cleanup.title";

    /// <summary>
    /// 作业 <c>openplatform.webhook-deliveries.cleanup</c> 的说明
    /// </summary>
    public const string WebhookDeliveryCleanupJobDescription = "jobs.openplatform.webhook_deliveries.cleanup.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.list</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsListDescription = "webhook_subscriptions.list.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.get</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsGetDescription = "webhook_subscriptions.get.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.create</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsCreateDescription = "webhook_subscriptions.create.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.update</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsUpdateDescription = "webhook_subscriptions.update.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.set-status</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsSetStatusDescription = "webhook_subscriptions.set_status.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.reset-secret</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsResetSecretDescription = "webhook_subscriptions.reset_secret.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.delete</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsDeleteDescription = "webhook_subscriptions.delete.description";

    /// <summary>
    /// 操作 <c>webhook-subscriptions.event-types</c> 的说明
    /// </summary>
    public const string WebhookSubscriptionsEventTypesDescription = "webhook_subscriptions.event_types.description";

    /// <summary>
    /// 操作 <c>webhook-deliveries.list</c> 的说明
    /// </summary>
    public const string WebhookDeliveriesListDescription = "webhook_deliveries.list.description";

    /// <summary>
    /// 操作 <c>webhook-deliveries.get</c> 的说明
    /// </summary>
    public const string WebhookDeliveriesGetDescription = "webhook_deliveries.get.description";

    /// <summary>
    /// 操作 <c>webhook-deliveries.redeliver</c> 的说明
    /// </summary>
    public const string WebhookDeliveriesRedeliverDescription = "webhook_deliveries.redeliver.description";

    /// <summary>
    /// 操作 <c>my-webhook-subscriptions.list</c> 的说明
    /// </summary>
    public const string MyWebhookSubscriptionsListDescription = "my_webhook_subscriptions.list.description";

    /// <summary>
    /// 操作 <c>my-webhook-subscriptions.get</c> 的说明
    /// </summary>
    public const string MyWebhookSubscriptionsGetDescription = "my_webhook_subscriptions.get.description";

    /// <summary>
    /// 操作 <c>my-webhook-subscriptions.create</c> 的说明
    /// </summary>
    public const string MyWebhookSubscriptionsCreateDescription = "my_webhook_subscriptions.create.description";

    /// <summary>
    /// 操作 <c>my-webhook-subscriptions.update</c> 的说明
    /// </summary>
    public const string MyWebhookSubscriptionsUpdateDescription = "my_webhook_subscriptions.update.description";

    /// <summary>
    /// 操作 <c>my-webhook-subscriptions.set-status</c> 的说明
    /// </summary>
    public const string MyWebhookSubscriptionsSetStatusDescription = "my_webhook_subscriptions.set_status.description";

    /// <summary>
    /// 操作 <c>my-webhook-subscriptions.reset-secret</c> 的说明
    /// </summary>
    public const string MyWebhookSubscriptionsResetSecretDescription = "my_webhook_subscriptions.reset_secret.description";

    /// <summary>
    /// 操作 <c>my-webhook-subscriptions.delete</c> 的说明
    /// </summary>
    public const string MyWebhookSubscriptionsDeleteDescription = "my_webhook_subscriptions.delete.description";

    /// <summary>
    /// Webhook 推送地址不对
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string WebhookUrlInvalid = "openplatform.webhooks.url_invalid";

    /// <summary>
    /// Webhook 推送地址落在出站策略不允许的网段
    /// </summary>
    /// <remarks>
    /// 参数 <c>host</c>
    /// </remarks>
    public const string WebhookAddressDenied = "openplatform.webhooks.address_denied";

    /// <summary>
    /// 不是可订阅的事件类型
    /// </summary>
    /// <remarks>
    /// 参数 <c>value</c>
    /// </remarks>
    public const string WebhookEventTypeUnsupported = "openplatform.webhooks.event_type_unsupported";

    /// <summary>
    /// Webhook 订阅不存在
    /// </summary>
    public const string WebhookSubscriptionNotFound = "openplatform.webhook_subscriptions.not_found";

    /// <summary>
    /// 订阅没有启用，不能重推
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string WebhookSubscriptionNotEnabled = "openplatform.webhook_subscriptions.not_enabled";

    /// <summary>
    /// Webhook 订阅指定的所属账号不可用
    /// </summary>
    /// <remarks>
    /// 文案不带账号 ID，ID 只进详情
    /// </remarks>
    public const string WebhookOwnerInvalid = "openplatform.webhook_subscriptions.owner_invalid";

    /// <summary>
    /// Webhook 投递不存在
    /// </summary>
    public const string WebhookDeliveryNotFound = "openplatform.webhook_deliveries.not_found";

    /// <summary>
    /// 投递还在等待，不能重推
    /// </summary>
    public const string WebhookDeliveryPending = "openplatform.webhook_deliveries.pending";

    /// <summary>
    /// 订阅自动停用的站内通知标题
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>
    /// </remarks>
    public const string WebhookAutoDisabledTitle = "openplatform.webhooks.auto_disabled_title";

    /// <summary>
    /// 订阅自动停用的站内通知正文
    /// </summary>
    /// <remarks>
    /// 参数 <c>name</c>、<c>url</c>、<c>count</c>（连续失败次数）
    /// </remarks>
    public const string WebhookAutoDisabledContent = "openplatform.webhooks.auto_disabled_content";

    private static readonly Lazy<MessageCatalog> _catalog = new(static () => MessageCatalog.FromEmbeddedResources(CatalogName, typeof(OpenPlatformMessages)));

    /// <summary>
    /// 本包的消息目录（嵌入的 10 种区域文件）
    /// </summary>
    public static MessageCatalog Catalog => _catalog.Value;
}
