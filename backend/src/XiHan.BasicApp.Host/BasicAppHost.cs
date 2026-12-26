// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.VectorData;
using Scalar.AspNetCore;
using XiHan.BasicApp.Access;
using XiHan.BasicApp.AI;
using XiHan.BasicApp.Auditing;
using XiHan.BasicApp.Chat;
using XiHan.BasicApp.CodeGeneration;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Files;
using XiHan.BasicApp.Forms;
using XiHan.BasicApp.Host.Endpoints;
using XiHan.BasicApp.Identity;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Identity.Infrastructure.External;
using XiHan.BasicApp.Maintenance;
using XiHan.BasicApp.Notification;
using XiHan.BasicApp.OpenPlatform;
using XiHan.BasicApp.OpenPlatform.Infrastructure;
using XiHan.BasicApp.OpenPlatform.Infrastructure.OAuth;
using XiHan.BasicApp.Plugins;
using XiHan.BasicApp.Printing;
using XiHan.BasicApp.Reporting;
using XiHan.BasicApp.Runtime;
using XiHan.BasicApp.Runtime.Middleware;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Organization;
using XiHan.BasicApp.Realtime;
using XiHan.BasicApp.Settings;
using XiHan.BasicApp.Tenancy;
using XiHan.BasicApp.Workbench;
using XiHan.BasicApp.Workflow;
using XiHan.Framework.AI.OpenAI;
using XiHan.Framework.AI.Mcp;
using XiHan.Framework.AI.VectorData;
using XiHan.Framework.Auditing.Database;
using XiHan.Framework.Caching.Hybrid;
using XiHan.Framework.Caching.Redis;
using XiHan.Framework.Hosting.AspNetCore;
using XiHan.Framework.Hosting.AspNetCore.Blobs;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;
using XiHan.Framework.Localization.Database;
using XiHan.Framework.Messaging.Abstractions.Outbox;
using XiHan.Framework.Messaging.RabbitMQ;
using XiHan.Framework.Messaging.Redis;
using XiHan.Framework.MultiTenancy.Database;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Plugins.OutOfProcess;
using XiHan.Framework.Profiles.Full;
using XiHan.Framework.Protocols.CloudEvents.Inbound;
using XiHan.Framework.Protocols.Grpc.Services;
using XiHan.Framework.Protocols.Http.OpenApi;
using XiHan.Framework.Protocols.Http.Routing;
using XiHan.Framework.Protocols.Mcp.Transports;
using XiHan.Framework.Protocols.Webhooks;
using XiHan.Framework.Protocols.Webhooks.Inbound;
using XiHan.Framework.Scheduling.Database;
using XiHan.Framework.Workflow.Database;
using XiHan.Framework.Security.Database;
using XiHan.Framework.Security.Ip2Region;
using XiHan.Framework.Security.Jwt;
using XiHan.Framework.Security.WebAuthn;

[assembly: AppPackage("Host", AppPackageRanks.Host, StructureExempt = true)]

namespace XiHan.BasicApp.Host;

/// <summary>
/// 宿主的装配与端点映射
/// </summary>
/// <remarks>
/// Full Profile + 显式 Provider + 全部能力包，可选模块按 <see cref="HostModules"/> 的开关装配，Redis 与 RabbitMQ 按 <see cref="HostProviders"/> 配了连接才装；端点按固定顺序映射。测试工程经 <see cref="Create"/> 复用同一份装配
/// </remarks>
public static class BasicAppHost
{
    /// <summary>
    /// 建应用：装配框架与能力包、映射端点，但不启动
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <param name="configure">在 <c>Build()</c> 之前执行，供测试换成 TestServer 并注入配置</param>
    /// <param name="configureApp">在 <c>UseXiHan()</c> 之前执行，供要排在内核桥接之前的中间件（静态文件、ASP.NET Core 认证）接入</param>
    /// <returns>端点都映射好、还没启动的应用</returns>
    public static WebApplication Create(string[] args, Action<WebApplicationBuilder>? configure = null, Action<WebApplication>? configureApp = null)
    {
        ArgumentNullException.ThrowIfNull(args);
        var builder = WebApplication.CreateBuilder(args);
        // 宿主自己的端点返回类型走源生成序列化；操作的请求 / 响应由各包的 JsonContext 经登记表处理，不经这里
        builder.Services.ConfigureHttpJsonOptions(static options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, HostJsonContext.Default));
        // 先让调用方改配置与服务：AddXiHan 在这一步就读配置、装配特性
        configure?.Invoke(builder);

        // 配置中心：配了 Nacos 才加入，叠在全部本地来源之上；排在读开关与 AddXiHan 之前，远端的值对宿主与框架都生效
        HostConfigurationCenter.AddNacos(builder.Configuration);

        // 可选模块的开关在调用方改完配置之后读（测试可以关掉模块）
        var modules = HostModules.FromConfiguration(builder.Configuration);
        // 分布式 Provider 同样在调用方改完配置之后判定：配了连接才装，没配即内存实现
        var providers = HostProviders.FromConfiguration(builder.Configuration);

        // 反向代理的转发头与跨域：配置写错启动即报错；跨域没配来源即不启用（只能同源访问）
        var forwarded = ForwardedHeadersSettings.FromConfiguration(builder.Configuration);
        builder.Services.Configure<ForwardedHeadersOptions>(forwarded.Apply);
        var cors = CorsSettings.FromConfiguration(builder.Configuration);
        if (cors.Enabled)
        {
            builder.Services.AddCors(options => options.AddDefaultPolicy(cors.Apply));
        }

        // 入站 Webhook 的来源限流：缺省关闭，写错启动即报错
        builder.Services.AddSingleton(InboundWebhookRateLimitSettings.FromConfiguration(builder.Configuration));

        builder.AddXiHan(xihan =>
        {
            xihan
            .UseFullProfile()
            // 方式一：回调设库类型、连接串、AopEvents（操作人、差异日志）与 snake_case 命名；协议约定由框架随后施加。全审计实体的写入带差异日志（ADR-0044）
            .UseFeature(new SqlSugarPersistenceFeature(SqlSugarRuntime.ConfigureWith(builder.Configuration)) { DiffLog = DiffLogBuffer.IsLogged })
            .UseFeature<JwtSecurityFeature>()
            // IP 归属地：宿主带的 IpDatabases/ip2region_v4.xdb 与 v6.xdb（会话的登录地点、操作日志的归属地、访问策略的地理条件）
            .UseFeature<Ip2RegionSecurityFeature>()
            .UseFeature<DatabaseMultiTenancyFeature>()
            .UseFeature<DatabaseSecurityFeature>()
            .UseFeature<DatabaseAuditingFeature>()
            .UseFeature<DatabaseSchedulingFeature>()
            // 工作流的数据库实现恒装，顶替 Full Profile 的内存实现：定义、实例、节点实例与书签按分区落表（租户四张随租户分库、平台四张在平台库），另有一张租约表
            .UseFeature<DatabaseWorkflowFeature>()
            // 运营覆盖的译文存平台库：同键同区域时数据库的翻译优先，其余照旧走各包嵌入的语言文件与回退链；同名消息目录按框架 ADR-0070 合并
            .UseFeature<DatabaseLocalizationFeature>()
            // 本地存储的签名地址由宿主代收发（Files 的存储配置用框架的命名存储实例，S3 兼容存储自己签名）
            .UseFeature<HostedBlobUrlFeature>()
            // 发件箱必装：领域事件与业务写入同事务派发
            .UseFeature<OutboxFeature>()
            .UseFeature<RuntimeFeature>()
            .UseFeature<IdentityFeature>()
            .UseFeature<TenancyFeature>()
            .UseFeature<OrganizationFeature>()
            .UseFeature<AccessFeature>()
            .UseFeature<SettingsFeature>()
            .UseFeature<FilesFeature>()
            .UseFeature<NotificationFeature>()
            .UseFeature<AuditingFeature>()
            // 配了 Redis 即跨实例：SignalR 背板、共享的在线登记、广播断开连接
            .UseFeature(new RealtimeFeature(scaleOut: providers.Redis))
            .UseFeature<MaintenanceFeature>()
            // 入站 Webhook：第三方回调按接收方类型进 /webhooks/{kind}，报文存进开放平台的入站报文表（替换框架缺省的内存存储）
            .UseFeature<WebhooksProtocolFeature>()
            .UseFeature<OpenPlatformFeature>();
            if (providers.Redis)
            {
                // 显式 Provider 顶替 Full Profile 的内存缓存：ISharedCache、字节存储与分布式锁走 Redis，ICache 是本机 L1 + Redis L2，写入经 Redis 频道失效各实例的 L1
                xihan.UseFeature<RedisCachingFeature>().UseFeature<HybridCachingFeature>();
            }

            if (providers.WebAuthn)
            {
                // 配了依赖方即开放通行密钥：框架生成选项、核对响应，Identity 登记凭据并登录（还要系统参数 identity.login-methods 列出 passkey）
                xihan.UseFeature<WebAuthnSecurityFeature>();
            }

            if (providers.RabbitMQ)
            {
                // 显式 Provider 顶替内存代理：发件箱派发与 CloudEvents 的发布模式经 RabbitMQ，各实例按主题竞争消费
                xihan.UseFeature<RabbitMQMessagingFeature>();
            }

            if (providers.RedisMessaging)
            {
                // 同上，换成 Redis Streams：每个主题一条流，订阅方按消费组竞争消费，未确认的条目到期由别的实例接手，投递次数用完进死信流
                xihan.UseFeature<RedisMessagingFeature>();
            }

            if (modules.Workbench)
            {
                xihan.UseFeature<WorkbenchFeature>();
            }

            if (modules.Printing)
            {
                xihan.UseFeature<PrintingFeature>();
            }

            if (modules.Reporting)
            {
                xihan.UseFeature<ReportingFeature>();
            }

            if (modules.Chat)
            {
                xihan.UseFeature<ChatFeature>();
            }

            if (modules.Forms)
            {
                xihan.UseFeature<FormsFeature>();
            }

            if (modules.Workflow)
            {
                xihan.UseFeature<WorkflowFeature>();
            }

            if (modules.CodeGeneration)
            {
                xihan.UseFeature<CodeGenerationFeature>();
            }

            if (modules.Plugins)
            {
                // 插件由插件模块在运行期按库加载与卸载，框架的插件宿主不在配置里列目录
                xihan.UseFeature<PluginsFeature>().UseFeature<OutOfProcessPluginsFeature>();
            }

            if (modules.AI)
            {
                // 模型提供商落库，只经 OpenAI 兼容协议调用；工具目录随 Full Profile 已在；外部 MCP 服务由框架的客户端去连
                xihan.UseFeature<AIFeature>().UseFeature<OpenAIFeature>().UseFeature<McpClientFeature>();
                if (QdrantSettings.FromConfiguration(builder.Configuration) is { } qdrant)
                {
                    builder.Services.AddQdrantVectorStore(qdrant.Host, qdrant.Port, qdrant.Https, qdrant.ApiKey);
                }

                // 有向量库才有知识库：调用方在 configure 里登记的连接器同样算；都没有即知识库不可用，不悄悄退到内存
                if (builder.Services.Any(static service => service.ServiceType == typeof(VectorStore)))
                {
                    xihan.UseFeature<VectorDataKnowledgeFeature>();
                }
            }
        });

        var app = builder.Build();
        configureApp?.Invoke(app);
        Map(app);
        return app;
    }

    /// <summary>
    /// 映射全部端点
    /// </summary>
    /// <remarks>
    /// 包括探针、操作（<c>/api/**</c>）、接口文档（按 <c>BasicApp:ApiDocs:Enabled</c>）、MCP、gRPC 与 <c>.proto</c>、实时 Hub、签名地址的收发端点（<c>/blobs</c>）、
    /// 入站 Webhook 端点（<c>/webhooks/{kind}</c>，不经内核管道、身份只由接收方验签确定）、CloudEvents 入站端点（按 <c>BasicApp:CloudEvents:Enabled</c>）、普通端点
    /// ASP.NET Core 的认证与授权排在 <c>UseXiHan()</c> 之前：只有实时 Hub 的端点带授权策略（指定框架的 <c>XiHan</c> 认证方案，不设为缺省），操作照旧由内核认证
    /// 转发头排在最前，之后的中间件、内核管道与普通端点拿到的都是还原后的客户端地址与协议；跨域（配了来源才启用）紧随其后，维护期间的 503 也带上跨域头
    /// 维护模式随后：别的节点升级共享的库期间，除健康检查外一律 503
    /// 入站 Webhook 的来源限流再随后（缺省关闭）：在端点读请求体之前按还原后的客户端地址拦下，超出 429
    /// </remarks>
    /// <param name="app">装配好、还没启动的应用</param>
    public static void Map(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        app.UseForwardedHeaders();
        app.UseMiddleware<ResponseSecurityHeadersMiddleware>();
        if (CorsSettings.FromConfiguration(app.Configuration).Enabled)
        {
            app.UseCors();
        }

        app.UseMiddleware<MaintenanceModeMiddleware>();
        // 入站 Webhook 在端点读请求体之前按来源限流：只管带限流标记的端点
        app.UseMiddleware<InboundWebhookRateLimitMiddleware>();
        app.UseAuthentication();
        app.UseAuthorization();
        // 开放接口的请求体原文要在框架绑定载荷之前留下（验签要原文，加密的要先解密）
        app.UseOpenApiRequestBuffer();
        // 登录与可信设备的操作读写设备 Cookie（HttpOnly），操作本身不碰 HTTP
        app.UseDeviceCookie();
        app.UseXiHan();
        app.MapXiHanHealth();
        app.MapXiHanOperations();

        var apiDocs = ApiDocsOptions.FromConfiguration(app.Configuration, app.Environment);
        if (apiDocs.Enabled)
        {
            // 一个生成器、一份 Schema：全量 /openapi.json 带 x-tagGroups，每个包一组 /openapi/<组名>.json；/scalar 把全部文档列成可切换的下拉
            var openApi = BasicAppOpenApi.Options();
            app.MapXiHanOpenApi(openApi);
            PipelineBypassMetadata.BypassXiHanPipeline(app.MapScalarApiReference(options =>
            {
                options.WithTitle(AppInfo.Name);
                foreach (var link in app.GetXiHanOpenApiDocuments(openApi))
                {
                    options.AddDocument(link.Name, link.Title, link.Url);
                }
            }));
        }

        app.MapXiHanMcp();
        app.MapXiHanGrpc();
        app.MapXiHanProto();
        app.MapXiHanBlobs();
        app.MapXiHanWebhooks().WithMetadata(InboundWebhookRateLimitMetadata.Instance);
        if (CloudEventsSettings.FromConfiguration(app.Configuration).Enabled)
        {
            // 内部服务投递事件：入站的信封带着租户等扩展属性直接进各包的处理器，只收持有入站权限码的调用方（平台的服务账号或服务角色）
            app.MapXiHanCloudEvents(CloudEventsSettings.Path).RequireXiHanPermission(RuntimePermissions.CloudEventsDeliver);
        }

        app.MapBasicAppEndpoints();
    }

    /// <summary>
    /// 映射不能用操作表达的普通端点
    /// </summary>
    /// <remarks>
    /// 包括根路径的应用信息、文件的上传与下载、头像与站点图片、实时 Hub、聊天附件的上传（聊天模块开着时）、流程表单附件的上传（流程与表单模块都开着时）、代码生成产物包的下载（代码生成模块开着时）、插件的前端资源（插件模块开着时）；OAuth 重定向随各包补入，第三方回调走入站 Webhook 的接收方、不在这里
    /// </remarks>
    /// <param name="endpoints">端点构建器</param>
    /// <returns>同一个端点构建器，便于接着登记</returns>
    public static IEndpointRouteBuilder MapBasicAppEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var environment = endpoints.ServiceProvider.GetRequiredService<IHostEnvironment>();
        var info = new HostInfo(AppInfo.Name, AppInfo.Version, environment.EnvironmentName);
        // 根路径只是应用自述，不是业务契约：排除出接口文档，否则生成器会要求它的 JSON 引用某个操作的 Schema
        PipelineBypassMetadata.BypassXiHanPipeline(endpoints.MapGet("/", () => info).ExcludeFromDescription());
        endpoints.MapFileEndpoints();
        endpoints.MapProfileEndpoints();
        endpoints.MapSiteEndpoints();
        endpoints.MapRealtimeHubs();
        if (HostModules.FromConfiguration(endpoints.ServiceProvider.GetRequiredService<IConfiguration>()).Chat)
        {
            endpoints.MapChatEndpoints();
        }

        if (HostModules.FromConfiguration(endpoints.ServiceProvider.GetRequiredService<IConfiguration>()) is { Workflow: true, Forms: true })
        {
            endpoints.MapWorkflowFormEndpoints();
        }

        if (HostModules.FromConfiguration(endpoints.ServiceProvider.GetRequiredService<IConfiguration>()).CodeGeneration)
        {
            endpoints.MapCodeGenerationEndpoints();
        }

        if (HostModules.FromConfiguration(endpoints.ServiceProvider.GetRequiredService<IConfiguration>()).Plugins)
        {
            endpoints.MapPluginEndpoints();
        }

        endpoints.MapOAuthServer();
        endpoints.MapExternalLogin();
        return endpoints;
    }
}
