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
/// 数据大屏的演示种子
/// </summary>
/// <remarks>
/// 号段 900 + 60 + 2，<c>BasicApp:Seed:EnableDemoData</c> 打开才写：三块看板，数据集都是演示数据里有数的
/// <c>demo</c> 的人员概况（用户）与运营监控（操作日志，30 秒刷新，草稿有未发布的修改），平台一侧向租户开放的通知触达（通知公告）；
/// 加上平台全局的登录概况，演示租户的大屏页有四块、平台有两块。写法见 <see cref="DemoReportLibrary"/>
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="users">用户目录</param>
/// <param name="registry">数据集注册表</param>
/// <param name="validator">报表定义校验</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
/// <param name="options">种子配置</param>
/// <param name="cache">共享缓存</param>
public sealed class DemoReportScreensSeeder(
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
    /// 要写的大屏
    /// </summary>
    internal static IReadOnlyList<ReportingDemoLibraryReport> Screens { get; } =
    [
        new(DemoRoster.TenantId, "demo.people-overview", "人员概况大屏", "general", DemoRoster.AdminUserName, 16, 1, false, 60, "演示数据：看板，成员人数、状态占比与各部门人数", RefreshSeconds: 300),
        new(DemoRoster.TenantId, "demo.operation-monitor", "运营监控大屏", "operations", "jiangbo", 11, 2, true, 70, "演示数据：看板，30 秒刷新；草稿里加了最慢的操作还没发布", RefreshSeconds: 30),
        new(TenantIds.Platform, "demo.notification-reach", "通知触达大屏", "operations", SeedOptions.SuperAdminUserName, 13, 1, false, 60, "演示数据：看板，向租户开放，通知数、接收人次与类型占比", RefreshSeconds: 60, AllowTenantUse: true),
    ];

    /// <inheritdoc />
    public string Name => "reporting.demo-screens";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 6) + 2;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return !options.EnableDemoData
            ? Result.Success()
            : await new DemoReportLibrary(unitOfWork, users, registry, validator, ids, clock, cache).WriteAsync(Screens, context.CancellationToken).ConfigureAwait(false);
    }
}
