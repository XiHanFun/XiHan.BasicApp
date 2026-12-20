// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.Runtime.Demo;

/// <summary>
/// 演示环境配置 <c>BasicApp:Demo</c>
/// </summary>
public sealed record DemoModeOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:Demo";

    /// <summary>
    /// 是否只读
    /// </summary>
    /// <remarks>
    /// 缺省关。打开后经 HTTP、gRPC、MCP 进来的写入操作与上传端点一律拒绝（<see cref="RuntimeErrors.DemoReadOnly"/>），登录、刷新、退出、切换租户等会话操作照常；
    /// 种子、作业与消息派发等内部调用不受影响。前端经站点解析得知，显示只读标识、不同步个人偏好
    /// </remarks>
    public bool ReadOnly { get; init; }

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <param name="configuration">应用配置</param>
    /// <returns>演示环境配置</returns>
    public static DemoModeOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var value = configuration[$"{ConfigurationSection}:ReadOnly"];
        // 没配即不是只读演示环境
        if (string.IsNullOrEmpty(value))
        {
            return new DemoModeOptions();
        }

        // 写错直接抛出，不悄悄当作没打开
        return bool.TryParse(value, out var readOnly)
            ? new DemoModeOptions { ReadOnly = readOnly }
            : throw new ArgumentException($"'{ConfigurationSection}:ReadOnly' must be 'true' or 'false', but was '{value}'.");
    }
}
