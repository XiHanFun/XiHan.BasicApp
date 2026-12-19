// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Host;

/// <summary>
/// 可选模块的开关
/// </summary>
/// <remarks>
/// 配置键 <c>BasicApp:Modules:&lt;名&gt;:Enabled</c>（方案 5.12）：宿主据此决定是否 <c>UseFeature</c>；前端以菜单是否下发为准，同一开关语义
/// 没写即开启；写了必须是 <c>true</c> / <c>false</c>
/// </remarks>
public sealed record HostModules
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string ConfigurationSection = "BasicApp:Modules";

    /// <summary>
    /// 工作台模块
    /// </summary>
    public bool Workbench { get; init; } = true;

    /// <summary>
    /// 打印模块
    /// </summary>
    public bool Printing { get; init; } = true;

    /// <summary>
    /// 报表模块
    /// </summary>
    /// <remarks>
    /// 报表设计、报表中心与数据大屏；各包登记的报表数据集在它关掉时没有消费方
    /// </remarks>
    public bool Reporting { get; init; } = true;

    /// <summary>
    /// 在线聊天模块
    /// </summary>
    public bool Chat { get; init; } = true;

    /// <summary>
    /// 表单模块
    /// </summary>
    /// <remarks>
    /// 表单模板与单据；流程经 Contracts 用它绑定表单，关掉后流程不能绑定表单
    /// </remarks>
    public bool Forms { get; init; } = true;

    /// <summary>
    /// 工作流模块
    /// </summary>
    /// <remarks>
    /// 流程定义与实例、审批中心；引擎是宿主恒装的数据库工作流，关掉只关 BasicApp 的 Workflow 包
    /// </remarks>
    public bool Workflow { get; init; } = true;

    /// <summary>
    /// 代码生成模块
    /// </summary>
    /// <remarks>
    /// 只在平台一侧：数据源、表与列配置、模板、生成与零代码只读运行时
    /// </remarks>
    public bool CodeGeneration { get; init; } = true;

    /// <summary>
    /// AI 模块
    /// </summary>
    /// <remarks>
    /// 模型提供商、提示词、知识库与助手；助手经 Contracts 给聊天应答，关掉后聊天照常
    /// </remarks>
    public bool AI { get; init; } = true;

    /// <summary>
    /// 插件模块
    /// </summary>
    /// <remarks>
    /// 只在平台一侧：上传、核对、授权与安装插件包；开着时宿主同时装配框架的进程外插件宿主
    /// </remarks>
    public bool Plugins { get; init; } = true;

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <param name="configuration">宿主配置</param>
    /// <returns>各可选模块的开关</returns>
    public static HostModules FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return new HostModules { Workbench = Enabled(configuration, "Workbench"), Printing = Enabled(configuration, "Printing"), Reporting = Enabled(configuration, "Reporting"), Chat = Enabled(configuration, "Chat"), Forms = Enabled(configuration, "Forms"), Workflow = Enabled(configuration, "Workflow"), CodeGeneration = Enabled(configuration, "CodeGeneration"), AI = Enabled(configuration, "AI"), Plugins = Enabled(configuration, "Plugins") };
    }

    /// <summary>
    /// 读一个模块的开关
    /// </summary>
    /// <param name="configuration">宿主配置</param>
    /// <param name="module">模块名</param>
    /// <returns>没写为真，写的不是 true 或 false 时抛出、让启动失败</returns>
    private static bool Enabled(IConfiguration configuration, string module)
    {
        var key = $"{ConfigurationSection}:{module}:Enabled";
        var value = configuration[key];
        if (string.IsNullOrEmpty(value))
        {
            return true;
        }

        return bool.TryParse(value, out var enabled) ? enabled : throw new ArgumentException($"'{key}' must be 'true' or 'false', but was '{value}'.");
    }
}
