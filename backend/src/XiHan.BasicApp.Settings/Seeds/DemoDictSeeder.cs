// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Infrastructure;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Seeds;

/// <summary>
/// 演示字典项
/// </summary>
/// <param name="Code">项编码</param>
/// <param name="Name">显示名</param>
/// <param name="Value">附加值</param>
/// <param name="Parent">上级项的编码（上级排在前面）</param>
/// <param name="IsDefault">是否缺省项</param>
/// <param name="Status">状态</param>
/// <param name="Metadata">元数据（JSON 对象）</param>
public sealed record DemoDictItem(string Code, string Name, string? Value, string? Parent = null, bool IsDefault = false, SettingStatus Status = SettingStatus.Active, string? Metadata = null);

/// <summary>
/// 演示字典
/// </summary>
/// <param name="Code">字典编码</param>
/// <param name="Name">名称</param>
/// <param name="Scenario">演示的情形（写进字典说明）</param>
/// <param name="Items">字典项</param>
/// <param name="Category">分类</param>
/// <param name="Owner">所属一侧：平台或租户 ID</param>
/// <param name="Status">状态</param>
public sealed record DemoDict(string Code, string Name, string Scenario, IReadOnlyList<DemoDictItem> Items, string Category = "客户管理", string Owner = TenantIds.Platform, SettingStatus Status = SettingStatus.Active);

/// <summary>
/// 演示字典种子
/// </summary>
/// <remarks>
/// 号段 900 + 2，<c>BasicApp:Seed:EnableDemoData</c> 打开才写；这些字典系统不依赖，只是示例
/// 平台字典（租户可见可用、改不了）是各演示单据共用的业务字典：客户、合同、商机、报销、请假、采购、工单与项目；主演示租户另有几本自己的字典
/// 覆盖平铺与树形、缺省项、停用项、停用的字典与带元数据的项
/// 按字典编码只首写：本侧写过一次（含已删除的）或别的一侧已有同码（字典不覆盖）就不再碰
/// 另往 Identity 登记的内建字典「外部主体类别」写几个示例类别，按项编码只首写：写过（含已删除的）或运营已建同码的项就不再碰
/// </remarks>
/// <param name="dicts">字典仓储</param>
/// <param name="items">字典项仓储</param>
/// <param name="options">种子配置</param>
/// <param name="ids">标识生成器</param>
/// <param name="sets">字典选项缓存</param>
public sealed class DemoDictSeeder(IRepository<SysDict, Guid> dicts, IRepository<SysDictItem, Guid> items, SeedOptions options, IIdGenerator<Guid> ids, DictOptionSets sets) : ISeeder
{
    /// <summary>
    /// 演示字典
    /// </summary>
    public static IReadOnlyList<DemoDict> Dicts { get; } =
    [
        new("demo_customer_level", "客户等级", "平铺字典：有缺省项，也有停用的项",
        [
            new("vip", "重要客户", "1"),
            new("normal", "普通客户", "2", IsDefault: true),
            new("potential", "潜在客户", "3"),
            new("blocked", "已拉黑（停用项）", "9", Status: SettingStatus.Disabled),
        ]),
        new("demo_region", "销售区域", "树形字典：大区下挂城市",
        [
            new("east", "华东", "east"),
            new("shanghai", "上海", "shanghai", "east"),
            new("hangzhou", "杭州", "hangzhou", "east"),
            new("north", "华北", "north"),
            new("beijing", "北京", "beijing", "north"),
        ]),
        new("customer_industry", "客户行业", "树形字典：门类下分细类，客户档案与商机按它归类",
        [
            new("manufacturing", "制造业", "C"),
            new("auto", "汽车制造", "C36", "manufacturing"),
            new("electronics", "电子设备", "C39", "manufacturing"),
            new("it", "信息技术", "I"),
            new("software", "软件服务", "I65", "it", IsDefault: true),
            new("internet", "互联网", "I64", "it"),
            new("finance", "金融", "J"),
            new("bank", "银行", "J66", "finance"),
            new("insurance", "保险", "J68", "finance"),
            new("education", "教育", "P"),
            new("retail", "批发零售", "F"),
        ]),
        new("opportunity_stage", "商机阶段", "平铺字典：附加值是赢单概率（%），元数据给看板列的颜色",
        [
            new("lead", "线索", "10", IsDefault: true, Metadata: """{"color":"gray"}"""),
            new("qualified", "需求确认", "30", Metadata: """{"color":"blue"}"""),
            new("proposal", "方案报价", "50", Metadata: """{"color":"cyan"}"""),
            new("negotiation", "商务谈判", "70", Metadata: """{"color":"orange"}"""),
            new("won", "赢单", "100", Metadata: """{"color":"green"}"""),
            new("lost", "输单", "0", Metadata: """{"color":"red"}"""),
        ]),
        new("contract_status", "合同状态", "平铺字典：合同从起草到归档的状态，作废已停用（改用终止）",
        [
            new("draft", "起草", "draft", IsDefault: true),
            new("reviewing", "审批中", "reviewing"),
            new("signed", "已签署", "signed"),
            new("executing", "履行中", "executing"),
            new("completed", "已完成", "completed"),
            new("terminated", "已终止", "terminated"),
            new("voided", "已作废（停用项）", "voided", Status: SettingStatus.Disabled),
        ]),
        new("expense_category", "报销类别", "树形字典：报销单的费用类别，附加值是会计科目",
        [
            new("travel", "差旅费", "6602.01"),
            new("transport", "交通费", "6602.01.01", "travel", IsDefault: true),
            new("hotel", "住宿费", "6602.01.02", "travel"),
            new("meal", "出差餐补", "6602.01.03", "travel"),
            new("entertainment", "业务招待费", "6602.02"),
            new("office", "办公用品", "6602.03"),
            new("training", "培训费", "6602.04"),
            new("communication", "通讯费", "6602.05"),
            new("gift", "礼品费（停用项）", "6602.09", Status: SettingStatus.Disabled),
        ],
        Category: "财务费用"),
        new("payment_method", "付款方式", "平铺字典：报销与采购的付款方式",
        [
            new("bank_transfer", "银行转账", "bank", IsDefault: true),
            new("corporate_card", "公务卡", "card"),
            new("alipay", "支付宝", "alipay"),
            new("cash", "现金（停用项）", "cash", Status: SettingStatus.Disabled),
        ],
        Category: "财务费用"),
        new("leave_type", "请假类型", "平铺字典：请假单的假别，附加值是每年可休天数（0 即按规定）",
        [
            new("annual", "年假", "5", IsDefault: true),
            new("personal", "事假", "0"),
            new("sick", "病假", "0"),
            new("compensatory", "调休", "0"),
            new("marriage", "婚假", "3"),
            new("maternity", "产假", "158"),
            new("paternity", "陪产假", "15"),
            new("bereavement", "丧假", "3"),
            new("home_visit", "探亲假（停用项）", "20", Status: SettingStatus.Disabled),
        ],
        Category: "人事行政"),
        new("purchase_category", "采购类别", "树形字典：采购单的物品类别",
        [
            new("it_asset", "IT 设备", "it"),
            new("laptop", "笔记本电脑", "laptop", "it_asset", IsDefault: true),
            new("monitor", "显示器", "monitor", "it_asset"),
            new("server", "服务器", "server", "it_asset"),
            new("software", "软件许可", "software"),
            new("office_supply", "办公用品", "office"),
            new("furniture", "办公家具", "furniture"),
            new("outsourcing", "外包服务", "service"),
        ],
        Category: "采购供应"),
        new("ticket_priority", "工单优先级", "平铺字典：运维工单的优先级，附加值是响应时限（小时）",
        [
            new("p0", "紧急", "1", Metadata: """{"color":"red"}"""),
            new("p1", "高", "4", Metadata: """{"color":"orange"}"""),
            new("p2", "中", "24", IsDefault: true, Metadata: """{"color":"blue"}"""),
            new("p3", "低", "72", Metadata: """{"color":"gray"}"""),
        ],
        Category: "运维服务"),
        new("project_status", "项目状态", "平铺字典：研发项目的阶段",
        [
            new("planning", "立项中", "planning", IsDefault: true),
            new("in_progress", "进行中", "in_progress"),
            new("paused", "已暂停", "paused"),
            new("accepted", "已验收", "accepted"),
            new("closed", "已关闭", "closed"),
        ],
        Category: "项目研发"),
        new("customer_source", "客户来源（旧）", "停用的字典：已并入线索来源参数，不再给出选项",
        [
            new("website", "官网", "website"),
            new("exhibition", "展会", "exhibition"),
            new("referral", "转介绍", "referral"),
        ],
        Status: SettingStatus.Disabled),
        new("meeting_room", "会议室", "租户自己的字典：附加值是容纳人数",
        [
            new("hq_1f_a", "1F 大会议室", "30", IsDefault: true),
            new("hq_3f_b", "3F 洽谈室 B", "8"),
            new("hq_3f_c", "3F 洽谈室 C", "6"),
            new("hq_5f_board", "5F 董事会议室", "16"),
            new("hq_2f_old", "2F 培训室（装修中）", "40", Status: SettingStatus.Disabled),
        ],
        Category: "人事行政", Owner: DemoRoster.TenantId),
        new("product_line", "产品线", "租户自己的树形字典：产品线下挂产品",
        [
            new("platform", "平台产品", "platform"),
            new("basicapp", "协同办公", "basicapp", "platform", IsDefault: true),
            new("datahub", "数据中台", "datahub", "platform"),
            new("solution", "行业方案", "solution"),
            new("edu_cloud", "教育云", "edu_cloud", "solution"),
            new("retail_pos", "零售收银", "retail_pos", "solution"),
        ],
        Category: "项目研发", Owner: DemoRoster.TenantId),
        new("kpi_grade", "绩效等级（旧）", "租户自己的停用字典：新绩效方案上线后不再使用",
        [
            new("s", "卓越", "S"),
            new("a", "优秀", "A"),
            new("b", "良好", "B", IsDefault: true),
            new("c", "待改进", "C"),
        ],
        Category: "人事行政", Owner: DemoRoster.TenantId, Status: SettingStatus.Disabled),
    ];

    /// <summary>
    /// 外部主体类别的示例项
    /// </summary>
    /// <remarks>
    /// 写进内建字典 <see cref="ExternalAccounts.CategoryDict"/>；项值是登录后的首页，演示没有专属页面，留空用缺省首页
    /// </remarks>
    public static IReadOnlyList<DemoDictItem> ExternalCategories { get; } =
    [
        new("customer", "客户", null),
        new("partner", "合作方", null),
        new("supplier", "供应商", null),
    ];

    /// <inheritdoc />
    public string Name => "settings.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 2;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 演示数据缺省不写，开关打开才往下走
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        var cancellationToken = context.CancellationToken;
        const string platform = TenantIds.Platform;
        // 连已删除的一起取：写过又被删掉的也算写过，不会再长回来
        var codes = Dicts.Select(static d => d.Code).ToList();
        var existing = await dicts.ListAsync(EntityQuery.All<SysDict>().Where(new Specification<SysDict>(d => codes.Contains(d.Code))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false);
        var dictRows = new List<SysDict>();
        var itemRows = new List<SysDictItem>();
        foreach (var (demo, index) in Dicts.Select(static (dict, index) => (dict, index)))
        {
            // 本侧写过（含已删除的）即不再碰；字典不覆盖：平台的同码看全库，租户的同码看平台
            var isPlatform = demo.Owner == platform;
            if (existing.Any(d => d.Code == demo.Code && (d.OwnerTenantId == demo.Owner || (!d.IsDeleted && (isPlatform || d.OwnerTenantId == platform)))))
            {
                continue;
            }

            var dict = new SysDict { Id = ids.NewId(), OwnerTenantId = demo.Owner, Code = demo.Code, Name = demo.Name, Category = demo.Category, Description = demo.Scenario, Status = demo.Status, Order = (index + 1) * 10 };
            dictRows.Add(dict);
            // 上级排在下级前面，建下级时取得到上级的主键
            var rows = new Dictionary<string, SysDictItem>(StringComparer.Ordinal);
            foreach (var (item, itemIndex) in demo.Items.Select(static (item, itemIndex) => (item, itemIndex)))
            {
                rows[item.Code] = new SysDictItem
                {
                    Id = ids.NewId(),
                    OwnerTenantId = demo.Owner,
                    DictId = dict.Id,
                    ParentId = item.Parent is null ? null : rows[item.Parent].Id,
                    Code = item.Code,
                    Name = item.Name,
                    Value = item.Value,
                    Metadata = item.Metadata,
                    IsDefault = item.IsDefault,
                    Status = item.Status,
                    Order = (itemIndex + 1) * 10,
                };
            }

            itemRows.AddRange(rows.Values);
        }

        // 先写字典再写项，最后让这些字典的缓存失效，下拉选项不会还停在「没有这本字典」
        if (dictRows.Count > 0)
        {
            foreach (var outcome in await dicts.AddRangeAsync(dictRows, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }

            foreach (var outcome in await items.AddRangeAsync(itemRows, cancellationToken).ConfigureAwait(false))
            {
                if (outcome.IsFailure)
                {
                    return outcome;
                }
            }

            foreach (var dict in dictRows)
            {
                await sets.InvalidateAsync(dict.OwnerTenantId, dict.Code, cancellationToken).ConfigureAwait(false);
            }
        }

        // 「外部主体类别」是内建字典、不在上面的名册里，单独往里补示例项
        return await SeedExternalCategoriesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 往外部主体类别字典写示例项
    /// </summary>
    /// <remarks>
    /// 字典由内建字典种子先建好；单独跑演示种子、还没有这本字典时跳过
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>哪一项写入失败就返回那个失败</returns>
    private async Task<Result> SeedExternalCategoriesAsync(CancellationToken cancellationToken)
    {
        const string platform = TenantIds.Platform;
        const string code = ExternalAccounts.CategoryDict;
        var found = await dicts.ListAsync(EntityQuery.All<SysDict>().Where(new Specification<SysDict>(d => d.Code == code && d.OwnerTenantId == platform)), cancellationToken).ConfigureAwait(false);
        if (found.Count == 0)
        {
            return Result.Success();
        }

        var dictId = found[0].Id;
        // 已有的编码（含已删除的、运营自己建的）都不再写，只补还没有的
        var existing = await items.ListAsync(EntityQuery.All<SysDictItem>().Where(new Specification<SysDictItem>(i => i.DictId == dictId)) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false);
        var written = existing.Select(static i => i.Code).ToHashSet(StringComparer.Ordinal);
        var rows = ExternalCategories
            .Select(static (item, index) => (item, index))
            .Where(entry => !written.Contains(entry.item.Code))
            .Select(entry => new SysDictItem { Id = ids.NewId(), OwnerTenantId = platform, DictId = dictId, Code = entry.item.Code, Name = entry.item.Name, Value = entry.item.Value, IsDefault = entry.item.IsDefault, Status = entry.item.Status, Order = (entry.index + 1) * 10 })
            .ToList();
        if (rows.Count == 0)
        {
            return Result.Success();
        }

        foreach (var outcome in await items.AddRangeAsync(rows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        // 往已有的字典里加了项，它的缓存要失效
        await sets.InvalidateAsync(platform, code, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
