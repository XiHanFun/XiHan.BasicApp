// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Reporting.Domain.Services;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Reporting.Seeds;

/// <summary>
/// 租户报表与各种发布状态的演示种子
/// </summary>
/// <remarks>
/// 号段 900 + 60 + 1，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在平台全局的三张之后：
/// <c>demo</c> 有自己的明细表、分组报表与交叉表，覆盖已发布多个版本、有未发布的修改、只有草稿与已停用，另有一张同编码覆盖全局的用户清单；
/// 平台一侧补一张不向租户开放的分组报表与一张停用的交叉表。维护人是名册里的人，时间往前推到最近 30 天内
/// 写法见 <see cref="DemoReportLibrary"/>
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="users">用户目录</param>
/// <param name="registry">数据集注册表</param>
/// <param name="validator">报表定义校验</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
/// <param name="options">种子配置</param>
/// <param name="cache">共享缓存</param>
public sealed class DemoReportStatesSeeder(
    SqlSugarUnitOfWork unitOfWork,
    IUserDirectory users,
    ReportDatasetRegistry registry,
    ReportDefinitionValidator validator,
    IIdGenerator<Guid> ids,
    TimeProvider clock,
    SeedOptions options,
    ISharedCache cache) : ISeeder
{
    /// <summary>
    /// 要写的报表
    /// </summary>
    internal static IReadOnlyList<ReportingDemoLibraryReport> Reports { get; } =
    [
        new(DemoRoster.TenantId, "demo.users", "本公司花名册", "general", "hr", 26, 2, false, 10, "演示数据：与全局的用户清单同编码，本租户的报表中心看到这一张"),
        new(DemoRoster.TenantId, "demo.users-by-department", "部门成员", "general", "yangqing", 19, 1, true, 20, "演示数据：分组报表；草稿里加了最后登录时间还没发布"),
        new(DemoRoster.TenantId, "demo.operation-logs-by-user", "操作日志（按操作人）", "operations", "jiangbo", 24, 3, false, 30, "演示数据：分组报表，已发布三个版本"),
        new(DemoRoster.TenantId, "demo.login-matrix", "登录事件分布", "security", "chenjing", 2, 0, false, 40, "演示数据：交叉表，还在设计中，只有草稿"),
        new(DemoRoster.TenantId, "demo.notifications", "通知清单", "general", "maxiaoyu", 21, 1, false, 50, "演示数据：明细表，已改用通知触达大屏，停用", Disabled: true),
        new(TenantIds.Platform, "demo.operation-logs-by-user", "平台操作日志（按操作人）", "operations", "platform.ops", 17, 2, true, 40, "演示数据：只给平台运维看，不向租户开放；草稿里加了客户端地址还没发布"),
        new(TenantIds.Platform, "demo.login-matrix", "登录事件分布", "security", "platform.audit", 23, 1, false, 50, "演示数据：交叉表，已被登录概况取代，停用", Disabled: true, AllowTenantUse: true),
    ];

    /// <inheritdoc />
    public string Name => "reporting.demo.states";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 6) + 1;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return !options.EnableDemoData
            ? Result.Success()
            : await new DemoReportLibrary(unitOfWork, users, registry, validator, ids, clock, cache).WriteAsync(Reports, context.CancellationToken).ConfigureAwait(false);
    }
}
