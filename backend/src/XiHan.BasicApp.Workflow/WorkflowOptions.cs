// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;

namespace XiHan.BasicApp.Workflow;

/// <summary>
/// 工作流模块的配置（<c>BasicApp:Workflow</c>）
/// </summary>
/// <remarks>
/// 引擎本身的配置在框架节 <c>XiHan:Workflow</c>；写错的值启动即失败，不悄悄退回缺省
/// </remarks>
public sealed class WorkflowOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string Section = "BasicApp:Workflow";

    /// <summary>
    /// 同一条待办两次催办之间至少隔多少分钟，缺省 30
    /// </summary>
    public int UrgeCooldownMinutes { get; init; } = 30;

    /// <summary>
    /// 催办的冷却时间
    /// </summary>
    public TimeSpan UrgeCooldown => TimeSpan.FromMinutes(UrgeCooldownMinutes);

    /// <summary>
    /// 从配置读
    /// </summary>
    /// <param name="configuration">配置</param>
    public static WorkflowOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(Section);
        var defaults = new WorkflowOptions();
        return new WorkflowOptions
        {
            UrgeCooldownMinutes = PositiveOf(section, nameof(UrgeCooldownMinutes), defaults.UrgeCooldownMinutes),
        };
    }

    private static int PositiveOf(IConfigurationSection section, string key, int fallback)
    {
        var value = section[key];
        return string.IsNullOrEmpty(value)
            ? fallback
            : int.TryParse(value, out var parsed) && parsed > 0 ? parsed : throw new ArgumentException($"'{Section}:{key}' must be a positive integer, but was '{value}'.");
    }
}
