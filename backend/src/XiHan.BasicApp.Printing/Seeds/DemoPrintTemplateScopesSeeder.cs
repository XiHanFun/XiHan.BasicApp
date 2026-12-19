// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Printing.Domain.Entities;
using XiHan.BasicApp.Printing.Domain.Services;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Printing.Seeds;

/// <summary>
/// 一张按作用域铺开的演示打印模板
/// </summary>
/// <param name="Owner">所属一侧</param>
/// <param name="Code">模板编码；与全局模板同编码即覆盖它</param>
/// <param name="Name">模板名称</param>
/// <param name="Source">沿用哪张演示模板的设计与数据源</param>
/// <param name="Author">维护人的登录名</param>
/// <param name="DaysAgo">建立距今的天数</param>
/// <param name="Order">排序</param>
/// <param name="Remark">备注</param>
/// <param name="Disabled">是否停用</param>
/// <param name="AllowTenantUse">全局模板是否向租户开放</param>
public sealed record PrintingDemoScopedTemplate(string Owner, string Code, string Name, string Source, string Author, int DaysAgo, int Order, string Remark, bool Disabled = false, bool AllowTenantUse = false);

/// <summary>
/// 租户模板与按作用域覆盖的演示种子
/// </summary>
/// <remarks>
/// 号段 900 + 50 + 1，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在平台全局的六张之后：
/// <c>demo</c> 有自己的模板（同编码覆盖全局的送货单、停用的覆盖不生效而退回全局的取件凭条、只属于本租户的几张与一张停用的），
/// <c>sample-tech</c> 覆盖一张；平台一侧再补一张不向租户开放的与一张停用的全局模板
/// 设计与数据源沿用 <see cref="PrintingDemoCatalog"/> 的演示模板，维护人是名册里的人，时间往前推到最近 30 天内
/// 按所属侧与编码只首写（含已删除的行）：已有的不改，删掉的不补回；写完失效各编码的解析缓存
/// </remarks>
/// <param name="unitOfWork">工作单元</param>
/// <param name="users">用户目录</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
/// <param name="options">种子配置</param>
/// <param name="cache">共享缓存</param>
public sealed class DemoPrintTemplateScopesSeeder(SqlSugarUnitOfWork unitOfWork, IUserDirectory users, IIdGenerator<Guid> ids, TimeProvider clock, SeedOptions options, ISharedCache cache) : ISeeder
{
    /// <summary>
    /// 各侧的模板
    /// </summary>
    public static IReadOnlyList<PrintingDemoScopedTemplate> Templates { get; } =
    [
        new(DemoRoster.TenantId, "demo.delivery-note", "送货单（本公司版）", "demo.delivery-note", "songtao", 21, 10, "演示数据：与全局送货单同编码，本租户打印时用这一张"),
        new(DemoRoster.TenantId, "demo.pickup-receipt", "取件凭条（试用版）", "demo.pickup-receipt", "jiangbo", 17, 20, "演示数据：停用的覆盖不生效，本租户打印时退回全局的取件凭条", Disabled: true),
        new(DemoRoster.TenantId, "demo.sales-order", "销售出库单", "demo.delivery-note", "tangmin", 14, 30, "演示数据：本租户自己的模板，沿用送货单的数据源"),
        new(DemoRoster.TenantId, "demo.asset-inspection", "机房资产巡检单", "demo.inspection", "jiangbo", 9, 40, "演示数据：运维部每周巡检打印"),
        new(DemoRoster.TenantId, "demo.price-notice", "调价通知函", "demo.formats", "maxiaoyu", 6, 50, "演示数据：活动结束，模板停用", Disabled: true),
        new(DemoRoster.TenantId, "demo.element-sandbox", "元素练习", "demo.element-overview", "lina", 2, 60, "演示数据：设计师练习排版用"),
        new("sample-tech", "demo.formats", "格式示例（示例科技）", "demo.formats", "zhoumin", 8, 10, "演示数据：示例科技覆盖了全局的格式示例"),
        new(TenantIds.Platform, "demo.inspection-internal", "设备巡检记录（平台内部）", "demo.inspection", "platform.ops", 19, 70, "演示数据：只给平台运维用，不向租户开放"),
        new(TenantIds.Platform, "demo.outage-notice-legacy", "停电检修通知（旧版）", "demo.outage-notice", SeedOptions.SuperAdminUserName, 28, 80, "演示数据：已被新版取代，停用", Disabled: true, AllowTenantUse: true),
    ];

    /// <inheritdoc />
    public string Name => "printing.demo-scopes";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 5) + 1;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没打开演示数据就不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var cancellationToken = context.CancellationToken;
        var db = unitOfWork.ConnectionFor(typeof(SysPrintTemplate));
        // 连已删除的一起查：写过的不再写，删掉的也不补回
        var owners = Templates.Select(static t => t.Owner).Distinct().ToList();
        var codes = Templates.Select(static t => t.Code).Distinct().ToList();
        var existing = (await db.Queryable<SysPrintTemplate>().ClearFilter().Where(t => owners.Contains(t.OwnerTenantId) && codes.Contains(t.TemplateCode)).Select(t => new { t.OwnerTenantId, t.TemplateCode }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(static t => (t.OwnerTenantId, t.TemplateCode))
            .ToHashSet();
        var pending = Templates.Where(t => !existing.Contains((t.Owner, t.Code))).ToList();
        if (pending.Count == 0)
        {
            return Result.Success();
        }

        // 维护人按登录名在各自那一侧找，找不到就留空
        var authors = new Dictionary<(string, string), string>();
        foreach (var owner in pending.Select(static t => t.Owner).Distinct())
        {
            foreach (var user in await users.SearchInSideAsync(owner, null, 200, cancellationToken).ConfigureAwait(false))
            {
                authors.TryAdd((owner, user.UserName), user.Id.ToString());
            }
        }

        var now = clock.GetUtcNow();
        // 设计与数据源沿用演示目录里的那张；建立时间按天数往前推，停用的那些再补一次修改
        var rows = pending.Select(demo =>
        {
            var source = PrintingDemoCatalog.Templates.Single(t => t.Code == demo.Source);
            var author = authors.GetValueOrDefault((demo.Owner, demo.Author));
            var created = now.AddDays(-demo.DaysAgo);
            return new SysPrintTemplate
            {
                Id = ids.NewId(),
                OwnerTenantId = demo.Owner,
                TemplateCode = demo.Code,
                TemplateName = demo.Name,
                DataSourceCode = source.DataSourceCode,
                TemplateJson = PrintingDemoCatalog.LoadTemplateJson(source.Code),
                AllowTenantUse = demo.Owner == TenantIds.Platform && demo.AllowTenantUse,
                Status = demo.Disabled ? PrintTemplateStatus.Disabled : PrintTemplateStatus.Active,
                Order = demo.Order,
                Remark = demo.Remark,
                CreatedAt = created,
                CreatedBy = author,
                ModifiedAt = demo.Disabled ? created.AddDays(demo.DaysAgo / 2.0) : null,
                ModifiedBy = demo.Disabled ? author : null,
                ConcurrencyStamp = Guid.NewGuid().ToString("N"),
            };
        }).ToList();
        // 直接用连接插入：经仓储建立时间会被写成此刻。先确保已在事务里
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        await db.Insertable(rows).ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        // 之前可能缓存了「没有」，写入后让这些编码重新解析
        foreach (var row in rows)
        {
            await PrintTemplateResolver.InvalidateAsync(cache, row, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }
}
