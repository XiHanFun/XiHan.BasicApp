// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.Json;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 测试宿主不读部署者本机的生产配置
/// </summary>
/// <remarks>
/// 宿主的 <c>appsettings.Production.json</c> 不入库（仓库里只有 <c>appsettings.ProductionExample.json</c> 样例），本机有这份文件时随项目引用复制进测试的输出目录
/// 测试宿主不指定环境即 Production，会把它读进来：本机的缺省语言、演示数据、登录方式、Passkey 与站点地址盖过仓库里的缺省值，用例在本机失败、在没有这份文件的 CI 上通过
/// </remarks>
public static class LocalHostSettings
{
    /// <summary>
    /// 部署者本机的生产配置文件名
    /// </summary>
    private const string ProductionFile = "appsettings.Production.json";

    /// <summary>
    /// 从宿主的配置来源里去掉本机的生产配置文件
    /// </summary>
    /// <remarks>
    /// 在建宿主的回调里、叠加用例设置之前调用；别的环境的配置文件（如换成 Development 的用例读的 <c>appsettings.Development.json</c>）照常读
    /// </remarks>
    /// <param name="configuration">宿主的配置</param>
    public static void Exclude(IConfigurationBuilder configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        foreach (var source in configuration.Sources.OfType<JsonConfigurationSource>().Where(static source => string.Equals(source.Path, ProductionFile, StringComparison.OrdinalIgnoreCase)).ToList())
        {
            configuration.Sources.Remove(source);
        }
    }
}
