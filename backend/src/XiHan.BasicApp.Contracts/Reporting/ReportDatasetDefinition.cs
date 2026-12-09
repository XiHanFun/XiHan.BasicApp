// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using XiHan.BasicApp.Contracts.Security;

namespace XiHan.BasicApp.Contracts.Reporting;

/// <summary>
/// 报表数据集的定义
/// </summary>
/// <remarks>
/// 业务包在 <c>Configure</c> 里经 <see cref="ReportDatasetServiceCollectionExtensions.AddReportDataset{TDataset}"/> 登记字段、参数、取数要的权限码与作用侧，取数由同时登记的 <see cref="IReportDataset"/> 实现
/// Reporting 是门卫：先核对作用侧、权限码与参数，再调实现取数，最后套字段安全、只留声明的字段、核对行数上限；租户过滤与数据范围由实现自己套（与它的列表查询一致）
/// 规则见 <see cref="ReportDatasetRules"/>，Reporting 启动时校验，不合法或编码重复即启动失败；Reporting 关掉时没有消费方，登记照样无害
/// </remarks>
/// <param name="Code">编码：如 <c>auditing.login-logs</c>，不超过 100 个字符、不含空白，登记后不变</param>
/// <param name="Name">设计器里显示的名称</param>
/// <param name="Scope">哪一侧能用</param>
/// <param name="Permissions">取数要全部持有的权限码：至少一个，须已登记且作用侧覆盖本数据集</param>
/// <param name="Fields">字段：至少一个，名称唯一</param>
/// <param name="Parameters">参数：名称唯一，不与字段同名也可以</param>
/// <param name="TimeRange">时间区间：把两个 <c>date</c> 参数换成业务时区里的起止时刻并限制跨度</param>
/// <param name="FieldSecurityEntity">套用哪个字段安全实体的规则（按同名字段），须已登记</param>
/// <param name="MaxRows">本数据集的行数上限：比全局上限小时生效</param>
public sealed record ReportDatasetDefinition(
    string Code,
    string Name,
    PermissionScope Scope,
    IReadOnlyList<string> Permissions,
    IReadOnlyList<ReportDatasetField> Fields,
    IReadOnlyList<ReportDatasetParameter>? Parameters = null,
    ReportDatasetTimeRange? TimeRange = null,
    string? FieldSecurityEntity = null,
    int? MaxRows = null);

/// <summary>
/// 报表数据集的一个字段
/// </summary>
/// <param name="Name">字段名：数据行里的键（与实现的行类型序列化出的属性名一致），不含空白、不以 <c>$</c> 开头</param>
/// <param name="Type">字段类型，见 <see cref="ReportFieldTypes"/></param>
/// <param name="Title">设计器里显示的标题</param>
public sealed record ReportDatasetField(string Name, string Type, string Title);

/// <summary>
/// 报表数据集的一个参数
/// </summary>
/// <remarks>
/// 取值由报表里的绑定传来，Reporting 按类型核对后交给实现：<c>date</c> 是 <c>YYYY-MM-DD</c>，<c>datetime</c> 是 ISO 8601，多选参数是数组
/// 按某个字段筛选的参数与那个字段同名：字段对调用方受保护（字段安全）时 Reporting 据此拒绝取数；实现里不做跨字段的关键字匹配，免得绕过这道核对
/// </remarks>
/// <param name="Name">参数名：不含空白，数据集内唯一</param>
/// <param name="Type">参数类型，见 <see cref="ReportFieldTypes"/></param>
/// <param name="Title">设计器里显示的标题</param>
/// <param name="Required">取数时必须给值</param>
/// <param name="Multiple">接受多个值</param>
/// <param name="Options">字符串参数允许的取值：给了即只认这些</param>
public sealed record ReportDatasetParameter(string Name, string Type, string Title, bool Required = false, bool Multiple = false, IReadOnlyList<string>? Options = null);

/// <summary>
/// 报表数据集的时间区间
/// </summary>
/// <remarks>
/// <see cref="From"/> 与 <see cref="To"/> 是本数据集两个单选的 <c>date</c> 参数，按业务时区换成起止时刻（起含、止不含，止是结束日次日零点）交给实现
/// 都不给即最近 <see cref="DefaultDays"/> 天（含今天）；只给起即到今天；只给止即往前 <see cref="DefaultDays"/> 天。起晚于止或跨度超过 <see cref="MaxDays"/> 即参数不合格
/// </remarks>
/// <param name="From">起始日期的参数名</param>
/// <param name="To">结束日期的参数名</param>
/// <param name="MaxDays">最大跨度（天，含首尾）</param>
/// <param name="DefaultDays">不给日期时取最近几天</param>
public sealed record ReportDatasetTimeRange(string From, string To, int MaxDays, int DefaultDays);

/// <summary>
/// 报表字段与参数的类型
/// </summary>
/// <remarks>
/// 与报表定义里的字段类型一一对应
/// </remarks>
public static class ReportFieldTypes
{
    /// <summary>
    /// 字符串
    /// </summary>
    public const string Text = "string";

    /// <summary>
    /// 数字
    /// </summary>
    public const string Number = "number";

    /// <summary>
    /// 布尔
    /// </summary>
    public const string Boolean = "boolean";

    /// <summary>
    /// 日期（<c>YYYY-MM-DD</c>）
    /// </summary>
    public const string Date = "date";

    /// <summary>
    /// 日期时间（ISO 8601）
    /// </summary>
    public const string DateTime = "datetime";

    /// <summary>
    /// 全部类型
    /// </summary>
    public static IReadOnlySet<string> All { get; } = new HashSet<string>(StringComparer.Ordinal) { Text, Number, Boolean, Date, DateTime };
}

/// <summary>
/// 一条报表数据集的登记
/// </summary>
/// <remarks>
/// 以单例投进容器，Reporting 的注册表在启动时统一收下并校验；取数时按 <see cref="Implementation"/> 从调用的作用域里取实现
/// </remarks>
/// <param name="Definition">数据集定义</param>
/// <param name="Implementation">取数实现的类型</param>
public sealed record ReportDatasetRegistration(ReportDatasetDefinition Definition, Type Implementation);

/// <summary>
/// 报表数据集的登记
/// </summary>
public static class ReportDatasetServiceCollectionExtensions
{
    /// <summary>
    /// 登记一个报表数据集
    /// </summary>
    /// <remarks>
    /// 定义以单例登记，实现以 Scoped 登记；重复的编码与不合法的定义在 Reporting 启动时报出，不在这里判
    /// </remarks>
    /// <typeparam name="TDataset">取数实现</typeparam>
    /// <param name="services">服务集合</param>
    /// <param name="definition">数据集定义</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddReportDataset<TDataset>(this IServiceCollection services, ReportDatasetDefinition definition)
        where TDataset : class, IReportDataset
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(definition);
        services.TryAddScoped<TDataset>();
        return services.AddSingleton(new ReportDatasetRegistration(definition, typeof(TDataset)));
    }
}
