// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Host;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证宿主接入 Nacos 配置中心
/// </summary>
/// <remarks>
/// 用进程内的 Nacos 替身，只答配置接口 v1 的取配置与监听：没配地址不加配置源；配了地址或绑定 <c>nacos</c> 即在读模块开关之前装入文档，
/// Data ID 随格式取；配了而连不上即启动失败
/// </remarks>
public sealed class HostConfigurationCenterTests : IDisposable
{
    private const string Section = "XiHan:Configuration:Nacos";
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void WithoutAddress_AddsNoSource()
    {
        using var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection([new($"{Section}:Group", "XIHAN_BASICAPP"), new($"{Section}:ServerAddresses", " ")]);
        var sources = configuration.Sources.Count;

        Assert.False(HostConfigurationCenter.AddNacos(configuration));
        Assert.Equal(sources, configuration.Sources.Count);
    }

    public static TheoryData<string, string, string, string> Documents => new()
    {
        { $"{Section}:ServerAddresses", "Json", HostConfigurationCenter.JsonDataId, """{ "BasicApp": { "Probe": "remote" } }""" },
        { "XiHan:Bindings:nacos:value", "Json", HostConfigurationCenter.JsonDataId, """{ "BasicApp": { "Probe": "remote" } }""" },
        { $"{Section}:ServerAddresses", "Properties", HostConfigurationCenter.PropertiesDataId, "BasicApp.Probe=remote" },
    };

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task WithAddress_LoadsTheDocumentOverTheLocalValues(string addressKey, string format, string dataId, string content)
    {
        await using var nacos = await NacosStub.StartAsync(dataId, "XIHAN_BASICAPP", content);
        using var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection(
        [
            new(addressKey, nacos.Address),
            new($"{Section}:Group", "XIHAN_BASICAPP"),
            new($"{Section}:Format", format),
            new("BasicApp:Probe", "local"),
        ]);

        Assert.True(HostConfigurationCenter.AddNacos(configuration));
        Assert.Equal("remote", configuration["BasicApp:Probe"]);
    }

    [Fact]
    public async Task Document_IsAppliedBeforeTheModulesAreChosen()
    {
        await using var nacos = await NacosStub.StartAsync(HostConfigurationCenter.JsonDataId, "DEFAULT_GROUP", """{ "BasicApp": { "Modules": { "Chat": { "Enabled": false } } } }""");
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, settings: [new($"{Section}:ServerAddresses", nacos.Address)]);

        Assert.False(HostModules.FromConfiguration(server.Services.GetRequiredService<IConfiguration>()).Chat);
        var (response, _) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Get, "/api/chat-conversations:mine"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public void UnreachableServer_FailsStartup()
    {
        using var configuration = new ConfigurationManager();
        configuration.AddInMemoryCollection([new($"{Section}:ServerAddresses", $"http://127.0.0.1:{ClosedPort()}")]);

        var exception = Assert.Throws<FrameworkException>(() => HostConfigurationCenter.AddNacos(configuration));
        Assert.Equal("CONFIGURATION_UNAVAILABLE_001", exception.Code);
    }

    /// <summary>
    /// 取一个没有监听的本机端口
    /// </summary>
    private static int ClosedPort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// 进程内的 Nacos 替身
    /// </summary>
    /// <remarks>
    /// 取配置按 <c>dataId</c> 与 <c>group</c> 返回登记的文档，其余 404；监听立即返回空，即没有变化
    /// </remarks>
    private sealed class NacosStub(WebApplication app, string address) : IAsyncDisposable
    {
        public string Address { get; } = address;

        public static async Task<NacosStub> StartAsync(string dataId, string group, string content)
        {
            var builder = WebApplication.CreateSlimBuilder();
            builder.Configuration.Sources.Clear();
            builder.Configuration.AddInMemoryCollection();
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            var app = builder.Build();
            app.MapGet("/nacos/v1/cs/configs", (HttpRequest request) =>
                request.Query["dataId"] == dataId && request.Query["group"] == group ? Results.Text(content) : Results.NotFound());
            app.MapPost("/nacos/v1/cs/configs/listener", static () => Results.Text(string.Empty));
            await app.StartAsync();
            var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
            return new NacosStub(app, address);
        }

        public ValueTask DisposeAsync() => app.DisposeAsync();
    }
}
