// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Seeds;

/// <summary>
/// 演示参数
/// </summary>
/// <param name="Owner">所属一侧：平台或租户 ID</param>
/// <param name="Key">参数键</param>
/// <param name="Name">名称</param>
/// <param name="Group">分组</param>
/// <param name="DataType">数据类型</param>
/// <param name="Value">值（明文）</param>
/// <param name="DefaultValue">缺省值</param>
/// <param name="Description">说明</param>
/// <param name="AllowTenantOverride">平台参数是否允许租户覆盖</param>
/// <param name="IsEncrypted">值是否加密落库</param>
/// <param name="Status">状态</param>
/// <param name="Order">排序号</param>
public sealed record DemoConfig(
    string Owner,
    string Key,
    string Name,
    string Group,
    ConfigDataType DataType,
    string? Value,
    string? DefaultValue,
    string Description,
    bool AllowTenantOverride = false,
    bool IsEncrypted = false,
    SettingStatus Status = SettingStatus.Active,
    int Order = 0);

/// <summary>
/// 演示参数与站点设置种子
/// </summary>
/// <remarks>
/// 号段 900 + 3，<c>BasicApp:Seed:EnableDemoData</c> 打开才写；这些参数系统不读，只是示例
/// 平台自定义参数覆盖五种数据类型、启用与停用、加密值、允许与不许覆盖；主演示租户覆盖其中几项（含一项已停用的覆盖），另有几项自己的参数，并覆盖内建的开放接口额度
/// <c>sample-tech</c> 把业务时区改成上海；两个租户各有自己的站点设置（系统名、标语与版权），平台的站点设置不动
/// 内建参数的元数据归 <c>settings.configs</c>，这里只建租户的覆盖行，元数据照登记的抄
/// 按（侧、参数键）只首写：写过（含已删除的）就不再碰
/// </remarks>
/// <param name="configs">参数仓储</param>
/// <param name="values">参数值规则</param>
/// <param name="sections">各包登记的内建参数</param>
/// <param name="sites">站点设置</param>
/// <param name="entries">参数缓存</param>
/// <param name="options">种子配置</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoConfigSeeder(
    IRepository<SysConfig, Guid> configs,
    ConfigValues values,
    IEnumerable<ConfigCatalogSection> sections,
    SiteProfiles sites,
    ConfigEntries entries,
    SeedOptions options,
    IIdGenerator<Guid> ids) : ISeeder
{
    private const string Platform = TenantIds.Platform;

    private const string Demo = DemoRoster.TenantId;

    private const string SampleTech = "sample-tech";

    /// <summary>
    /// 演示参数：平台的排在前面，租户覆盖平台参数时名称、分组与类型照平台的写
    /// </summary>
    public static IReadOnlyList<DemoConfig> Configs { get; } =
    [
        new(Platform, "portal.service-hotline", "客服热线", "企业门户", ConfigDataType.Text, "400-820-8820", null, "登录页与帮助中心展示的客服电话，租户可改成自己的", AllowTenantOverride: true, Order: 1010),
        new(Platform, "portal.announcement-banner", "首页横幅", "企业门户", ConfigDataType.Text, "年终结算期间（12 月 25 日至 31 日）报销与采购审批顺延，请提前提交。", null, "工作台顶部的横幅文字，为空即不显示", AllowTenantOverride: true, Order: 1020),
        new(Platform, "portal.maintenance-window", "例行维护窗口", "企业门户", ConfigDataType.Text, "每周日 02:00–04:00（北京时间）", null, "平台例行维护的时段，写进维护公告", Order: 1030),
        new(Platform, "portal.legacy-home-url", "旧门户地址", "企业门户", ConfigDataType.Text, "https://portal-old.example.com", null, "旧门户下线前的跳转地址，新门户上线后停用", Status: SettingStatus.Disabled, Order: 1040),
        new(Platform, "crm.opportunity.auto-close-days", "商机自动关闭天数", "客户管理", ConfigDataType.Number, "90", "60", "商机超过这么多天没有跟进即自动关闭为输单", AllowTenantOverride: true, Order: 1110),
        new(Platform, "crm.contract.approval-threshold", "合同审批金额阈值", "客户管理", ConfigDataType.Number, "500000", "200000", "合同金额（元）达到它即加签总经理审批", AllowTenantOverride: true, Order: 1120),
        new(Platform, "crm.lead.sources", "线索来源", "客户管理", ConfigDataType.Array, """["官网","展会","转介绍","电话营销","渠道伙伴"]""", null, "新建线索时可选的来源", AllowTenantOverride: true, Order: 1130),
        new(Platform, "finance.expense.receipt-required", "报销须附发票", "财务费用", ConfigDataType.Boolean, "true", "true", "提交报销单时是否必须上传发票", AllowTenantOverride: true, Order: 1210),
        new(Platform, "finance.expense.meal-allowance", "出差餐补标准", "财务费用", ConfigDataType.Json, """{"tier1":120,"tier2":100,"other":80}""", null, "每天的出差餐补（元）：tier1 一线城市、tier2 二线城市、other 其他", AllowTenantOverride: true, Order: 1220),
        new(Platform, "finance.expense.auto-approve-limit", "小额报销免审上限", "财务费用", ConfigDataType.Number, "200", null, "金额（元）不超过它的报销单免部门审批；财务要求逐笔审核，暂停使用", Status: SettingStatus.Disabled, Order: 1230),
        new(Platform, "hr.leave.annual-rules", "年假规则", "人事行政", ConfigDataType.Json, """{"base":5,"perYears":1,"max":15,"carryOverMonths":3}""", null, "base：入职满一年的年假天数；perYears：每满几年加一天；max：上限；carryOverMonths：结转到次年的月数", Order: 1310),
        new(Platform, "hr.attendance.workdays", "工作日", "人事行政", ConfigDataType.Array, """["mon","tue","wed","thu","fri"]""", """["mon","tue","wed","thu","fri"]""", "考勤按这些日子计工作日，节假日另按日历", AllowTenantOverride: true, Order: 1320),
        new(Platform, "hr.probation.months", "试用期月数", "人事行政", ConfigDataType.Number, "3", null, "新员工的试用期；已改按劳动合同约定，停用", Status: SettingStatus.Disabled, Order: 1330),
        new(Platform, "integration.erp.endpoint", "ERP 接口地址", "系统集成", ConfigDataType.Text, "https://erp.example.com/api/v2", null, "同步供应商与会计科目的 ERP 接口", Order: 1410),
        new(Platform, "integration.erp.api-key", "ERP 接口密钥", "系统集成", ConfigDataType.Text, "demo-placeholder-secret", null, "调用 ERP 接口的密钥，加密存放、读出不回显；演示值是占位符", IsEncrypted: true, Order: 1420),
        new(Platform, "integration.erp.sync-enabled", "每晚同步 ERP", "系统集成", ConfigDataType.Boolean, "false", "false", "是否每晚从 ERP 同步供应商与科目；演示环境关闭", Order: 1430),
        new(Demo, "portal.service-hotline", "客服热线", "企业门户", ConfigDataType.Text, "400-600-1234", null, "演示租户自己的客服电话"),
        new(Demo, "crm.opportunity.auto-close-days", "商机自动关闭天数", "客户管理", ConfigDataType.Number, "120", null, "大客户跟进周期长，放宽到 120 天"),
        new(Demo, "crm.lead.sources", "线索来源", "客户管理", ConfigDataType.Array, """["官网","展会","转介绍","老客户复购"]""", null, "演示租户的线索来源，去掉了电话营销"),
        new(Demo, "finance.expense.meal-allowance", "出差餐补标准", "财务费用", ConfigDataType.Json, """{"tier1":150,"tier2":120,"other":100}""", null, "演示租户的餐补高于平台标准"),
        new(Demo, "hr.attendance.workdays", "工作日", "人事行政", ConfigDataType.Array, """["mon","tue","wed","thu","fri","sat"]""", null, "大小周试行时的工作日；试行结束已停用，回到平台的工作日", Status: SettingStatus.Disabled),
        new(Demo, "project.weekly-report-deadline", "周报截止时间", "项目研发", ConfigDataType.Text, "每周五 18:00", null, "研发中心周报的提交截止时间", Order: 2010),
        new(Demo, "sales.quarterly-target", "季度销售目标", "客户管理", ConfigDataType.Number, "12000000", null, "销售部本季度的签约目标（元）", Order: 2020),
        new(Demo, "sales.commission-rates", "销售提成比例", "客户管理", ConfigDataType.Json, """{"newContract":0.05,"renewal":0.02,"cap":200000}""", null, "newContract：新签合同提成；renewal：续约提成；cap：单笔提成上限（元）", Order: 2030),
        new(SampleTech, "portal.service-hotline", "客服热线", "企业门户", ConfigDataType.Text, "400-100-2000", null, "示例科技的客服电话"),
    ];

    /// <summary>
    /// 租户对内建参数的覆盖值：所属一侧、参数键、值、说明
    /// </summary>
    public static IReadOnlyList<(string Owner, string Key, string Value, string Description)> BuiltInOverrides { get; } =
    [
        (Demo, "openplatform.api-credential-rate-limit", """{"permits":600,"periodSeconds":60}""", "演示租户的开放接口凭证每分钟最多调用 600 次"),
        (SampleTech, BusinessClock.ConfigKey, "Asia/Shanghai", "示例科技按北京时间切业务日"),
    ];

    /// <summary>
    /// 租户的站点设置
    /// </summary>
    public static IReadOnlyList<(string Owner, SiteSettings Settings)> Sites { get; } =
    [
        (Demo, new SiteSettings(
            Name: "演示协同办公",
            Subtitle: "审批、协作与组织管理，一处搞定",
            Description: "流程审批、在线表单、报表看板与即时沟通都在这里",
            CopyrightOwner: "演示租户",
            CopyrightUrl: "https://demo.example.com",
            CopyrightSince: "2024")),
        (SampleTech, new SiteSettings(
            Name: "示例科技工作台",
            Subtitle: "让每一次协作都有迹可循",
            CopyrightOwner: "示例科技有限公司",
            CopyrightUrl: "https://sample-tech.example.com",
            CopyrightSince: "2019")),
    ];

    /// <inheritdoc />
    public string Name => "settings.demo-configs";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 3;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没开演示数据就什么都不写
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var cancellationToken = context.CancellationToken;
        // 连已删除的一起查：写过一次就不再写，运营删掉的不会长回来
        var keys = Configs.Select(static c => c.Key).Concat(BuiltInOverrides.Select(static o => o.Key)).Append(SiteSettings.ConfigKey).Distinct(StringComparer.Ordinal).ToList();
        var existing = await configs.ListAsync(EntityQuery.All<SysConfig>().Where(new Specification<SysConfig>(c => keys.Contains(c.Key))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false);
        var written = existing.Select(static c => (c.OwnerTenantId, c.Key)).ToHashSet();
        var rows = new List<SysConfig>();
        // 先攒演示参数，再攒租户对内建参数的覆盖，最后一次写入
        foreach (var seed in Configs.Where(c => !written.Contains((c.Owner, c.Key))))
        {
            var row = RowOf(seed);
            if (!row.TryGetValue(out var config))
            {
                return row.Error!;
            }

            rows.Add(config);
        }

        // 覆盖行的名称、分组与类型照内建参数的登记来
        var descriptors = sections.SelectMany(static s => s.Configs).ToDictionary(static d => d.Key, StringComparer.Ordinal);
        foreach (var (owner, key, value, description) in BuiltInOverrides.Where(o => !written.Contains((o.Owner, o.Key))))
        {
            // 登记它的包没装即没有这个内建参数，覆盖也就无从谈起
            if (!descriptors.TryGetValue(key, out var descriptor) || !descriptor.AllowTenantOverride)
            {
                continue;
            }

            var row = RowOf(new DemoConfig(owner, key, descriptor.Name, descriptor.Group, descriptor.DataType, value, null, description, Order: descriptor.Order));
            if (!row.TryGetValue(out var config))
            {
                return row.Error!;
            }

            rows.Add(config);
        }

        if (rows.Count > 0)
        {
            foreach (var outcome in await configs.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }

            // 写入之前可能缓存过「这一侧没有这个键」，逐个失效
            foreach (var row in rows)
            {
                await entries.InvalidateAsync(row.OwnerTenantId, row.Key, cancellationToken).ConfigureAwait(false);
            }
        }

        // 租户的站点设置走它自己的保存流程，同样只在没写过时写
        foreach (var (owner, settings) in Sites.Where(s => !written.Contains((s.Owner, SiteSettings.ConfigKey))))
        {
            var saved = await sites.SaveAsync(owner, settings, cancellationToken).ConfigureAwait(false);
            if (saved.IsFailure)
            {
                return saved.Error!;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 核对一条演示参数并拼成要插入的行
    /// </summary>
    /// <remarks>
    /// 值按数据类型与登记的要求核对一遍：演示数据写错了在种子里就报出来，不留给读取时
    /// </remarks>
    /// <param name="seed">演示参数，值是明文</param>
    /// <returns>要插入的行；值不合规即失败</returns>
    private Result<SysConfig> RowOf(DemoConfig seed)
    {
        var valid = ConfigValues.Validate(seed.DataType, seed.Value, seed.DefaultValue);
        if (valid.IsFailure)
        {
            return valid.Error!;
        }

        var accepted = values.Accept(seed.Key, seed.Value);
        if (accepted.IsFailure)
        {
            return accepted.Error!;
        }

        var platform = SettingsScope.IsPlatform(seed.Owner);
        return new SysConfig
        {
            Id = ids.NewId(),
            OwnerTenantId = seed.Owner,
            Key = seed.Key,
            Name = seed.Name,
            Group = seed.Group,
            Value = seed.IsEncrypted ? values.Protect(seed.Value) : seed.Value,
            DefaultValue = seed.DefaultValue,
            DataType = seed.DataType,
            IsEncrypted = seed.IsEncrypted,
            AllowTenantOverride = platform && seed.AllowTenantOverride,
            Status = seed.Status,
            Order = seed.Order,
            Description = seed.Description,
        };
    }
}
