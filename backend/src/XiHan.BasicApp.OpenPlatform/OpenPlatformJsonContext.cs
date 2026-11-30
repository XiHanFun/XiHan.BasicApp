// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Serialization;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.OpenPlatform.Operations.InboundWebhooks;
using XiHan.BasicApp.OpenPlatform.Operations.MyOauthApps;
using XiHan.BasicApp.OpenPlatform.Operations.MyWebhookSubscriptions;
using XiHan.BasicApp.OpenPlatform.Operations.OauthApps;
using XiHan.BasicApp.OpenPlatform.Operations.OauthConsents;
using XiHan.BasicApp.OpenPlatform.Operations.OauthSigningKeys;
using XiHan.BasicApp.OpenPlatform.Operations.Open;
using XiHan.BasicApp.OpenPlatform.Operations.WebhookDeliveries;
using XiHan.BasicApp.OpenPlatform.Operations.WebhookSubscriptions;

namespace XiHan.BasicApp.OpenPlatform;

/// <summary>
/// 开放平台包操作的请求 / 响应的序列化上下文
/// </summary>
/// <remarks>
/// 源生成；枚举按字符串
/// </remarks>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    NumberHandling = JsonNumberHandling.AllowReadingFromString,
    UseStringEnumConverter = true)]
[JsonSerializable(typeof(OpenPingRequest))]
[JsonSerializable(typeof(OpenPingResponse))]
[JsonSerializable(typeof(OpenEchoRequest))]
[JsonSerializable(typeof(OpenEchoResponse))]
[JsonSerializable(typeof(PageRequest))]
[JsonSerializable(typeof(PageResult<OAuthAppResponse>))]
[JsonSerializable(typeof(BatchResult))]
[JsonSerializable(typeof(OAuthAppResponse))]
[JsonSerializable(typeof(OAuthAppSecretResponse))]
[JsonSerializable(typeof(CreateOAuthAppRequest))]
[JsonSerializable(typeof(UpdateOAuthAppRequest))]
[JsonSerializable(typeof(OAuthAppIdRequest))]
[JsonSerializable(typeof(OAuthAppIdsRequest))]
[JsonSerializable(typeof(MyOAuthAppsRequest))]
[JsonSerializable(typeof(MyOAuthAppsResponse))]
[JsonSerializable(typeof(CreateMyOAuthAppRequest))]
[JsonSerializable(typeof(UpdateMyOAuthAppRequest))]
[JsonSerializable(typeof(OAuthAuthorizeRequest))]
[JsonSerializable(typeof(OAuthConsentPreviewResponse))]
[JsonSerializable(typeof(OAuthConsentRedirectResponse))]
[JsonSerializable(typeof(OAuthConsentsRequest))]
[JsonSerializable(typeof(OAuthConsentResponse))]
[JsonSerializable(typeof(OAuthConsentsResponse))]
[JsonSerializable(typeof(RevokeOAuthConsentRequest))]
[JsonSerializable(typeof(RevokeOAuthConsentResponse))]
[JsonSerializable(typeof(OAuthSigningKeysRequest))]
[JsonSerializable(typeof(OAuthSigningKeyIdRequest))]
[JsonSerializable(typeof(OAuthSigningKeysResponse))]
[JsonSerializable(typeof(PageResult<InboundWebhookResponse>))]
[JsonSerializable(typeof(InboundWebhookIdRequest))]
[JsonSerializable(typeof(InboundWebhookDetailResponse))]
[JsonSerializable(typeof(ReplayInboundWebhooksRequest))]
[JsonSerializable(typeof(PageResult<WebhookSubscriptionResponse>))]
[JsonSerializable(typeof(WebhookSubscriptionResponse))]
[JsonSerializable(typeof(WebhookSubscriptionSecretResponse))]
[JsonSerializable(typeof(CreateWebhookSubscriptionRequest))]
[JsonSerializable(typeof(UpdateWebhookSubscriptionRequest))]
[JsonSerializable(typeof(SetWebhookSubscriptionStatusRequest))]
[JsonSerializable(typeof(WebhookSubscriptionIdRequest))]
[JsonSerializable(typeof(WebhookSubscriptionIdsRequest))]
[JsonSerializable(typeof(WebhookEventTypesRequest))]
[JsonSerializable(typeof(WebhookEventTypesResponse))]
[JsonSerializable(typeof(PageResult<WebhookDeliveryResponse>))]
[JsonSerializable(typeof(WebhookDeliveryIdRequest))]
[JsonSerializable(typeof(WebhookDeliveryDetailResponse))]
[JsonSerializable(typeof(RedeliverWebhookDeliveriesRequest))]
[JsonSerializable(typeof(MyWebhookSubscriptionsRequest))]
[JsonSerializable(typeof(MyWebhookSubscriptionsResponse))]
[JsonSerializable(typeof(CreateMyWebhookSubscriptionRequest))]
[JsonSerializable(typeof(UpdateMyWebhookSubscriptionRequest))]
public sealed partial class OpenPlatformJsonContext : JsonSerializerContext;
