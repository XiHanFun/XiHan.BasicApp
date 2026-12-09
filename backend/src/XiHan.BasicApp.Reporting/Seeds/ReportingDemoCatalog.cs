// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Reporting.Seeds;

/// <summary>
/// 一张演示报表的登记
/// </summary>
/// <param name="Code">报表编码（也是报表定义的 <c>id</c>）</param>
/// <param name="Name">报表名称</param>
/// <param name="CategoryCode">报表分类</param>
/// <param name="RefreshSeconds">数据大屏的刷新间隔（秒）</param>
/// <param name="Remark">备注</param>
public sealed record ReportingDemoReport(string Code, string Name, string CategoryCode, int? RefreshSeconds, string Remark);

/// <summary>
/// 报表演示目录：三张演示报表
/// </summary>
/// <remarks>
/// 报表定义是嵌入的 <c>Seeds/Demo/*.json</c>，前端用例读同一批文件核对它们能通过报表设计器的完整校验；
/// 各用一个示例数据集：登录日志的看板、用户的明细表与流程实例的交叉表。由 <see cref="DemoReportSeeder"/> 写入并发布
/// </remarks>
public static class ReportingDemoCatalog
{
    /// <summary>
    /// 演示报表，按排序先后
    /// </summary>
    public static IReadOnlyList<ReportingDemoReport> Reports { get; } =
    [
        new("demo.login-overview", "登录概况", "security", 60, "演示数据：看板，指标卡片、每日趋势、事件占比与最近的失败记录"),
        new("demo.users", "用户清单", "general", null, "演示数据：明细表，排序与合计行"),
        new("demo.workflow-instances", "流程实例统计", "workflow", null, "演示数据：交叉表，按流程与状态计数"),
    ];

    /// <summary>
    /// 读出演示报表的定义 JSON
    /// </summary>
    /// <param name="code">报表编码</param>
    /// <returns>报表定义 JSON</returns>
    /// <exception cref="InvalidOperationException">资源缺失</exception>
    public static string LoadReportJson(string code)
    {
        var name = $"Demo/{code}.json";
        using var stream = typeof(ReportingDemoCatalog).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Reporting demo resource '{name}' is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
