// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Settings.Domain.Entities;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Settings.Seeds;

/// <summary>
/// 演示发号：发起的一侧、距今的小时数与个数
/// </summary>
/// <param name="Requester">发起调用的一侧</param>
/// <param name="HoursAgo">发号距今的小时数</param>
/// <param name="Count">个数</param>
/// <param name="BusinessId">业务单据主键；为空即生成一个</param>
public sealed record DemoAllocation(string Requester, double HoursAgo, int Count = 1, string? BusinessId = null);

/// <summary>
/// 演示编号规则
/// </summary>
/// <param name="Owner">所属一侧：平台或租户 ID</param>
/// <param name="Code">规则编码</param>
/// <param name="Name">名称</param>
/// <param name="Prefix">前缀</param>
/// <param name="Separator">分隔符</param>
/// <param name="DateFormat">日期段格式</param>
/// <param name="SerialLength">流水位数</param>
/// <param name="ResetCycle">重置周期</param>
/// <param name="TimeZoneId">时区</param>
/// <param name="Mode">发号方式</param>
/// <param name="AllowTenantUse">平台规则是否供租户使用</param>
/// <param name="Status">状态</param>
/// <param name="Description">说明</param>
/// <param name="BusinessType">发号记录的业务类型</param>
/// <param name="Allocations">发号记录</param>
public sealed record DemoNumberingRule(
    string Owner,
    string Code,
    string Name,
    string? Prefix,
    string Separator,
    NumberingDateFormat DateFormat,
    int SerialLength,
    NumberingResetCycle ResetCycle,
    string TimeZoneId,
    NumberingAllocationMode Mode,
    bool AllowTenantUse,
    SettingStatus Status,
    string Description,
    string BusinessType,
    IReadOnlyList<DemoAllocation> Allocations);

/// <summary>
/// 演示编号规则与发号记录种子
/// </summary>
/// <remarks>
/// 号段 900 + 4，<c>BasicApp:Seed:EnableDemoData</c> 打开才写
/// 平台规则：租户签约合同（业务单据是各演示租户）、供租户共用的发票与工单（号段模式）、一条停用且没发过号的旧规则；
/// 主演示租户的规则：报销、采购、合同、请假、客户编号（号段模式、批量导入）、停用但发过号的访客登记、还没发过号的项目编号；<c>sample-tech</c> 有一条销售订单
/// 前缀、分隔符、日期格式、位数与日、月、年、永不四种重置周期各有组合；发号记录按规则的格式与周期推算，规则的当前周期与流水停在最后一次发号上，之后真实发号照常接着发
/// 按（侧、规则编码）只首写：写过（含已删除的）就不再碰，连同它的发号记录
/// </remarks>
/// <param name="rules">规则仓储</param>
/// <param name="allocations">发号记录仓储</param>
/// <param name="options">种子配置</param>
/// <param name="clock">时钟</param>
/// <param name="ids">标识生成器</param>
public sealed class DemoNumberingSeeder(
    IRepository<SysNumberingRule, Guid> rules,
    IRepository<SysNumberingAllocation, Guid> allocations,
    SeedOptions options,
    TimeProvider clock,
    IIdGenerator<Guid> ids) : ISeeder
{
    private const string Platform = TenantIds.Platform;

    private const string Demo = DemoRoster.TenantId;

    private const string SampleTech = "sample-tech";

    private const string Shanghai = "Asia/Shanghai";

    /// <summary>
    /// 演示编号规则
    /// </summary>
    public static IReadOnlyList<DemoNumberingRule> Rules { get; } =
    [
        new(Platform, "tenant-contract", "租户签约合同", "XH", "-", NumberingDateFormat.YyyyMM, 4, NumberingResetCycle.Monthly, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Active,
            "平台与租户签约的合同编号，业务单据是租户 ID", "tenancy.tenant",
            [new(Platform, 52 * 24, BusinessId: Demo), new(Platform, 45 * 24, BusinessId: SampleTech), new(Platform, 38 * 24, BusinessId: "retail"), new(Platform, 31 * 24, BusinessId: "edu"), new(Platform, 10 * 24, BusinessId: "startup")]),
        new(Platform, "invoice", "发票申请", "FP", string.Empty, NumberingDateFormat.YyMMdd, 4, NumberingResetCycle.Daily, Shanghai, NumberingAllocationMode.Strict, true, SettingStatus.Active,
            "开票申请单号，租户共用平台这一条流水", "finance.invoice",
            [new(Demo, 20 * 24 + 3), new(SampleTech, 20 * 24 + 1), new(Demo, 13 * 24 + 6), new(Demo, 6 * 24 + 2), new(SampleTech, 6 * 24 + 1), new(Demo, 6 * 24), new(SampleTech, 30), new(Demo, 3)]),
        new(Platform, "ticket", "运维工单", "TK", "-", NumberingDateFormat.YyyyMMdd, 4, NumberingResetCycle.Daily, Shanghai, NumberingAllocationMode.Segment, true, SettingStatus.Active,
            "运维工单号，号段模式：一次取一段放在内存里发，重启后没发出的号跳过", "maintenance.ticket",
            [new(Platform, 9 * 24 + 5), new(Demo, 9 * 24 + 4), new(Demo, 9 * 24 + 2), new(Platform, 4 * 24 + 7), new(Demo, 4 * 24 + 3), new(Demo, 26), new(Platform, 25), new(Demo, 5), new(Demo, 2), new(Platform, 1)]),
        new(Platform, "legacy-order", "订单号（旧）", "ORD", string.Empty, NumberingDateFormat.None, 8, NumberingResetCycle.Never, "UTC", NumberingAllocationMode.Strict, false, SettingStatus.Disabled,
            "旧订单系统的编号，系统迁移后停用，没发过号", "order", []),
        new(Demo, "expense", "报销单", "BX", "-", NumberingDateFormat.YyyyMMdd, 3, NumberingResetCycle.Daily, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Active,
            "费用报销单号，每天从 001 起", "workflow.expense",
            [new(Demo, 27 * 24 + 6), new(Demo, 27 * 24 + 4), new(Demo, 24 * 24 + 5), new(Demo, 21 * 24 + 7), new(Demo, 20 * 24 + 3), new(Demo, 17 * 24 + 6), new(Demo, 17 * 24 + 5), new(Demo, 17 * 24 + 2), new(Demo, 13 * 24 + 4), new(Demo, 10 * 24 + 6), new(Demo, 7 * 24 + 3), new(Demo, 6 * 24 + 5), new(Demo, 3 * 24 + 4), new(Demo, 2 * 24 + 6), new(Demo, 26), new(Demo, 4)]),
        new(Demo, "purchase", "采购单", "CG", "-", NumberingDateFormat.YyyyMM, 4, NumberingResetCycle.Monthly, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Active,
            "采购申请单号，每月从 0001 起", "workflow.purchase",
            [new(Demo, 40 * 24 + 5), new(Demo, 33 * 24 + 2), new(Demo, 25 * 24 + 6), new(Demo, 18 * 24 + 3), new(Demo, 12 * 24 + 4), new(Demo, 8 * 24 + 7), new(Demo, 5 * 24 + 5), new(Demo, 30)]),
        new(Demo, "contract", "销售合同", "HT", "-", NumberingDateFormat.Yyyy, 5, NumberingResetCycle.Yearly, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Active,
            "销售合同编号，每年从 00001 起", "crm.contract",
            [new(Demo, 58 * 24 + 4), new(Demo, 50 * 24 + 6), new(Demo, 44 * 24 + 2), new(Demo, 37 * 24 + 5), new(Demo, 29 * 24 + 3), new(Demo, 22 * 24 + 6), new(Demo, 15 * 24 + 4), new(Demo, 9 * 24 + 5), new(Demo, 4 * 24 + 3), new(Demo, 28)]),
        new(Demo, "leave", "请假单", "QJ", string.Empty, NumberingDateFormat.YyMMdd, 3, NumberingResetCycle.Daily, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Active,
            "请假单号，每天从 001 起，不带分隔符", "workflow.leave",
            [new(Demo, 26 * 24 + 7), new(Demo, 23 * 24 + 2), new(Demo, 19 * 24 + 6), new(Demo, 19 * 24 + 5), new(Demo, 16 * 24 + 4), new(Demo, 12 * 24 + 6), new(Demo, 9 * 24 + 3), new(Demo, 8 * 24 + 6), new(Demo, 5 * 24 + 2), new(Demo, 2 * 24 + 5), new(Demo, 27), new(Demo, 6)]),
        new(Demo, "customer", "客户编号", "KH", string.Empty, NumberingDateFormat.None, 6, NumberingResetCycle.Never, "UTC", NumberingAllocationMode.Segment, false, SettingStatus.Active,
            "客户档案编号，永不重置；号段模式，批量导入一次取一批", "crm.customer",
            [new(Demo, 59 * 24, 50), new(Demo, 45 * 24, 30), new(Demo, 21 * 24 + 3), new(Demo, 14 * 24 + 5), new(Demo, 11 * 24 + 2), new(Demo, 6 * 24 + 4), new(Demo, 3 * 24 + 6), new(Demo, 20)]),
        new(Demo, "visitor", "访客登记", "FK", "-", NumberingDateFormat.MMdd, 4, NumberingResetCycle.Never, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Disabled,
            "前台访客登记号；改用门禁系统登记后停用，发过的号保留", "admin.visitor",
            [new(Demo, 35 * 24 + 6), new(Demo, 33 * 24 + 3), new(Demo, 30 * 24 + 5), new(Demo, 27 * 24 + 2), new(Demo, 24 * 24 + 4)]),
        new(Demo, "project", "项目编号", "PRJ", "-", NumberingDateFormat.Yyyy, 3, NumberingResetCycle.Yearly, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Active,
            "研发项目编号，刚建好还没发过号", "project", []),
        new(SampleTech, "order", "销售订单", "SO", string.Empty, NumberingDateFormat.YyyyMMdd, 4, NumberingResetCycle.Daily, Shanghai, NumberingAllocationMode.Strict, false, SettingStatus.Active,
            "示例科技的销售订单号", "sales.order",
            [new(SampleTech, 12 * 24 + 5), new(SampleTech, 12 * 24 + 3), new(SampleTech, 7 * 24 + 4), new(SampleTech, 3 * 24 + 2), new(SampleTech, 5)]),
    ];

    /// <inheritdoc />
    public string Name => "settings.demo-numbering";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + 4;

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
        // 按（侧、编码）认写过没有，已删除的也算：写过的规则不再碰，也不补它的发号记录
        var codes = Rules.Select(static r => r.Code).ToList();
        var existing = await rules.ListAsync(EntityQuery.All<SysNumberingRule>().Where(new Specification<SysNumberingRule>(r => codes.Contains(r.Code))) with { IncludeDeleted = true }, cancellationToken).ConfigureAwait(false);
        var written = existing.Select(static r => (r.OwnerTenantId, r.Code)).ToHashSet();
        var now = clock.GetUtcNow();
        var ruleRows = new List<SysNumberingRule>();
        var allocationRows = new List<SysNumberingAllocation>();
        foreach (var (seed, index) in Rules.Select(static (rule, index) => (rule, index)).Where(entry => !written.Contains((entry.rule.Owner, entry.rule.Code))))
        {
            // 日期格式分不开重置周期就会出同号，名册写错在这里就失败
            var validated = NumberingFormatter.Validate(seed.DateFormat, seed.ResetCycle, seed.TimeZoneId);
            if (validated.IsFailure)
            {
                return validated;
            }

            var rule = new SysNumberingRule
            {
                Id = ids.NewId(),
                OwnerTenantId = seed.Owner,
                Code = seed.Code,
                Name = seed.Name,
                Prefix = seed.Prefix,
                Separator = seed.Separator,
                DateFormat = seed.DateFormat,
                SerialLength = seed.SerialLength,
                ResetCycle = seed.ResetCycle,
                TimeZoneId = seed.TimeZoneId,
                AllocationMode = seed.Mode,
                SegmentSize = seed.Mode == NumberingAllocationMode.Segment ? 50 : SysNumberingRule.DefaultSegmentSize,
                AllowTenantUse = SettingsScope.IsPlatform(seed.Owner) && seed.AllowTenantUse,
                Status = seed.Status,
                Order = (index + 1) * 10,
                Description = seed.Description,
            };
            // 发号记录由规则推算出来，规则的周期与流水也一并推进
            ruleRows.Add(rule);
            allocationRows.AddRange(Allocate(rule, seed, now));
        }

        if (ruleRows.Count == 0)
        {
            return Result.Success();
        }

        // 先写规则，再写引用它的发号记录
        foreach (var outcome in await rules.AddRangeAsync(ruleRows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        foreach (var outcome in await allocations.AddRangeAsync(allocationRows, cancellationToken).ConfigureAwait(false))
        {
            if (outcome.IsFailure)
            {
                return outcome;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 按规则的格式与周期推算发号记录，并把规则的周期与流水推到最后一次发号
    /// </summary>
    /// <remarks>
    /// 号段模式照单进程推算：这一段不够发即另取一段，剩下的号跳过；规则的当前值是已取走的段尾
    /// </remarks>
    /// <param name="rule">规则，当前周期、流水与是否发过号会被改写</param>
    /// <param name="seed">名册里的规则，取它安排的发号</param>
    /// <param name="now">种子运行的时刻，每次发号由它往前推</param>
    /// <returns>推算出的发号记录，没有安排发号或时区认不出即空列表</returns>
    private List<SysNumberingAllocation> Allocate(SysNumberingRule rule, DemoNumberingRule seed, DateTimeOffset now)
    {
        var rows = new List<SysNumberingAllocation>();
        if (seed.Allocations.Count == 0 || !NumberingFormatter.TryResolveTimeZone(rule.TimeZoneId, out var zone))
        {
            return rows;
        }

        // serial 是本周期最后发出的流水，segmentEnd 是已取走的号段末尾（只有号段模式用）
        var serial = 0L;
        var segmentEnd = 0L;
        // 从最早的一次起逐次往后推
        foreach (var entry in seed.Allocations.OrderByDescending(static a => a.HoursAgo))
        {
            var at = now.AddHours(-entry.HoursAgo);
            var local = NumberingFormatter.ToRuleTime(at, zone);
            var ordinal = NumberingFormatter.PeriodOrdinal(local, rule.ResetCycle);
            // 进了新周期：流水与号段归零，规则的当前周期跟着前进
            if (ordinal > rule.CurrentPeriodOrdinal)
            {
                serial = 0;
                segmentEnd = 0;
                rule.CurrentPeriod = NumberingFormatter.PeriodKey(local, rule.ResetCycle);
                rule.CurrentPeriodOrdinal = ordinal;
            }

            // 这一段不够发：跳过剩下的号，从段尾另取一段，要得比段还多就按要的数量取
            if (rule.AllocationMode == NumberingAllocationMode.Segment && serial + entry.Count > segmentEnd)
            {
                serial = segmentEnd;
                segmentEnd += Math.Max(rule.SegmentSize, entry.Count);
            }

            var start = serial + 1;
            serial += entry.Count;
            var businessId = entry.BusinessId ?? ids.NewId().ToString();
            var request = new NumberRequest(rule.Code, $"{seed.BusinessType}:{businessId}", entry.Count, NumberingScope.Auto, seed.BusinessType, businessId);
            rows.Add(new SysNumberingAllocation
            {
                Id = ids.NewId(),
                OwnerTenantId = rule.OwnerTenantId,
                RuleId = rule.Id,
                RuleCode = rule.Code,
                RequestTenantId = entry.Requester,
                IdempotencyKey = request.IdempotencyKey,
                Fingerprint = NumberGenerator.FingerprintOf(rule, request),
                Count = entry.Count,
                StartValue = start,
                EndValue = serial,
                PeriodKey = rule.CurrentPeriod,
                PrefixSnapshot = rule.Prefix,
                SeparatorSnapshot = rule.Separator,
                DateTextSnapshot = NumberingFormatter.DateText(local, rule.DateFormat),
                SerialLengthSnapshot = rule.SerialLength,
                GeneratedAt = at,
                BusinessType = seed.BusinessType,
                BusinessId = businessId,
            });
        }

        // 停在最后一次发号上，之后真实发号从这里接着走
        rule.CurrentValue = rule.AllocationMode == NumberingAllocationMode.Segment ? segmentEnd : serial;
        rule.HasAllocated = true;
        return rows;
    }
}
