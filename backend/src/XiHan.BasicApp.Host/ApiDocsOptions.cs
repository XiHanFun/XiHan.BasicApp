// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Host;

/// <summary>
/// 接口文档开关 <c>BasicApp:ApiDocs:Enabled</c>
/// </summary>
/// <remarks>
/// 缺省只在 Development 打开；打开时映射 <c>/openapi.json</c>（绕过内核管道、不鉴权）与 <c>/scalar</c>
/// </remarks>
public sealed record ApiDocsOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:ApiDocs";

    /// <summary>
    /// 是否映射接口文档端点
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// 从配置读取接口文档开关
    /// </summary>
    /// <remarks>
    /// 没写时按环境决定
    /// </remarks>
    /// <param name="configuration">宿主配置</param>
    /// <param name="environment">宿主环境</param>
    /// <returns>接口文档开关</returns>
    public static ApiDocsOptions FromConfiguration(IConfiguration configuration, IHostEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        ArgumentNullException.ThrowIfNull(environment);
        var raw = configuration[$"{ConfigurationSection}:Enabled"];
        // 没写：只有 Development 打开
        if (string.IsNullOrEmpty(raw))
        {
            return new ApiDocsOptions { Enabled = environment.IsDevelopment() };
        }

        // 写了就以写的为准；不是 true 或 false 直接让启动失败，不猜
        return bool.TryParse(raw, out var enabled)
            ? new ApiDocsOptions { Enabled = enabled }
            : throw new ArgumentException($"'{ConfigurationSection}:Enabled' must be 'true' or 'false', but was '{raw}'.");
    }
}
