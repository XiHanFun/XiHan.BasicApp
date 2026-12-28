// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Grpc.Net.Client;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Host;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Security;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.MultiTenancy.Abstractions.Sharding;
using XiHan.Framework.MultiTenancy.Abstractions.Tenants;
using XiHan.Framework.MultiTenancy.Database.Tenants;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions;
using XiHan.Framework.Security.Abstractions.Authentication;
using XiHan.Framework.Security.Abstractions.Permissions;
using XiHan.Framework.Security.Database.Grants;
using XiHanApp = XiHan.Framework.Kernel.Hosting.App;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 用宿主的真实装配（<see cref="BasicAppHost.Create"/>）在 TestServer 里启动应用
/// </summary>
/// <remarks>
/// 数据库换成 SQLite 文件或测试 PostgreSQL，JWT 用测试密钥
/// </remarks>
public sealed class BasicAppTestServer : IAsyncDisposable
{
    public const string ApiPrefix = "/api";

    private const string InitTablesKey = "XiHan:Persistence:SqlSugar:InitTables";

    private BasicAppTestServer(WebApplication app)
    {
        App = app;
        Server = app.GetTestServer();
        Client = app.GetTestClient();
        Kernel = app.Services.GetRequiredService<XiHanApp>();
    }

    public WebApplication App { get; }

    public TestServer Server { get; }

    public HttpClient Client { get; }

    public XiHanApp Kernel { get; }

    public IServiceProvider Services => App.Services;

    public static async Task<BasicAppTestServer> StartAsync(
        string connectionString,
        string? provider = null,
        IEnumerable<KeyValuePair<string, string?>>? settings = null,
        Action<WebApplicationBuilder>? configure = null,
        Action<WebApplication>? configureApp = null,
        Action<WebApplication>? afterMap = null,
        string[]? args = null)
    {
        // 不指定库类型即这一轮用例选的库（TestDatabase）
        provider ??= TestDatabase.Provider;
        // 空库先换成建好表的模板的克隆，宿主就不用逐表建；用例自己写了建表开关的，照它的来
        var cloned = settings?.Any(static s => string.Equals(s.Key, InitTablesKey, StringComparison.OrdinalIgnoreCase)) != true
            && await SchemaTemplates.TryCloneAsync(connectionString, provider);
        var app = Build(connectionString, provider, initTables: !cloned, settings, configure, configureApp, args);
        afterMap?.Invoke(app);
        try
        {
            // 模板里只有产品自己的表，用例另外登记的实体在启动之前补建
            if (cloned)
            {
                await SchemaTemplates.CreateMissingAsync(app, provider);
            }

            await app.StartAsync();
        }
        catch
        {
            // 启动失败的宿主也要释放：已起的后台作业会一直轮询用例删掉的库
            await app.DisposeAsync();
            throw;
        }

        return new BasicAppTestServer(app);
    }

    /// <summary>
    /// 装配宿主，不启动
    /// </summary>
    /// <param name="connectionString">平台库的连接串</param>
    /// <param name="provider">库类型名</param>
    /// <param name="initTables">启动时是否按实体逐表建表</param>
    /// <param name="settings">用例的设置，叠在缺省值之上</param>
    /// <param name="configure">装配之前改宿主</param>
    /// <param name="configureApp">建好之后改请求管道</param>
    /// <param name="args">命令行参数，给要换宿主环境的用例（如 <c>--environment Development</c>），环境在建宿主时就定下</param>
    internal static WebApplication Build(
        string connectionString,
        string provider,
        bool initTables,
        IEnumerable<KeyValuePair<string, string?>>? settings = null,
        Action<WebApplicationBuilder>? configure = null,
        Action<WebApplication>? configureApp = null,
        string[]? args = null)
        => BasicAppHost.Create(
            args ?? [],
            builder =>
            {
                builder.WebHost.UseTestServer();
                LocalHostSettings.Exclude(builder.Configuration);
                // 用例的设置单独一层，叠在缺省值之上（同键覆盖，不在一个字典里撞键）
                builder.Configuration.AddInMemoryCollection(Settings(connectionString, provider));
                builder.Configuration.AddInMemoryCollection([new("BasicApp:Seed:SuperAdminPassword", "SuperAdmin@123"), new("BasicApp:CodeGeneration:AllowSqliteDataSource", "true"), new(InitTablesKey, initTables ? "true" : "false")]);
                builder.Configuration.AddInMemoryCollection(settings ?? []);
                configure?.Invoke(builder);
            },
            configureApp);

    public static IEnumerable<KeyValuePair<string, string?>> Settings(string connectionString, string provider) =>
    [
        .. WorkflowLeases(connectionString, provider),
        new("Logging:LogLevel:Default", "Warning"),
        // Windows 事件日志不要：SqlDiagnostics.SharedLogger 进程级共用，前一个宿主释放之后还记 SQL 错误，事件日志写入即抛 ObjectDisposedException，把后台服务连同宿主带停
        new("XiHan:Bindings:db:type", "connection:relational"),
        new("XiHan:Bindings:db:value", connectionString),
        new("XiHan:Bindings:db:provider", provider),
        // 宿主的 Development 配置绑着开发者本机的 Redis：换成开发环境的用例也不连外部的缓存与队列，要连的用例在自己的设置里给连接
        new("XiHan:Bindings:cache:value", ""),
        new("XiHan:Bindings:queue:value", ""),
        new(InitTablesKey, "true"),
        // 本地存储跟着库走：不同用例的宿主不共用根目录（启动扫描会删掉别的宿主写到一半的临时文件），用例自己给了目录的照用自己的
        new("BasicApp:Files:LocalRootPath", TestFileStorage.FilesOf(connectionString)),
        new("XiHan:ObjectStorage:FileSystem:RootPath", TestFileStorage.BlobsOf(connectionString)),
        // 每个用例的空库在启动时建全部表：MySQL、SQL Server、Oracle 上的 DDL 比 SQLite、PostgreSQL 慢得多，并行跑或机器忙时会超过宿主的 60 秒
        new("XiHan:Kernel:StartTimeoutSeconds", "300"),
        // 宿主用数据库调度：测试库是 SQLite，引擎每秒轮询会和用例的写入抢锁；拉长到 5 秒，作业相关的用例自己等同步
        new("XiHan:Scheduling:PollIntervalSeconds", "5"),
        // 工作流的到期书签轮询同理拉长；用例要推进流程时自己调轮询器
        new("XiHan:Workflow:Database:PollIntervalSeconds", "5"),
        new("XiHan:Security:Jwt:Secret", TestTokens.Secret),
        new("XiHan:Security:Jwt:Issuer", TestTokens.Issuer),
        new("XiHan:Security:Jwt:Audience", TestTokens.Audience),
        new("XiHan:ObjectStorage:SignedUrls:Secret", "integration-tests-signed-url-secret-0123456789"),
        new("XiHan:Security:RoleClaim", "role"),
        new("XiHan:MultiTenancy:TenantClaim", "tenant"),
        new("XiHan:Protocols:Http:RoutePrefix", ApiPrefix),
        new("XiHan:Protocols:Grpc:Package", "xihan.basicapp"),
        // 环境变量配了 Redis / RabbitMQ 跑全量时，每个测试服务器的缓存键与队列各自独立，不串到别的用例的库（没配时没有 Provider 读它们）
        new("XiHan:Caching:Redis:KeyPrefix", $"xihan-basicapp-test-{Guid.NewGuid():N}:"),
        new("XiHan:Messaging:RabbitMQ:QueuePrefix", $"xihan-basicapp-test-{Guid.NewGuid():N}."),
        new("BasicApp:ApiDocs:Enabled", "true"),
        // 本机的 S3、仿真端点都在回环地址上
        new("XiHan:Security:Outbound:AllowLoopback", "true"),
        // 图形验证码缺省关：需要它的用例自己打开并换上固定码源
        new("BasicApp:Auth:CaptchaEnabled", "false"),
        // 用例拼的插件包都没有签名：放行它们，验证签名的用例自己关掉
        new("BasicApp:Plugins:AllowUnsigned", "true"),
    ];

    /// <summary>
    /// SQLite 上工作流租约表的库
    /// </summary>
    /// <remarks>
    /// 租约的每一步自己提交，与业务事务不在一起：SQLite 只有一个写者，租约表与业务表同库时自己等自己直到 <c>WORKFLOW_TIMEOUT_001</c>
    /// 照框架的选项把租约表放进同目录的另一个库文件（<see cref="SqliteDatabase"/> 清理时一并删掉）；PostgreSQL 不用配
    /// </remarks>
    private static IEnumerable<KeyValuePair<string, string?>> WorkflowLeases(string connectionString, string provider)
    {
        const string prefix = "Data Source=";
        if (!string.Equals(provider, "sqlite", StringComparison.OrdinalIgnoreCase) || !connectionString.StartsWith(prefix, StringComparison.Ordinal))
        {
            return [];
        }

        return
        [
            new("XiHan:Persistence:SqlSugar:Connections:leases", connectionString + SqliteDatabase.LeasesSuffix),
            new("XiHan:Workflow:Database:LockConnection", "leases"),
        ];
    }

    /// <summary>
    /// 在一次独立调用（完整内核管道）里执行
    /// </summary>
    /// <remarks>
    /// 完整内核管道：认证、租户、授权、工作单元。带令牌时主体由 JWT 处理器解析
    /// </remarks>
    public async Task<Result> InvokeAsync(Func<InvocationContext, Task<Result>> action, string? token = null, IReadOnlyDictionary<string, string>? baggage = null)
    {
        await using var scope = Services.CreateAsyncScope();
        var context = XiHanApp.CreateContext(scope.ServiceProvider, new InvocationContextOptions { Baggage = baggage }, CancellationToken.None);
        if (token is not null)
        {
            context.SetCredential(new AuthenticationCredential("Bearer", token));
        }

        return await Kernel.InvokeAsync(context, async ctx => ctx.SetOutcome(await action(ctx)));
    }

    /// <summary>
    /// 写入租户目录与权限授予
    /// </summary>
    /// <remarks>
    /// 经框架的数据库 Provider 存储，在 Transaction 阶段内
    /// </remarks>
    public async Task SeedAsync(IReadOnlyList<TenantInfo> tenants, IReadOnlyList<PermissionGrant> grants)
    {
        var result = await InvokeAsync(async ctx =>
        {
            if (tenants.Count > 0)
            {
                // 应用写进租户目录的连接串是密文（Tenancy 同样这样写），由 Runtime 的分片解析器解密
                var protector = ctx.Services.GetRequiredService<ISecretProtector>();
                var stored = tenants.Select(tenant => tenant.Properties.TryGetValue(TenantShardKeys.ConnectionString, out var connection)
                    ? tenant with { Properties = new Dictionary<string, string>(tenant.Properties, StringComparer.Ordinal) { [TenantShardKeys.ConnectionString] = protector.Protect(ProtectedTenantShardResolver.Purpose, connection) } }
                    : tenant).ToList();
                foreach (var outcome in await ctx.Services.GetRequiredService<TenantRecordStore>().UpsertAsync(stored, ctx.CancellationToken))
                {
                    outcome.ThrowIfFailure();
                }
            }

            if (grants.Count > 0)
            {
                foreach (var outcome in await ctx.Services.GetRequiredService<PermissionGrantRecordStore>().GrantAsync(grants, ctx.CancellationToken))
                {
                    outcome.ThrowIfFailure();
                }
            }

            return Result.Success();
        });
        result.ThrowIfFailure();
    }

    /// <summary>
    /// 执行各包登记的种子
    /// </summary>
    /// <remarks>
    /// 包括超级管理员 <c>superadmin</c> 与它的平台授予等，与 <c>seed</c> 命令同一条路径
    /// </remarks>
    public async Task RunSeedersAsync(IReadOnlyCollection<string>? only = null)
        => (await Services.GetRequiredService<SeedRunner>().RunAsync(only, CancellationToken.None)).ThrowIfFailure();

    /// <summary>
    /// 写入缺省的测试数据
    /// </summary>
    /// <remarks>
    /// 租户 <c>acme</c> 与 <c>globex</c>；角色 <c>admin</c> 在平台与每个租户都可读可建，<c>viewer</c> 只读
    /// </remarks>
    public Task SeedDefaultsAsync(IReadOnlyDictionary<string, string>? acmeProperties = null) => SeedAsync(
        [
            new TenantInfo { Id = "acme", DisplayName = "Acme", Properties = acmeProperties ?? new Dictionary<string, string>(StringComparer.Ordinal) },
            new TenantInfo { Id = "globex", DisplayName = "Globex" },
        ],
        [
            .. TestGrants.BothSides(GrantSubject.ForRole("admin"), "identity.users.read"),
            .. TestGrants.BothSides(GrantSubject.ForRole("admin"), "identity.users.create"),
            .. TestGrants.BothSides(GrantSubject.ForRole("viewer"), "identity.users.read"),
        ]);

    public static HttpRequestMessage Request(HttpMethod method, string path, string? json = null, string? token = null, string? acceptLanguage = null)
    {
        var request = new HttpRequestMessage(method, path);
        if (json is not null)
        {
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");
        }

        if (token is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (acceptLanguage is not null)
        {
            request.Headers.AcceptLanguage.ParseAdd(acceptLanguage);
        }

        return request;
    }

    public async Task<(HttpResponseMessage Response, JsonElement Body)> SendAsync(HttpRequestMessage request)
    {
        var response = await Client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        var body = text.Length == 0 ? default : JsonElement.Parse(text);
        return (response, body);
    }

    /// <summary>
    /// 各健康项的状态
    /// </summary>
    /// <remarks>
    /// 探针端点只给总状态，健康项从内核的健康快照读
    /// </remarks>
    public Dictionary<string, string> HealthStates()
        => Kernel.Health().Contributions.ToDictionary(static c => c.Name, static c => c.State.ToString(), StringComparer.Ordinal);

    public GrpcChannel CreateGrpcChannel() => GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = Server.CreateHandler() });

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await App.StopAsync();
        await App.DisposeAsync();
    }
}
