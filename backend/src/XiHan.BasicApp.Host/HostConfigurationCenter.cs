// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Configuration.Abstractions.Remote;
using XiHan.Framework.Configuration.Nacos;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Host;

/// <summary>
/// 宿主的配置中心
/// </summary>
/// <remarks>
/// 配了 Nacos 地址（<c>XiHan:Configuration:Nacos:ServerAddresses</c> 或绑定 <c>nacos</c>）才加入 Nacos 配置源，没配即只有本地配置；连接、凭据与分组的读法同框架 <see cref="NacosOptions.FromConfiguration"/>
/// 文档挂在配置根上、与 <c>appsettings.json</c> 同结构，排在全部本地来源之后；Data ID 按格式取 <see cref="JsonDataId"/> 或 <see cref="PropertiesDataId"/>
/// 首次加载失败即启动失败；运行中取不到时保留上一份、按周期重试。配置在日志之前构建，加载与轮询的失败写到标准错误
/// </remarks>
public static class HostConfigurationCenter
{
    /// <summary>
    /// JSON 格式文档的 Data ID
    /// </summary>
    public const string JsonDataId = "xihan-basicapp.json";

    /// <summary>
    /// Properties 格式文档的 Data ID
    /// </summary>
    public const string PropertiesDataId = "xihan-basicapp.properties";

    /// <summary>
    /// 配了 Nacos 时加入 Nacos 配置源
    /// </summary>
    /// <param name="configuration">宿主配置（调用方改完配置之后）</param>
    /// <returns>是否加入了 Nacos 配置源</returns>
    /// <remarks>
    /// 加入时同步取一次文档：要在读模块开关、Provider 与 <c>AddXiHan</c> 之前调用，宿主与框架的选项才读得到远端的值
    /// </remarks>
    public static bool AddNacos(IConfigurationManager configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // 与 AddXiHan 解析绑定用同一个解析器：配置节与 Service Binding 目录都算
        var binding = BindingResolver.Resolve(configuration).TryGetValue(NacosConfigurationFeature.ConnectionBinding, out var bound) ? Maybe.Some(bound) : Maybe.None<BindingValue>();
        var configured = (bound is not null && !string.IsNullOrWhiteSpace(bound.Value))
            || !string.IsNullOrWhiteSpace(configuration[$"{NacosOptions.ConfigurationSection}:ServerAddresses"]);
        if (!configured)
        {
            return false;
        }

        var options = NacosOptions.FromConfiguration(configuration, binding);
        configuration.AddXiHanNacos(options, new RemoteConfigurationOptions(options.Format == NacosConfigFormat.Properties ? PropertiesDataId : JsonDataId)
        {
            OnError = static error => Console.Error.WriteLine($"Nacos: {error}"),
        });
        return true;
    }
}
