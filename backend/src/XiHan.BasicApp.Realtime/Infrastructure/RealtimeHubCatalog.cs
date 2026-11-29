// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Realtime;
using XiHan.Framework.Hosting.AspNetCore.Authentication;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;

namespace XiHan.BasicApp.Realtime.Infrastructure;

/// <summary>
/// 一个 Hub 的发送面：给组发消息与管理组成员
/// </summary>
/// <param name="Clients">客户端代理</param>
/// <param name="Groups">组管理</param>
internal sealed record RealtimeHubContext(IHubClients Clients, IGroupManager Groups);

/// <summary>
/// 一个 Hub 的契约：路径与方法名
/// </summary>
/// <remarks>
/// <c>contracts export</c> 据此写出 <c>realtime.json</c>，前端生成 <c>packages/contracts/realtime.ts</c>
/// </remarks>
/// <param name="Path">Hub 路径</param>
/// <param name="Methods">服务端推送的方法名（按字母序）</param>
/// <param name="Invocations">客户端可调的方法名（按字母序，没有即为空）</param>
public sealed record RealtimeHubContract(string Path, IReadOnlyList<string> Methods, IReadOnlyList<string> Invocations);

/// <summary>
/// 已登记的 Hub
/// </summary>
/// <param name="Contract">路径与方法名</param>
/// <param name="HubType">Hub 类型</param>
/// <param name="Map">映射端点</param>
/// <param name="ContextOf">取发送面</param>
internal sealed record RealtimeHubRegistration(RealtimeHubContract Contract, Type HubType, Action<IEndpointRouteBuilder> Map, Func<IServiceProvider, RealtimeHubContext> ContextOf)
{
    public string Path => Contract.Path;
}

/// <summary>
/// Hub 登记表
/// </summary>
/// <remarks>
/// 装配期由 <see cref="RealtimeHubServiceCollectionExtensions.AddRealtimeHub{THub}"/> 填充，宿主经 <see cref="RealtimeEndpoints.MapRealtimeHubs"/> 一并映射，推送按路径找到发送面
/// </remarks>
internal sealed class RealtimeHubCatalog
{
    private readonly List<RealtimeHubRegistration> _registrations = [];

    public IReadOnlyList<RealtimeHubRegistration> Registrations => _registrations;

    public void Add(RealtimeHubRegistration registration)
    {
        if (_registrations.Any(r => string.Equals(r.Path, registration.Path, StringComparison.Ordinal) || r.HubType == registration.HubType))
        {
            throw new InvalidOperationException($"Realtime hub '{registration.Path}' ({registration.HubType.Name}) is already registered.");
        }

        _registrations.Add(registration);
    }

    public string PathOf(Type hubType)
        => _registrations.FirstOrDefault(r => r.HubType == hubType)?.Path ?? throw new InvalidOperationException($"Realtime hub type '{hubType.Name}' is not registered.");

    public RealtimeHubContext ContextOf(string path, IServiceProvider services)
        => (_registrations.FirstOrDefault(r => string.Equals(r.Path, path, StringComparison.Ordinal)) ?? throw new InvalidOperationException($"Realtime hub '{path}' is not registered.")).ContextOf(services);
}

/// <summary>
/// 登记实时 Hub 的扩展
/// </summary>
public static class RealtimeHubServiceCollectionExtensions
{
    /// <summary>
    /// 登记一个 Hub
    /// </summary>
    /// <remarks>
    /// 路径必须在 <see cref="RealtimeHubs.Prefix"/> 之下（浏览器的 WebSocket / SSE 只在这个前缀下用查询串带令牌）
    /// 登记了的 Hub 由宿主随通知 Hub 一并映射、可经 <see cref="IRealtimePush"/> 按路径推送；包没装配即不映射。同一路径或同一类型重复登记即装配失败
    /// 方法名随登记进 <c>contracts export</c> 的 <c>realtime.json</c>（<see cref="RealtimeHubContracts.Of"/>）；客户端可调的方法必须是 Hub 的公开实例方法
    /// </remarks>
    /// <typeparam name="THub">Hub 类型</typeparam>
    /// <param name="services">服务集合</param>
    /// <param name="path">Hub 路径（<see cref="RealtimeHubs"/>）</param>
    /// <param name="methods">服务端推送的方法名</param>
    /// <param name="invocations">客户端可调的方法名（没有即不传）</param>
    public static IServiceCollection AddRealtimeHub<THub>(this IServiceCollection services, string path, IReadOnlyList<string> methods, IReadOnlyList<string>? invocations = null)
        where THub : RealtimeHub
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(methods);
        if (!path.StartsWith(RealtimeHubs.Prefix + "/", StringComparison.Ordinal))
        {
            throw new ArgumentException($"Realtime hub paths must start with '{RealtimeHubs.Prefix}/', but was '{path}'.", nameof(path));
        }

        var callable = invocations ?? [];
        var missing = callable.Where(static name => typeof(THub).GetMethod(name, BindingFlags.Public | BindingFlags.Instance) is null).ToList();
        if (missing.Count > 0)
        {
            throw new ArgumentException($"Realtime hub '{path}' lists invocations that {typeof(THub).Name} does not declare: {string.Join(", ", missing)}.", nameof(invocations));
        }

        CatalogOf(services).Add(new RealtimeHubRegistration(
            new RealtimeHubContract(path, [.. methods.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)], [.. callable.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)]),
            typeof(THub),
            endpoints => PipelineBypassMetadata.BypassXiHanPipeline(endpoints
                .MapHub<THub>(path)
                .RequireAuthorization(static policy => policy.AddAuthenticationSchemes(InvocationAuthenticationDefaults.AuthenticationScheme).RequireAuthenticatedUser())),
            static provider =>
            {
                var context = provider.GetRequiredService<IHubContext<THub>>();
                return new RealtimeHubContext(context.Clients, context.Groups);
            }));
        return services;
    }

    /// <summary>
    /// 取（必要时创建）登记表
    /// </summary>
    /// <remarks>
    /// 以实例注册，多次调用返回同一对象，各包共同填充
    /// </remarks>
    internal static RealtimeHubCatalog CatalogOf(IServiceCollection services)
    {
        foreach (var descriptor in services)
        {
            if (descriptor.ServiceType == typeof(RealtimeHubCatalog) && descriptor.ImplementationInstance is RealtimeHubCatalog existing)
            {
                return existing;
            }
        }

        var catalog = new RealtimeHubCatalog();
        services.AddSingleton(catalog);
        return catalog;
    }
}

/// <summary>
/// 读已登记的 Hub 契约
/// </summary>
public static class RealtimeHubContracts
{
    /// <summary>
    /// 宿主装配进来的全部 Hub 契约（按路径排序）
    /// </summary>
    /// <remarks>
    /// 只有装配了的包的 Hub；宿主缺省打开全部可选模块，导出时与接口文档同一口径
    /// </remarks>
    /// <param name="services">宿主的服务</param>
    public static IReadOnlyList<RealtimeHubContract> Of(IServiceProvider services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return [.. (services.GetService<RealtimeHubCatalog>()?.Registrations ?? []).Select(static r => r.Contract).OrderBy(static c => c.Path, StringComparer.Ordinal)];
    }
}
