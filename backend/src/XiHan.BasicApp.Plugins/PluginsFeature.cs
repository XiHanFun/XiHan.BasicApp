// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Events;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Contracts.Printing;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Workbench;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.BasicApp.Plugins.Domain.Services;
using XiHan.BasicApp.Plugins.Infrastructure;
using XiHan.BasicApp.Plugins.Middleware;
using XiHan.BasicApp.Plugins.Queries;
using XiHan.BasicApp.Runtime;
using XiHan.Framework.Kernel;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Kernel.Plugins;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Persistence.Abstractions;
using XiHan.Framework.Persistence.Abstractions.UnitOfWork;
using XiHan.Framework.Plugins.OutOfProcess;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;
using XiHan.Framework.Protocols.Http.OpenApi;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Permissions;

[assembly: AppPackage("Plugins", AppPackageRanks.Module)]

namespace XiHan.BasicApp.Plugins;

/// <summary>
/// 插件模块（Tier 3，可选）
/// </summary>
/// <remarks>
/// 平台上传插件包（<c>.xhplugin</c>），核对之后连同批准的授予安装；插件在框架的进程外插件宿主里运行（见 <c>docs/mastery/plugins.md</c>）
/// 启动时（结构升级之后、种子之前）按库把启用的插件加载到本节点，对齐完成之前节点不就绪；管理操作提交后本节点立即再对齐并广播，其他节点收到后各自对齐；另有定时对齐补上漏掉的广播（<see cref="PluginReconciler"/>）
/// 宿主按 <c>BasicApp:Modules:Plugins:Enabled</c> 决定是否装配；关掉后权限目录与操作都不在
/// </remarks>
public sealed class PluginsFeature : IHostedFeature, IDisposable
{
    private CancellationTokenSource? _stopping;
    private Task? _watch;

    /// <inheritdoc />
    public Manifest Manifest { get; } = new()
    {
        Id = AppInfo.ManifestIdPrefix + "plugins",
        Package = "XiHan.BasicApp.Plugins",
        Version = AppInfo.Version,
        Primitives = 1,
        Stability = Stability.Preview,
        Kind = ManifestKind.Capability,
        Provides = [new CapabilityDeclaration(PluginsCapabilities.Plugins, PluginsCapabilities.Version)],
        Requires =
        [
            new CapabilityRequirement(KernelCapabilities.Hosting, KernelCapabilities.Version),
            new CapabilityRequirement(PersistenceCapabilities.Relational, PersistenceCapabilities.Version),
            new CapabilityRequirement(SecurityCapabilities.Authorization, SecurityCapabilities.Version),
            new CapabilityRequirement(RuntimeCapabilities.Runtime, RuntimeCapabilities.Version),
            new CapabilityRequirement(MessagingCapabilities.Queue, MessagingCapabilities.Version),
            new CapabilityRequirement(OutOfProcessPluginsFeature.Capability, 1),
        ],
        Contributes = new Contributions
        {
            Pipeline = [new PipelineContribution(typeof(PluginReconcileMiddleware).FullName!, PipelineStage.Transaction) { Before = [typeof(UnitOfWorkMiddleware).FullName!] }],
            Permissions = PluginsPermissions.All.Select(static p => p.Code).ToList(),
        },
        Entry = typeof(PluginsFeature).FullName,
    };

    /// <inheritdoc />
    public void Configure(FeatureContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Services.AddMessageCatalog(PluginsMessages.Catalog);
        context.Services.AddGeneratedRepositories();
        context.Services.AddSingleton(static services => PluginsOptions.FromConfiguration(services.GetRequiredService<IConfiguration>(), services.GetService<IHostEnvironment>()));
        context.Services.AddSingleton<PluginTrust>();
        context.Services.AddScoped<PluginInspector>();
        context.Services.AddScoped<PluginService>();
        context.Services.AddScoped<PluginQueries>();

        // 已加载插件的权限码进已登记的权限，回调权限码给插件主体，数据范围按批准的授予
        context.Services.AddSingleton<PluginRuntimeCatalog>();
        context.Services.AddSingleton<IRuntimePermissionSource>(static sp => sp.GetRequiredService<PluginRuntimeCatalog>());
        context.Services.AddSingleton<IPluginDataScopes>(static sp => sp.GetRequiredService<PluginRuntimeCatalog>());
        // 插件贡献的打印数据源：打印的注册表与启动时登记的合在一起列出与查找
        context.Services.AddSingleton<IRuntimePrintDataSources>(static sp => sp.GetRequiredService<PluginRuntimeCatalog>());
        context.Services.AddSingleton<IPermissionGrantSource, PluginGrantSource>();

        // 插件宿主按隔离级别取键控服务；测试可以先登记替身，这里只在没登记时补上框架的进程外宿主
        context.Services.TryAddKeyedSingleton<IPluginHost>(PluginIsolation.OutOfProcess, static (services, _) => services.GetRequiredService<OutOfProcessPluginHost>());
        context.Services.AddSingleton<PluginPages>();
        context.Services.AddSingleton<IRuntimePageSource>(static sp => sp.GetRequiredService<PluginPages>());
        // 每个已加载的插件一组接口文档，随加载与卸载出现与撤回
        context.Services.AddSingleton<IOpenApiGroupSource, PluginOpenApiGroups>();
        // 插件贡献的工作台小组件：工作台按作用域汇总各包的提供方，取数在当前调用里执行插件的操作
        context.Services.AddSingleton<PluginInvocations>();
        context.Services.AddScoped<IWorkbenchWidgetProvider, PluginWidgets>();

        // 审批业务：Workflow 的登记表每次构造时把插件的业务合进来；发起与撤回是插件回调的两个操作
        context.Services.AddSingleton<IRuntimeWorkflowBusinesses, PluginWorkflowBusinesses>();

        // 公开事件：插件全部在运行期加载，宿主只在配置阶段向消息代理订阅，所以先为每个公开事件以竞争方式订阅；投给哪个插件按握手决定，加载时核对是否批准过
        foreach (var item in PublicEvents.All)
        {
            context.Services.AddOutOfProcessPluginSubscription(item.Topic);
        }
        context.Services.AddSingleton<PluginCache>();
        context.Services.AddSingleton<PluginReconciler>();
        context.Services.AddScoped<PluginChanges>();
        // 改动提交后广播给其他节点，各节点各收一份
        context.Services.AddSingleton<PluginBroadcast>();
        context.Services.AddMessageHandler<PluginChangedHandler>(PluginBroadcast.Topic, SubscriptionMode.Broadcast);
        context.Services.AddSingleton<IHealthContributor, PluginsHealthContributor>();
        context.Services.AddPermissionCatalog("plugins", PluginsPermissions.All);
        context.Services.AddPageCatalog("plugins", PluginsPages.All);
        foreach (var permission in PluginsPermissions.All)
        {
            context.AddPermission(permission.ToDefinition());
        }

        // 对齐要落在工作单元提交之后：排在 Transaction 阶段开头，并显式排在框架工作单元中间件之前
        context.AddMiddleware<PluginReconcileMiddleware>(PipelineStage.Transaction, Placement.Beginning);
        context.Pipeline.Before<PluginReconcileMiddleware, UnitOfWorkMiddleware>();
        context.AddGeneratedOperations();
    }

    /// <inheritdoc />
    public async Task StartAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var reconciler = services.GetRequiredService<PluginReconciler>();
        // 先对齐一次再算启动完成，之后由后台的定时对齐补上漏掉的广播
        await reconciler.ReconcileAsync(cancellationToken).ConfigureAwait(false);
        _stopping = new CancellationTokenSource();
        _watch = reconciler.WatchAsync(_stopping.Token);
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        // 没启动过就没有可停的
        if (_stopping is null || _watch is null)
        {
            return;
        }

        // 先取消定时对齐并等它收尾，再释放
        await _stopping.CancelAsync().ConfigureAwait(false);
        await _watch.ConfigureAwait(false);
        _stopping.Dispose();
        _stopping = null;
        _watch = null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _stopping?.Dispose();
        _stopping = null;
    }
}
