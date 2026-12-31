// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.BasicApp.Identity.Domain.Services;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Infrastructure.External;
using XiHan.BasicApp.Identity.Middleware;
using XiHan.BasicApp.Identity.Queries;
using XiHan.BasicApp.Identity.Seeds;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Http;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Caching.Abstractions;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.MultiTenancy.Abstractions;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Authentication;

[assembly: AppPackage("Identity", AppPackageRanks.Identity)]

namespace XiHan.BasicApp.Identity;

/// <summary>
/// 身份能力包：用户、账号安全与登录会话
/// </summary>
/// <remarks>
/// 属于 Tier 1。签发访问令牌（框架 <c>Security.Jwt</c> 校验），会话门禁在 Authenticate 阶段排在 JWT 之后
/// 装配显式：仓储、服务、种子、权限、操作、中间件都在这里登记，没有约定扫描
/// </remarks>
public sealed class IdentityFeature : IFeature
{
    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "identity",
        Package = "XiHan.BasicApp.Identity",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(IdentityCapabilities.Identity, IdentityCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authentication, SecurityCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(MultiTenancyCapabilities.Context, MultiTenancyCapabilities.Version),
            new CapabilityRequirement(CachingCapabilities.Distributed, CachingCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Pipeline = [new PipelineContribution(typeof(SessionGateMiddleware).FullName!, PipelineStage.Authenticate) { After = [typeof(AuthenticationMiddleware).FullName!] }],
            Permissions = IdentityPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(IdentityFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(IdentityMessages.Catalog);

        // 公开事件（Contracts 的 PublicEvents）：随用户写入进发件箱，主体是用户 ID；登记后 Webhook 订阅才列出，显示名在本包的消息目录
        context.Services.AddDomainEvent(Topics.IdentityUserCreated, Topics.IdentityUserCreated, PublicEventsJsonContext.Default.UserCreated, static e => e.UserId.ToString());
        context.Services.AddDomainEvent(Topics.IdentityUserStatusChanged, Topics.IdentityUserStatusChanged, PublicEventsJsonContext.Default.UserStatusChanged, static e => e.UserId.ToString());
        context.Services.AddPublicEvent(Topics.IdentityUserCreated).AddPublicEvent(Topics.IdentityUserStatusChanged);
        context.Services.AddSingleton(IdentityOptions.FromConfiguration(context.Configuration));
        // 仓储登记由 Persistence.Generators 从实体类生成
        context.Services.AddGeneratedRepositories();
        context.Services.AddSingleton<AccessTokenIssuer>();
        context.Services.AddSingleton<SessionGate>();
        context.Services.AddSingleton<UserSettingEntries>();
        context.Services.AddSingleton<LoginAttempts>();
        context.Services.TryAddSingleton<ICaptchaCodeSource, RandomCaptchaCodes>();
        context.Services.AddSingleton<Captchas>();
        context.Services.AddSingleton<LoginThrottle>();
        context.Services.AddSingleton<TwoFactorTickets>();
        context.Services.AddSingleton<VerificationCodes>();
        context.Services.AddScoped<ContactCodes>();
        context.Services.AddSingleton<TotpEnrollments>();
        context.Services.AddScoped<SystemName>();
        context.Services.AddScoped<LoginSessions>();
        context.Services.AddScoped<TwoFactorEnforcement>();
        context.Services.AddScoped<SecurityNotices>();
        // 设备 Cookie：宿主在 UseXiHan() 之前装 UseDeviceCookie，按请求填进来、操作记下要写回的
        context.Services.AddScoped<DeviceCookie>();
        context.Services.AddScoped<UserDevices>();
        context.Services.AddScoped<UserAccountService>();
        // 替别人管理账号：用户管理与 Access 的子账号共用
        context.Services.AddScoped<UserAdministrationService>();
        context.Services.AddScoped<SideUsers>();
        context.Services.AddScoped<UserQueries>();
        context.Services.AddReportDataset<UserReportDataset>(UserReportDataset.Definition);
        context.Services.AddScoped<SessionQueries>();
        context.Services.AddScoped<ApiCredentialQueries>();
        context.Services.AddScoped<ExternalPartyQueries>();
        context.Services.AddSingleton<ExternalCategories>();
        context.Services.AddScoped<ExternalPartyService>();
        context.Services.AddScoped<ILoginGuard, ExternalPartyLoginGuard>();
        context.Services.AddScoped<LoginIpAllowListService>();
        context.Services.AddScoped<ILoginGuard, LoginIpGuard>();
        context.Services.AddDataScopeDimension<ExternalPartyDimension>();
        context.Services.AddTelegramBindingOwner<ExternalPartyTelegramOwner>();
        context.Services.AddScoped<IWorkbenchWidgetProvider, IdentityWidgets>();
        // 绕过内核管道的实时 Hub 用同一份会话判定
        context.Services.AddSingleton<ISessionStatus, SessionStatus>();
        context.Services.AddScoped<ISessionHistory, SessionHistory>();
        // 通知找人：一侧的全部账号与指定用户（指定用户也是其他来源的最后一道筛）
        context.Services.AddScoped<IRecipientSource, AllUsersRecipientSource>();
        context.Services.AddScoped<IRecipientSource, UserRecipientSource>();
        context.Services.AddScoped<IUserDirectory, UserDirectory>();
        context.Services.AddScoped<IUserLocales, UserLocales>();
        // 通知偏好：Notification 发布与扇出时按它过滤接收人
        context.Services.AddScoped<INotificationPreferences, NotificationPreferences>();
        context.Services.AddScoped<ApiCredentialService>();
        context.Services.AddScoped<ProfileAvatars>();
        context.Services.AddScoped<PasskeyCeremonies>();
        context.Services.AddSingleton(ExternalLoginOptions.FromConfiguration(context.Configuration));
        context.Services.AddHttpClient(ExternalLoginFlow.HttpClientName, static client =>
        {
            // GitHub 不带 User-Agent 即 403
            client.DefaultRequestHeaders.UserAgent.ParseAdd("XiHan.BasicApp");
            client.Timeout = TimeSpan.FromSeconds(15);
        }).UseSocketsHttpHandler(static (handler, services) => services.GetRequiredService<OutboundAddressPolicy>().Apply(handler)).AddOutboundCallLog();
        foreach (var provider in (IExternalLoginProvider[])[new GoogleProvider(), new MicrosoftProvider(), new GitHubProvider(), new GitLabProvider(), new GiteeProvider(), new QqProvider(), new WeChatProvider(), new WeComProvider(), new LarkProvider(), new DingTalkProvider()])
        {
            context.Services.AddSingleton(provider);
        }

        context.Services.AddSingleton<ExternalLoginProviders>();
        context.Services.AddSingleton<IApiCredentialDirectory, ApiCredentialDirectory>();
        context.Services.AddSingleton<IExternalPartyDirectory, ExternalPartyDirectory>();
        context.Services.AddSeeder<PlatformIdentitySeeder>();
        context.Services.AddSeeder<DemoIdentitySeeder>();
        // 权限目录与页面登记：Access 汇总成权限目录、菜单种子与 auth.permissions 的菜单树
        context.Services.AddPermissionCatalog("identity", IdentityPermissions.All);
        // 缓存管理只开放登记过的命名空间；验证码、会话与两步验证的缓存，属鉴权数据，只许删、不许改写
        context.Services.AddCacheNamespace("identity", CacheValueAccess.Hidden);
        context.Services.AddPageCatalog("identity", IdentityPages.All);
        // 内建参数：Settings 据此写参数种子
        context.Services.AddConfigCatalog("identity", [LoginMethods.Config, SingleDeviceLogin.Config, PasswordSettings.Config, TwoFactorPolicy.Config, SecurityAlertSettings.Config, ImpersonationSettings.Config]);
        // 内建字典：Settings 据此写字典种子；外部主体的类别是它的项，归运营维护
        context.Services.AddDictCatalog("identity", [ExternalCategories.Dict]);
        IdentityFieldSecurity.Register(context.Services);
        // 权限码先登记，操作契约才能引用；未登记的权限码在装配时报错
        foreach (var permission in IdentityPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        // 同阶段的基准次序按归属（清单 ID）字符串序排，identity 会排在 security.jwt 之前：显式声明在认证中间件之后，先认出主体，再核对会话
        context.AddMiddleware<SessionGateMiddleware>(PipelineStage.Authenticate);
        context.Pipeline.After<SessionGateMiddleware, AuthenticationMiddleware>();
        // 操作登记由 Kernel.Generators 从 [Operation] 生成（含请求 / 响应 JSON Schema）
        context.AddGeneratedOperations();
    }
}
