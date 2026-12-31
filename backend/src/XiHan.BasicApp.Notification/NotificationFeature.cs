// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Caching;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Reporting;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure;
using XiHan.BasicApp.Notification.Infrastructure.Telegram;
using XiHan.BasicApp.Notification.Jobs;
using XiHan.BasicApp.Notification.Middleware;
using XiHan.BasicApp.Notification.Queries;
using XiHan.BasicApp.Notification.Seeds;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Caching.Abstractions;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.MultiTenancy.Abstractions;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Protocols.Webhooks;
using XiHan.Framework.Scheduling.Abstractions;
using XiHan.Framework.Scheduling.Abstractions.Jobs;
using XiHan.Framework.Security.Abstractions;

[assembly: AppPackage("Notification", AppPackageRanks.Platform)]

namespace XiHan.BasicApp.Notification;

/// <summary>
/// 通知能力包（Tier 2）
/// </summary>
/// <remarks>
/// 通知公告（租户库实体，平台一侧租户为 <c>platform</c>）与收件箱。接收人经 Contracts 的 <see cref="Contracts.Users.IRecipientSource"/> 解析
/// （Identity、Access、Organization 实现），推送经 <see cref="Contracts.Realtime.IRealtimePush"/>
/// 邮件与短信：消息模板、渠道配置（平台库实体，随所属侧）与发送记录，经 Contracts 的 <see cref="IMessageSender"/> 入队，由后台循环（<see cref="MessageDispatcher"/>）发出；钉钉、飞书与企业微信的群机器人按本侧每个服务商的缺省机器人广播，平台一侧另发到各 Telegram 机器人的广播群，同一个循环发出
/// Telegram 机器人的交互（平台托管）：<see cref="TelegramBotManager"/> 按平台设置走 Webhook（入站 Webhook 的接收方 <see cref="TelegramWebhookReceiver"/>，报文进入站报文存储、可重放）或长轮询，
/// <see cref="TelegramDispatcher"/> 路由到命令、回调、内联查询等处理器（内置 <c>/start</c> <c>/help</c> <c>/myid</c> <c>/bind</c> <c>/language</c>），出站经 <see cref="TelegramNotifier"/> 重试并审计；
/// 长轮询按框架调度的领导租约选主，多实例只有一个轮询
/// 群间中转（<see cref="TelegramRelay"/>）按规则把一个群里指定的人或机器人说的话转到另一个群，再把那边的回复带回来
/// 群绑定（<see cref="TelegramChatBindingService"/>）把群绑到某一侧的业务主体，主体类型由业务包经 Contracts 的 <see cref="ITelegramBindingOwner"/> 登记，处理器从上下文拿到绑定
/// </remarks>
public sealed class NotificationFeature : IHostedFeature, IDisposable
{
    private CancellationTokenSource? _stopping;
    private Task? _loop;
    private Task? _telegram;
    private Task? _relay;

    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "notification",
        Package = "XiHan.BasicApp.Notification",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Stable,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(NotificationCapabilities.Notification, NotificationCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(MultiTenancyCapabilities.Context, MultiTenancyCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
            new CapabilityRequirement(CachingCapabilities.Distributed, CachingCapabilities.Version),
            new CapabilityRequirement(SchedulingCapabilities.Jobs, SchedulingCapabilities.Version),
            new CapabilityRequirement(SchedulingCapabilities.Leader, SchedulingCapabilities.Version),
            new CapabilityRequirement(WebhooksProtocolCapabilities.Webhooks, WebhooksProtocolCapabilities.Version),
        ],
        Contributes = new Contributions
        {
            Pipeline =
            [
                new PipelineContribution(typeof(PublishProgressMiddleware).FullName!, PipelineStage.Transaction) { Before = [typeof(UnitOfWorkMiddleware).FullName!] },
                new PipelineContribution(typeof(BroadcastDispatchMiddleware).FullName!, PipelineStage.Transaction) { Before = [typeof(UnitOfWorkMiddleware).FullName!] },
            ],
            Permissions = NotificationPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(NotificationFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(NotificationMessages.Catalog);
        context.Services.AddBotTemplates(NotificationBotTemplates.Catalog);
        context.Services.AddGeneratedRepositories();
        // 登录提醒这类系统通知、平台群发来的副本不算租户的业务数据；收件箱跟着通知走，看通知那张表就够
        context.Services.CountTenantData<SysNotification>(static n => !n.IsSystem && n.SourceNotificationId == null);
        context.Services.IgnoreTenantData<SysUserNotification>();
        context.Services.AddScoped<NotificationService>();
        context.Services.AddScoped<BroadcastSignal>();
        context.Services.AddScoped<InboxService>();
        context.Services.AddScoped<NotificationQueries>();
        context.Services.AddReportDataset<NotificationReportDataset>(NotificationReportDataset.Definition);
        context.Services.AddScoped<InboxQueries>();
        context.Services.AddSingleton(static services => NotificationOptions.FromConfiguration(services.GetRequiredService<IConfiguration>()));
        context.Services.AddHttpClient();
        // 群机器人的 Webhook 是用户填的地址（两侧都能配），客户端名取传输类的类型名
        foreach (var bot in new[] { nameof(DingTalkBotTransport), nameof(LarkBotTransport), nameof(WeComBotTransport) })
        {
            // 不记请求日志：飞书的令牌在路径里，缺省的日志处理器只遮查询串
            context.Services.AddHttpClient(bot).RemoveAllLoggers().UseSocketsHttpHandler(static (handler, services) => services.GetRequiredService<OutboundAddressPolicy>().Apply(handler));
        }

        context.Services.AddScoped<MessageTemplateService>();
        context.Services.AddSingleton<MessageTemplateEntries>();
        context.Services.AddSingleton<BotTemplateRegistry>();
        context.Services.AddSingleton<ShippedTemplates>();
        context.Services.AddScoped<BotTemplates>();
        context.Services.AddScoped<ChannelConfigService>();
        context.Services.AddScoped<MessageRecordService>();
        context.Services.AddScoped<MessagingQueries>();
        context.Services.AddScoped<IWorkbenchWidgetProvider, NotificationWidgets>();
        context.Services.AddScoped<IInboxDelivery, InboxDelivery>();
        context.Services.AddScoped<BotConfigService>();
        context.Services.AddScoped<TelegramBotService>();
        context.Services.AddScoped<MessageBrand>();
        context.Services.AddScoped<IBotMessenger, BotBroadcaster>();
        context.Services.AddSingleton<MessageDispatchSignal>();
        context.Services.AddScoped<IMessageSender, MessageSender>();
        // 测试与宿主可先登记自己的通道替换真实的 SMTP / 云厂商
        context.Services.TryAddSingleton<IEmailTransport, SmtpEmailTransport>();
        context.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ISmsTransport, AliyunSmsTransport>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Singleton<ISmsTransport, TencentSmsTransport>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IBotTransport, DingTalkBotTransport>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IBotTransport, LarkBotTransport>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IBotTransport, WeComBotTransport>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Singleton<IBotTransport, TelegramBotTransport>());
        context.Services.AddSingleton(static services => TelegramOptions.FromConfiguration(services.GetRequiredService<IConfiguration>()));
        context.Services.TryAddSingleton<ITelegramHttp, TelegramHttp>();
        context.Services.AddSingleton<TelegramApi>();
        context.Services.AddSingleton<TelegramRuntime>();
        context.Services.AddSingleton<TelegramNotifier>();
        context.Services.AddSingleton<TelegramRelayRules>();
        context.Services.AddSingleton<TelegramRelayRecords>();
        context.Services.AddSingleton<TelegramRelay>();
        context.Services.AddScoped<TelegramRelayRuleService>();
        context.Services.AddSingleton<TelegramDispatcher>();
        context.Services.AddSingleton<TelegramBotManager>();
        context.Services.AddWebhookReceiver<TelegramWebhookReceiver>(TelegramWebhookReceiver.Kind);
        context.Services.AddScoped<TelegramConversationStore>();
        context.Services.AddSingleton<TelegramChatBindingCache>();
        context.Services.AddSingleton<TelegramChatLanguages>();
        context.Services.AddScoped<TelegramChatBindingService>();
        context.Services.AddScoped<TelegramChatBindingQueries>();
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCommandHandler, StartCommandHandler>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCommandHandler, HelpCommandHandler>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCommandHandler, MyIdCommandHandler>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCommandHandler, BindCommandHandler>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCommandHandler, LanguageCommandHandler>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCallbackHandler, LanguageCommandHandler>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramCallbackHandler, BotMessageActionHandler>());
        context.Services.TryAddEnumerable(ServiceDescriptor.Scoped<ITelegramMessageHandler, GroupTranslationHandler>());
        context.Services.AddSingleton<MessageDispatcher>();
        context.Services.AddSeeder<MessageTemplateSeeder>();
        context.Services.AddSeeder<DemoNotificationSeeder>();
        context.Services.AddSeeder<DemoChannelSeeder>();
        context.Services.AddSeeder<DemoNoticeSeeder>();
        context.Services.AddSeeder<DemoBroadcastSeeder>();
        context.Services.AddPermissionCatalog("notification", NotificationPermissions.All);
        // 字段安全：实体由响应类型生成，读、建、改的规则由 Access 的中间件统一套用
        NotificationFieldSecurity.Register(context.Services);
        // 缓存管理只开放登记过的命名空间
        context.Services.AddCacheNamespace("notification", CacheValueAccess.Editable);
        context.Services.AddPageCatalog("notification", NotificationPages.All);
        context.Services.AddConfigCatalog("notification", [TelegramSettings.Config, TelegramSettings.SecretConfig, MessageRetentionJob.RetentionDaysConfig]);
        context.Services.AddJob<MessageRetentionJob>(new JobName(MessageRetentionJob.Name), MessageRetentionJob.Schedule);
        context.Services.AddJob<BroadcastDeliveryJob>(new JobName(BroadcastDeliveryJob.Name), BroadcastDeliveryJob.Schedule);
        context.Services.AddJob<BroadcastStatsJob>(new JobName(BroadcastStatsJob.Name), BroadcastStatsJob.Schedule);
        foreach (var permission in NotificationPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        // 发布进度的开始与失败要在事务之外立即发出：排在 Transaction 阶段开头，并显式排在框架工作单元中间件之前
        context.AddMiddleware<PublishProgressMiddleware>(PipelineStage.Transaction, Placement.Beginning);
        context.Pipeline.Before<PublishProgressMiddleware, UnitOfWorkMiddleware>();
        // 群发的投递作业要等投递行提交后再入队：同样排在工作单元之外
        context.AddMiddleware<BroadcastDispatchMiddleware>(PipelineStage.Transaction, Placement.Beginning);
        context.Pipeline.Before<BroadcastDispatchMiddleware, UnitOfWorkMiddleware>();
        context.AddGeneratedOperations();
    }

    /// <inheritdoc />
    public async Task StartAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var dispatcher = services.GetRequiredService<MessageDispatcher>();
        // 上个进程发到一半的记录改回排队中
        await dispatcher.RecoverAsync(cancellationToken).ConfigureAwait(false);
        // 启动发送循环，只起不等；停止时靠这个信号让它退出
        _stopping = new CancellationTokenSource();
        _loop = dispatcher.RunAsync(_stopping.Token);

        // 模板文件缺语言、写错，或两个包登记了同一个机器人模板，启动即报错
        _ = services.GetRequiredService<ShippedTemplates>();
        // 处理器登记有误（命令或 action 重复、正则写错）、绑定主体的类型写错或重复、按钮动作重复，启动即报错
        await using (var scope = services.CreateAsyncScope())
        {
            _ = new TelegramCatalog(
                scope.ServiceProvider.GetServices<ITelegramCommandHandler>(),
                scope.ServiceProvider.GetServices<ITelegramCallbackHandler>(),
                scope.ServiceProvider.GetServices<ITelegramInlineQueryHandler>(),
                scope.ServiceProvider.GetServices<ITelegramStartPayloadHandler>(),
                scope.ServiceProvider.GetServices<ITelegramReplyHandler>(),
                scope.ServiceProvider.GetServices<ITelegramMessageHandler>(),
                scope.ServiceProvider.GetServices<ITelegramStateHandler>());
            TelegramChatBindingService.EnsureValid(scope.ServiceProvider.GetServices<ITelegramBindingOwner>());
            BotMessageActionHandler.EnsureValid(scope.ServiceProvider.GetServices<IBotAction>());
        }

        // 登记核对过了再启动机器人托管，同一个停止信号
        _telegram = services.GetRequiredService<TelegramBotManager>().RunAsync(_stopping.Token);
        // 中转里没等到回复的，由它回一句提示
        _relay = services.GetRequiredService<TelegramRelay>().RunAsync(_stopping.Token);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // 没启动过或已经停过，没什么可停的
        if (_stopping is null || _loop is null)
        {
            return;
        }

        // 先发停止信号，再等各个循环各自收尾：机器人托管退出前要停掉机器人、交出轮询租约
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        if (_relay is not null)
        {
            await _relay.ConfigureAwait(false);
            _relay = null;
        }

        if (_telegram is not null)
        {
            await _telegram.ConfigureAwait(false);
            _telegram = null;
        }

        _stopping.Dispose();
        _stopping = null;
        _loop = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _stopping?.Dispose();
        _stopping = null;
    }
}
