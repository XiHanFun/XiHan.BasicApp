// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Contracts.Webhooks;
using XiHan.BasicApp.OpenPlatform.Domain.Services;
using XiHan.BasicApp.OpenPlatform.Handlers;
using XiHan.BasicApp.OpenPlatform.Infrastructure;
using XiHan.BasicApp.OpenPlatform.Infrastructure.OAuth;
using XiHan.BasicApp.OpenPlatform.Infrastructure.Webhooks;
using XiHan.BasicApp.OpenPlatform.Jobs;
using XiHan.BasicApp.OpenPlatform.Middleware;
using XiHan.BasicApp.OpenPlatform.Queries;
using XiHan.BasicApp.OpenPlatform.Seeds;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Http;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Caching.Abstractions;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Protocols.Webhooks;
using XiHan.Framework.Protocols.Webhooks.Storage;
using XiHan.Framework.Scheduling.Abstractions;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Scheduling.Abstractions.Schedules;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Authentication;
using XiHan.Framework.Security.Abstractions.Permissions;

[assembly: AppPackage("OpenPlatform", AppPackageRanks.Platform)]

namespace XiHan.BasicApp.OpenPlatform;

/// <summary>
/// 开放平台能力包：签名开放接口与 OAuth / OIDC 服务端
/// </summary>
/// <remarks>
/// Tier 2：签名开放接口（<c>open.*</c> 操作）。宿主在 <c>UseXiHan()</c> 之前装 <see cref="OpenApiRequestBuffer.UseOpenApiRequestBuffer"/> 留下请求体原文，
/// Authenticate 阶段的 <see cref="RequestSigningMiddleware"/> 验签、解密与加密响应，凭证经 Contracts 的 <see cref="Contracts.Security.IApiCredentialDirectory"/> 取（Identity 实现），
/// 开放接口日志经 <see cref="Contracts.Auditing.OpenApiLogEntry"/> 交给 Auditing 落库。OAuth 应用（平台库实体）：平台的「应用管理」与个人中心的「我的应用」；OAuth 2.0 / OIDC 服务端（宿主映射 <see cref="OAuthEndpoints.MapOAuthServer"/>，同意经 <c>oauth-consents.*</c>，令牌只用于身份，id_token 的签名密钥经 <c>oauth-signing-keys.*</c> 轮换与停用）
/// 入站 Webhook 报文：替换框架适配器缺省的内存存储为平台库按月分表的 <see cref="InboundWebhookStore"/>，平台经 <c>inbound-webhooks.*</c> 查看与批量重放，过了保留期由作业清理；接收方的服务主体持有各包经 <see cref="WebhookReceiverPermissions"/> 声明的权限码（<see cref="InboundWebhookGrantSource"/>）
/// 出站 Webhook：两侧的订阅（<c>webhook-subscriptions.*</c>，个人中心的 <c>my-webhook-subscriptions.*</c>）与按月分表的投递记录（<c>webhook-deliveries.*</c>）；公开事件与 Contracts 的 <see cref="IWebhookDispatcher"/> 入队，每次尝试经框架的延迟消息排期，签名发出，按退避重试，连续失败达到阈值自动停用；投递记录过了保留期由作业清理
/// </remarks>
public sealed class OpenPlatformFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "openplatform",
        Package = "XiHan.BasicApp.OpenPlatform",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(OpenPlatformCapabilities.OpenPlatform, OpenPlatformCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authentication, SecurityCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
            new CapabilityRequirement(CachingCapabilities.Distributed, CachingCapabilities.Version),
            new CapabilityRequirement(SchedulingCapabilities.Jobs, SchedulingCapabilities.Version),
            new CapabilityRequirement(WebhooksProtocolCapabilities.Webhooks, WebhooksProtocolCapabilities.Version),
            new CapabilityRequirement(MessagingCapabilities.Queue, MessagingCapabilities.Version),
            new CapabilityRequirement(MessagingCapabilities.Delayed, MessagingCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Permissions = OpenPlatformPermissions.All.Select(static p => p.Code).ToList(),
            Pipeline =
            [
                new PipelineContribution(typeof(RequestSigningMiddleware).FullName!, PipelineStage.Authenticate) { After = [typeof(AuthenticationMiddleware).FullName!] },
                new PipelineContribution(typeof(ApiCredentialRateLimitMiddleware).FullName!, PipelineStage.Authorize),
            ],
        },
        Entry = typeof(OpenPlatformFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(OpenPlatformMessages.Catalog);
        context.Services.AddSingleton(static services => OpenPlatformOptions.FromConfiguration(services.GetRequiredService<IConfiguration>()));
        context.Services.AddScoped<OpenApiRequest>();
        context.Services.AddGeneratedRepositories();
        context.Services.AddScoped<OAuthAppService>();
        context.Services.AddScoped<OAuthAppQueries>();
        context.Services.AddScoped<OAuthAuthorizer>();
        context.Services.AddScoped<OAuthTokenService>();
        context.Services.AddSingleton<OAuthSigningKeys>();
        context.Services.AddScoped<OAuthSigningKeyService>();
        context.Services.AddJob<OAuthCleanupJob>(new JobName(OAuthCleanupJob.Name), JobSchedule.FromCron("30 3 * * *"));
        // 入站 Webhook 的报文存进平台库：不论特性装配的先后都顶替框架缺省的内存环形缓冲
        context.Services.Replace(ServiceDescriptor.Singleton<IInboundWebhookStore, InboundWebhookStore>());
        context.Services.AddScoped<InboundWebhookQueries>();
        context.Services.AddJob<InboundWebhookRetentionJob>(new JobName(InboundWebhookRetentionJob.Name), InboundWebhookRetentionJob.Schedule);
        context.Services.AddConfigCatalog("openplatform", [InboundWebhookRetentionJob.RetentionDaysConfig]);
        // 接收方的服务主体持有各包声明的权限码；构造一次即核对声明，码不在权限目录里或不属于声明的一侧在启动阶段就失败
        context.Services.AddSingleton<InboundWebhookGrants>();
        context.Services.AddSingleton<IPermissionGrantSource, InboundWebhookGrantSource>();
        context.AddStartupCheck(static services => _ = services.GetRequiredService<InboundWebhookGrants>());
        // 出站 Webhook：配置在装配时读（写错即启动失败）；投递记录随业务写入，每次尝试经延迟消息排期，公开事件转成投递
        var webhooks = OutboundWebhookOptions.FromConfiguration(context.Configuration);
        context.Services.AddSingleton(webhooks);
        context.Services.AddScoped<WebhookUrls>();
        context.Services.AddScoped<WebhookSubscriptionService>();
        context.Services.AddScoped<WebhookQueries>();
        context.Services.AddScoped<WebhookDispatcher>();
        context.Services.AddScoped<IWebhookDispatcher>(static sp => sp.GetRequiredService<WebhookDispatcher>());
        context.Services.AddScoped<WebhookSender>();
        // 推送地址是用户填的：连接过出站地址策略、不跟重定向，挂出站调用日志
        context.Services.AddHttpClient(WebhookSender.HttpClientName, client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd("XiHan.BasicApp-Webhooks");
            client.Timeout = webhooks.Timeout;
        }).UseSocketsHttpHandler(static (handler, services) =>
        {
            handler.AllowAutoRedirect = false;
            services.GetRequiredService<OutboundAddressPolicy>().Apply(handler);
        }).AddOutboundCallLog();
        context.Services.AddMessageHandler<WebhookDeliveryHandler>(WebhookDispatcher.DeliverTopic);
        context.Services.AddJob<WebhookDeliveryRetentionJob>(new JobName(WebhookDeliveryRetentionJob.Name), WebhookDeliveryRetentionJob.Schedule);
        context.Services.AddConfigCatalog("openplatform", [WebhookDeliveryRetentionJob.RetentionDaysConfig]);
        foreach (var item in PublicEvents.All)
        {
            context.Services.AddMessageHandler<PublicEventWebhookRelay>(item.Topic);
        }

        context.Services.AddSeeder<DemoOAuthSeeder>();
        context.Services.AddSeeder<DemoWebhookSeeder>();
        context.Services.AddPermissionCatalog("openplatform", OpenPlatformPermissions.All);
        // 字段安全：实体由响应类型生成，读、建、改的规则由 Access 的中间件统一套用
        OpenPlatformFieldSecurity.Register(context.Services);
        // 缓存管理只开放登记过的命名空间；签名请求的防重放随机数，属鉴权数据，只许删、不许改写
        context.Services.AddCacheNamespace("openplatform", CacheValueAccess.ReadOnly);
        context.Services.AddPageCatalog("openplatform", OpenPlatformPages.All);
        context.Services.AddConfigCatalog("openplatform", [ApiCredentialRateLimitSettings.Config]);
        foreach (var permission in OpenPlatformPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        context.AddMiddleware<RequestSigningMiddleware>(PipelineStage.Authenticate);
        context.Pipeline.After<RequestSigningMiddleware, AuthenticationMiddleware>();
        context.AddMiddleware<ApiCredentialRateLimitMiddleware>(PipelineStage.Authorize, Placement.Beginning);
        context.AddGeneratedOperations();
    }
}
