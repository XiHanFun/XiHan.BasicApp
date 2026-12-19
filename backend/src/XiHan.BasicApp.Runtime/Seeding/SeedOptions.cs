// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.Runtime.Seeding;

/// <summary>
/// 种子配置 <c>BasicApp:Seed</c>：是否写演示数据、超级管理员的初始密码
/// </summary>
public sealed record SeedOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:Seed";

    /// <summary>
    /// 初始超级管理员的登录名
    /// </summary>
    public const string SuperAdminUserName = "superadmin";

    /// <summary>
    /// 是否执行演示数据种子（号段 900）
    /// </summary>
    public bool EnableDemoData { get; init; }

    /// <summary>
    /// 超级管理员的初始密码
    /// </summary>
    /// <remarks>
    /// 只在账号不存在、首次写入时使用；这时没配就失败，不落一个公开的缺省密码。开发环境的配置文件里写了 <c>SuperAdmin@123</c>
    /// </remarks>
    public string? SuperAdminPassword { get; init; }

    /// <summary>
    /// 启动时是否执行种子
    /// </summary>
    /// <remarks>
    /// 配置键 <c>RunOnStartup</c>，缺省关，由 <c>seed</c> 命令或部署流程执行。开发环境打开，首次运行即写好超级管理员与各目录；种子可重复执行，每次启动跑一遍
    /// </remarks>
    public bool RunOnStartup { get; init; }

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <param name="configuration">应用配置</param>
    /// <returns>种子配置，没写的键取缺省值</returns>
    public static SeedOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var options = new SeedOptions();
        // 两个开关没写即缺省（关）；写了却不是 true / false 就抛出，不悄悄当作关
        var demo = configuration[$"{ConfigurationSection}:EnableDemoData"];
        if (!string.IsNullOrEmpty(demo))
        {
            options = bool.TryParse(demo, out var enabled)
                ? options with { EnableDemoData = enabled }
                : throw new ArgumentException($"'{ConfigurationSection}:EnableDemoData' must be 'true' or 'false', but was '{demo}'.");
        }

        var startup = configuration[$"{ConfigurationSection}:RunOnStartup"];
        if (!string.IsNullOrEmpty(startup))
        {
            options = bool.TryParse(startup, out var enabled)
                ? options with { RunOnStartup = enabled }
                : throw new ArgumentException($"'{ConfigurationSection}:RunOnStartup' must be 'true' or 'false', but was '{startup}'.");
        }

        // 只有空白的密码当作没配，首次写入超级管理员时由那边报错
        var password = configuration[$"{ConfigurationSection}:SuperAdminPassword"];
        if (!string.IsNullOrWhiteSpace(password))
        {
            options = options with { SuperAdminPassword = password };
        }

        return options;
    }
}
