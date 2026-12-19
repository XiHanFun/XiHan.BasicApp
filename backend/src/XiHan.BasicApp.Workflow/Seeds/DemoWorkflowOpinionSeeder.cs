// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Seeds;

/// <summary>
/// 演示常用意见种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 30 + 1，<c>BasicApp:Seed:EnableDemoData</c> 打开才写。给演示租户里常办审批的成员（四个演示账号与各部门负责人）
/// 各写几条常用意见，审批时一键填入。按人只首写：这个人已有任何常用意见（含删掉的）即跳过
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoWorkflowOpinionSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    /// <summary>
    /// 每个人的常用意见（按排序）
    /// </summary>
    internal static IReadOnlyList<(string UserName, IReadOnlyList<string> Opinions)> Opinions { get; } =
    [
        ("admin", ["同意。", "同意，按公司制度执行。", "预算不足，暂缓。", "请补充明细后重新提交。"]),
        ("manager", ["同意，注意控制成本。", "情况属实，同意。", "请补充相关附件。", "金额偏高，请说明原因。"]),
        ("lead", ["已确认，同意。", "带教安排没问题。", "请先和我沟通后再提交。"]),
        ("hr", ["材料齐全，同意。", "工位、电脑与账号已准备好。", "请补充请假证明。", "假期余额不足，请调整天数。"]),
        ("zhangwei", ["同意，注意工作交接。", "迭代末期，请尽量避开。"]),
        ("liuyang", ["同意。", "请先完成手头的上线任务。"]),
        ("songtao", ["同意，抓紧推进。", "客户招待请附清单。"]),
        ("yangqing", ["同意。", "请按考勤制度补齐手续。"]),
        ("denghui", ["票据齐全，同意报销。", "发票抬头有误，请重开。"]),
    ];

    /// <inheritdoc />
    public string Name => "workflow.demo-opinions";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) + 1;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没打开演示数据就什么也不写，正式环境保持缺省关闭
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 种子跑在平台一侧，常用意见在租户库：以演示租户另起一次调用写入，失败整段回滚
        return await runner.RunAsync(WorkflowDemoSeeder.DemoTenantId, SeedTenantAsync, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 给演示租户里还没有常用意见的成员写几条
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪条写入失败就返回那个失败</returns>
    private static async ValueTask<Result> SeedTenantAsync(InvocationContext context)
    {
        var people = await DemoWorkflowDriver.PeopleAsync(context).ConfigureAwait(false);
        // 名单里不在用的账号略过
        var wanted = Opinions.Where(o => people.ContainsKey(o.UserName)).Select(o => (UserId: people[o.UserName], o.Opinions)).ToList();
        var side = SideRows.SideOf(context);
        var users = wanted.Select(static w => w.UserId).ToList();
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        // 没有排除已删除的行：本人把种子写的意见删光了，重跑也不会再长回来
        var seeded = (await unitOfWork.ConnectionFor(typeof(SysWorkflowOpinion)).Queryable<SysWorkflowOpinion>()
                .Where(o => o.TenantId == side && users.Contains(o.UserId))
                .Select(o => o.UserId)
                .ToListAsync(context.CancellationToken).ConfigureAwait(false))
            .ToHashSet();
        var opinions = context.Services.GetRequiredService<WorkflowOpinions>();
        foreach (var (userId, contents) in wanted.Where(w => !seeded.Contains(w.UserId)))
        {
            // 排序值取 10、20……，照名单里的次序排
            for (var i = 0; i < contents.Count; i++)
            {
                var created = await opinions.CreateAsync(side, userId, contents[i], (i + 1) * 10, context.CancellationToken).ConfigureAwait(false);
                if (created.IsFailure)
                {
                    return created.ToResult();
                }
            }
        }

        return Result.Success();
    }
}
