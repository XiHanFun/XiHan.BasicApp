// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Seeds;

/// <summary>
/// 演示流程实例种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 30 + 4，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在演示流程、常用意见与审批代理之后。在演示租户里以名册成员
/// 经引擎发起并办理五个演示流程的实例：运行中、已通过、已驳回、已撤回、已终止各状态都有，办理覆盖同意、驳回、转办、加签、退回发起人、重新提交、
/// 催办、撤销、改派、跳转与代理转交；待办留给 admin、manager、lead、hr 各几条（演示环境只读，访客能看到待办、已办、我发起的与抄送我的）。采购
/// 走到总经理审批的那条 120 秒后按超时关闭，入职导师确认过的那条 60 秒后逐件起采购子流程。发起与办理散在最近二十五天里，
/// 最新的几步在几小时前，审批效率页的用时由此得来。每个实例带固定的业务键，
/// 已有这个业务键的顶层实例即不再写；名册里在用的成员不全时什么也不写。全部实例在演示租户里一次调用（一个事务）写入：
/// SQLite 上逐个提交会与提交后处理待办通知的后台分发争写锁，慢两三倍
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoWorkflowInstanceSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    /// <inheritdoc />
    public string Name => "workflow.demo-instances";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) + 4;

    /// <summary>
    /// 演示实例
    /// </summary>
    internal static IReadOnlyList<DemoWorkflowScenario> Scenarios { get; } =
    [
        .. Expenses(),
        .. Leaves(),
        .. LeaveForms(),
        .. Procurements(),
        .. Onboardings(),
    ];

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没打开演示数据就什么也不写，正式环境保持缺省关闭
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 种子跑在平台一侧，流程数据在租户分区：以演示租户另起一次调用写入，失败整段回滚
        return await runner.RunAsync(WorkflowDemoSeeder.DemoTenantId, SeedTenantAsync, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 在演示租户里发起并办理还没写过的演示实例
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪个实例失败就返回那个失败，后面的不再写</returns>
    private static async ValueTask<Result> SeedTenantAsync(InvocationContext context)
    {
        var people = await DemoWorkflowDriver.PeopleAsync(context).ConfigureAwait(false);
        // 每一步都点名由谁办理，名册里缺了人就走不下去，干脆一条也不写
        if (!DemoWorkflowDriver.HasRoster(people))
        {
            return Result.Success();
        }

        var found = await DemoWorkflowDriver.ExistingAsync(context, Scenarios).ConfigureAwait(false);
        if (!found.TryGetValue(out var existing))
        {
            return found.ToResult();
        }

        // 按业务键只首写：已有同一业务键的顶层实例就跳过，重跑种子不会重复发起
        foreach (var scenario in Scenarios.Where(s => !existing.Contains(s.CorrelationId)))
        {
            var ran = await DemoWorkflowDriver.RunAsync(context, people, scenario).ConfigureAwait(false);
            if (ran.IsFailure)
            {
                return ran;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 费用报销：直属上级审批，超过 10000 再由总经理审批
    /// </summary>
    /// <returns>费用报销的演示实例</returns>
    private static IEnumerable<DemoWorkflowScenario> Expenses()
    {
        // 发起一张报销单：金额与事由作流程变量，金额决定要不要总经理审批
        static Task StartAsync(DemoWorkflowDriver d, string starter, decimal amount, string reason)
            => d.StartAsync("demo-expense", null, starter, $"费用报销：{reason}", new JsonObject { ["amount"] = amount, ["reason"] = reason });

        // 数组是发起与之后每一步各在写入前多少小时，每条实例都是这个写法
        // 已通过：金额没超过 10000，上级同意就结束
        yield return new("BX-0001", [220, 217.5], static async d =>
        {
            await StartAsync(d, "lead", 3200, "客户拜访差旅").ConfigureAwait(false);
            await d.ApproveAsync("manager", "情况属实，同意。").ConfigureAwait(false);
        });
        // 运行中：上级同意，金额超过 10000，等总经理 admin 审批
        yield return new("BX-0002", [52, 47], static async d =>
        {
            await StartAsync(d, "lead", 15800, "年度技术大会门票与差旅").ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意，注意控制成本。").ConfigureAwait(false);
        });
        // 运行中：上级张伟休假，管理员把待办改派给 manager
        yield return new("BX-0003", [30, 26], static async d =>
        {
            await StartAsync(d, "lina", 2400, "设计素材库年费").ConfigureAwait(false);
            await d.ReassignAsync("zhangwei", "manager", "张伟休假中，改由王建国审批。").ConfigureAwait(false);
        });
        // 已驳回：上级同意之后被总经理驳回
        yield return new("BX-0004", [410, 406, 384], static async d =>
        {
            await StartAsync(d, "sunhao", 12600, "压测服务器配件").ConfigureAwait(false);
            await d.ApproveAsync("liuyang", "压测环境确实需要扩容，同意。").ConfigureAwait(false);
            await d.RejectAsync("admin", "超出本季度预算，请拆分到下季度申请。").ConfigureAwait(false);
        });
        // 运行中：上级一直没办，发起人催办了一次
        yield return new("BX-0005", [29, 5], static async d =>
        {
            await StartAsync(d, "tangmin", 5600, "客户答谢宴").ConfigureAwait(false);
            await d.UrgeAsync("tangmin", "财务月底结账，麻烦尽快审批。").ConfigureAwait(false);
        });
        // 邓辉出差中、审批代理生效：这条待办发出后转给肖燕
        yield return new("BX-0006", [6], static d => StartAsync(d, "pengfei", 1350, "办公用品采购"));
        // 运行中：退回发起人，等补材料后重新提交
        yield return new("BX-0007", [77, 72.5], static async d =>
        {
            await StartAsync(d, "zhengkai", 4200, "竞品调研差旅").ConfigureAwait(false);
            await d.ReturnToStarterAsync("huangli", "缺少酒店发票，请补充后重新提交。").ConfigureAwait(false);
        });
        // 已通过：退回后改了金额重新提交，上级再办一次才同意
        yield return new("BX-0008", [340, 335, 316, 312], static async d =>
        {
            await StartAsync(d, "luoqian", 3800, "华东展会物料").ConfigureAwait(false);
            await d.ReturnToStarterAsync("hejun", "物料明细与报价单对不上，请核对。").ConfigureAwait(false);
            await d.ResubmitAsync("luoqian", "已按报价单更正金额。", new JsonObject { ["amount"] = 3500 }).ConfigureAwait(false);
            await d.ApproveAsync("hejun", "已核对，同意。").ConfigureAwait(false);
        });
        // 已撤回：上级办理之前发起人自己撤回
        yield return new("BX-0009", [150, 147], static async d =>
        {
            await StartAsync(d, "xuming", 680, "测试设备转接头").ConfigureAwait(false);
            await d.WithdrawAsync("已改走部门备用金，撤回申请。").ConfigureAwait(false);
        });
        // 运行中：上级 manager 把待办转办给 lead
        yield return new("BX-0010", [33, 28], static async d =>
        {
            await StartAsync(d, "zhangwei", 2800, "前端组团建").ConfigureAwait(false);
            await d.TransferAsync("manager", "lead", "我这周出差，请李明轩代为审核。").ConfigureAwait(false);
        });
        // 运行中：上级还没办，管理员直接跳转到总经理审批
        yield return new("BX-0011", [55, 31], static async d =>
        {
            await StartAsync(d, "chenjing", 26000, "自动化测试平台年费").ConfigureAwait(false);
            await d.JumpAsync("admin", "gm-approve", "年度合同已在总经理办公会通过，直接进入总经理审批。").ConfigureAwait(false);
        });
        // 运行中：刚发起，等上级 admin 审批
        yield return new("BX-0012", [4], static d => StartAsync(d, "manager", 9800, "研发中心季度团建"));
        // 已通过：金额没超过 10000，上级同意就结束
        yield return new("BX-0013", [290, 288.7], static async d =>
        {
            await StartAsync(d, "hr", 1600, "校园招聘差旅").ConfigureAwait(false);
            await d.ApproveAsync("yangqing", "同意。").ConfigureAwait(false);
        });
        // 已通过：超过 10000 要办两步，上级与总经理都是 admin，所以同意两次
        yield return new("BX-0014", [530, 528, 505], static async d =>
        {
            await StartAsync(d, "jiangbo", 32000, "机房 UPS 电池更换").ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。").ConfigureAwait(false);
            await d.ApproveAsync("admin", "设备到了年限，同意更换。").ConfigureAwait(false);
        });
    }

    /// <summary>
    /// 请假：两级上级依次审批并抄送人事专员，超过 3 天再由人力资源部审批
    /// </summary>
    /// <returns>请假的演示实例</returns>
    private static IEnumerable<DemoWorkflowScenario> Leaves()
    {
        // 发起一份请假：天数决定两级上级之后要不要人力资源部审批
        static Task StartAsync(DemoWorkflowDriver d, string starter, decimal days, string reason)
            => d.StartAsync("demo-leave", null, starter, $"请假 {days} 天：{reason}", new JsonObject { ["days"] = days, ["reason"] = reason });

        // 已通过：两级上级都同意，没超过 3 天
        yield return new("QJ-0001", [460, 458, 434], static async d =>
        {
            await StartAsync(d, "lead", 2, "家中有事").ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意，注意工作交接。").ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。").ConfigureAwait(false);
        });
        // 运行中：两级上级都同意，超过 3 天，等人力资源部审批
        yield return new("QJ-0002", [79, 75, 51], static async d =>
        {
            await StartAsync(d, "wangfang", 5, "婚假").ConfigureAwait(false);
            await d.ApproveAsync("zhangwei", "恭喜！工作已安排好交接。").ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意。").ConfigureAwait(false);
        });
        // 运行中：第一级上级同意，轮到第二级 manager
        yield return new("QJ-0003", [8, 5], static async d =>
        {
            await StartAsync(d, "sunhao", 1, "医院复查").ConfigureAwait(false);
            await d.ApproveAsync("liuyang", "同意，好好休息。").ConfigureAwait(false);
        });
        // 运行中：第一级上级同意，轮到第二级 admin
        yield return new("QJ-0004", [32, 27], static async d =>
        {
            await StartAsync(d, "tangmin", 7, "年假出游").ConfigureAwait(false);
            await d.ApproveAsync("songtao", "季度目标已完成，同意。").ConfigureAwait(false);
        });
        // 已通过：超过 3 天；杨青既是直属上级又在人力资源部，前后各办一次
        yield return new("QJ-0005", [390, 386, 365, 362], static async d =>
        {
            await StartAsync(d, "hr", 4, "调休陪家人").ConfigureAwait(false);
            await d.ApproveAsync("yangqing", "同意。").ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。").ConfigureAwait(false);
            await d.ApproveAsync("yangqing", "假期余额充足，同意。").ConfigureAwait(false);
        });
        // 已终止：第一级上级同意之后，管理员终止了流程
        yield return new("QJ-0006", [200, 197, 174], static async d =>
        {
            await StartAsync(d, "zhaolei", 10, "毕业答辩").ConfigureAwait(false);
            await d.ApproveAsync("zhangwei", "同意，答辩顺利。").ConfigureAwait(false);
            await d.TerminateAsync("实习生长假改走学校的离校申请，本流程终止。").ConfigureAwait(false);
        });
    }

    /// <summary>
    /// 请假申请：在发起中心填表发起，直属上级审批时填主管意见
    /// </summary>
    /// <returns>填表发起的请假演示实例</returns>
    private static IEnumerable<DemoWorkflowScenario> LeaveForms()
    {
        // 填请假申请单发起：工作交接人不是必填，没有就不带这一项
        static Task LaunchAsync(DemoWorkflowDriver d, string starter, string leaveType, string startDate, decimal days, string reason, string? handover)
        {
            var data = new JsonObject { ["leaveType"] = leaveType, ["startDate"] = startDate, ["days"] = days, ["reason"] = reason };
            if (handover is not null)
            {
                data["handover"] = handover;
            }

            return d.LaunchAsync("demo-leave-form", starter, $"请假申请：{reason}", data);
        }

        // 直属上级审批时写进表单的主管意见
        static JsonObject Opinion(string text) => new() { ["managerOpinion"] = text };

        // 已通过：上级同意并填了主管意见，没超过 3 天
        yield return new("QJD-0001", [101, 98], static async d =>
        {
            await LaunchAsync(d, "lina", "annual", "2026-12-28", 2, "年底回老家探亲", "设计稿由王芳跟进").ConfigureAwait(false);
            await d.ApproveAsync("zhangwei", "同意。", Opinion("同意，交接安排清楚。")).ConfigureAwait(false);
        });
        // 运行中：上级同意，超过 3 天，等人事部审批
        yield return new("QJD-0002", [34, 30], static async d =>
        {
            await LaunchAsync(d, "lead", "personal", "2027-01-04", 5, "回老家办理房产过户手续", "代码评审交给张伟").ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意。", Opinion("同意，期间由张伟代管代码评审。")).ConfigureAwait(false);
        });
        // 已驳回：上级驳回时同样填了主管意见
        yield return new("QJD-0003", [28, 25.5], static async d =>
        {
            await LaunchAsync(d, "zhaolei", "sick", "2026-12-16", 0.5m, "上午去医院复诊", null).ConfigureAwait(false);
            await d.RejectAsync("zhangwei", "上午有迭代评审，请改到下午。", Opinion("请调整到下午再申请。")).ConfigureAwait(false);
        });
        // 运行中：刚填表发起，等上级 admin 审批
        yield return new("QJD-0004", [7], static d => LaunchAsync(d, "manager", "annual", "2026-12-30", 2, "跨年假期带家人出游", "研发中心日常事务由李明轩代管"));
    }

    /// <summary>
    /// 采购：指定人员会签与总部负责人审核并行，汇合后总经理审批（120 秒没办即超时关闭）
    /// </summary>
    /// <returns>采购的演示实例</returns>
    private static IEnumerable<DemoWorkflowScenario> Procurements()
    {
        // 发起一份采购申请：物品与金额作流程变量
        static Task StartAsync(DemoWorkflowDriver d, string starter, string itemName, decimal amount)
            => d.StartAsync("demo-procurement", null, starter, $"采购申请：{itemName}", new JsonObject { ["itemName"] = itemName, ["amount"] = amount });

        // 已通过：会签时 manager 加签了 lead，三人与总部负责人都同意后到总经理审批
        // 总经理审批限时 120 秒，最后一步与上一步只隔 72 秒，赶在超时之前
        yield return new("CG-0001", [600, 597, 595, 577, 574, 573, 572.98], static async d =>
        {
            await StartAsync(d, "zhangwei", "前端组 4K 显示器", 12000).ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。", node: "countersign").ConfigureAwait(false);
            await d.AddAssigneesAsync("manager", ["lead"], "请李明轩确认显示器型号。").ConfigureAwait(false);
            await d.ApproveAsync("lead", "型号已确认，同意。").ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意。").ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。", node: "hq-review").ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意采购。", node: "gm-approve").ConfigureAwait(false);
        });
        // 运行中：总部负责人审核已通过，会签还差 manager，没有汇合
        yield return new("CG-0002", [35, 33, 29], static async d =>
        {
            await StartAsync(d, "lead", "后端组开发工作站", 8600).ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。", node: "countersign").ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。", node: "hq-review").ConfigureAwait(false);
        });
        // 已驳回：会签里一人驳回，整条申请就结束
        yield return new("CG-0003", [250, 243], static async d =>
        {
            await StartAsync(d, "chenjing", "测试用真机", 15000).ConfigureAwait(false);
            await d.RejectAsync("manager", "已有共享真机池，不必新购。").ConfigureAwait(false);
        });
        // 运行中：manager 同意后又撤销，会签重新等他办理
        yield return new("CG-0004", [31, 27, 26], static async d =>
        {
            await StartAsync(d, "liuyang", "云服务器三年续费", 30000).ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意。").ConfigureAwait(false);
            await d.RevokeAsync("manager", "报价还没比完，先撤回我的同意。").ConfigureAwait(false);
        });
        // 会签与审核都通过，停在总经理审批：最后一步就在写入时，120 秒后按超时关闭
        yield return new("CG-0005", [50, 47, 28, 0], static async d =>
        {
            await StartAsync(d, "songtao", "展会展位搭建", 22000).ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。", node: "countersign").ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意。").ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。", node: "hq-review").ConfigureAwait(false);
        });
        // 已终止：还没人办理，管理员就终止了流程
        yield return new("CG-0006", [130, 106], static async d =>
        {
            await StartAsync(d, "maxiaoyu", "市场部笔记本电脑", 9000).ConfigureAwait(false);
            await d.TerminateAsync("预算冻结，暂停采购。").ConfigureAwait(false);
        });
    }

    /// <summary>
    /// 入职办理：人事准备、导师确认，等 60 秒后起采购与报销子流程
    /// </summary>
    /// <returns>入职办理的演示实例</returns>
    private static IEnumerable<DemoWorkflowScenario> Onboardings()
    {
        // 发起一份入职办理：差旅费留给最后的报销子流程当报销金额
        static Task StartAsync(DemoWorkflowDriver d, string starter, string employeeName, decimal travelAmount)
            => d.StartAsync("demo-onboarding", null, starter, $"入职办理：{employeeName}", new JsonObject { ["employeeName"] = employeeName, ["travelAmount"] = travelAmount });

        // 运行中：刚发起，等人事准备
        yield return new("RZ-0001", [9], static d => StartAsync(d, "manager", "周晓雨（前端工程师）", 800));
        // 运行中：人事准备好了，等导师 lead 确认
        yield return new("RZ-0002", [57, 51], static async d =>
        {
            await StartAsync(d, "lead", "钱多多（后端工程师）", 600).ConfigureAwait(false);
            await d.ApproveAsync("hr", "工位、电脑与账号已准备好。").ConfigureAwait(false);
        });
        // 运行中：人事准备由任一人事专员办即可，这条是杨青办的，同样等导师确认
        yield return new("RZ-0003", [80, 74], static async d =>
        {
            await StartAsync(d, "admin", "孙小美（产品经理）", 1500).ConfigureAwait(false);
            await d.ApproveAsync("yangqing", "入职材料已审核。").ConfigureAwait(false);
        });
        // 导师确认（就在写入时）后等 60 秒，再逐件起采购子流程、最后起差旅报销子流程
        yield return new("RZ-0004", [49, 45, 0], static async d =>
        {
            await StartAsync(d, "huangli", "赵一鸣（产品专员）", 1200).ConfigureAwait(false);
            await d.ApproveAsync("hr", "工位与账号已准备好。").ConfigureAwait(false);
            await d.ApproveAsync("lead", "已安排带教计划。").ConfigureAwait(false);
        });
    }
}
