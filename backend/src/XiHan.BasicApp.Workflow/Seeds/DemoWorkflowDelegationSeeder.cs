// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Workflow.Seeds;

/// <summary>
/// 演示审批代理种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 30 + 2，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在演示实例之前（生效中的代理在实例的待办发出时转交）。时间按写入时刻往前后推：
/// 邓辉出差、代理给肖燕正在生效；admin、manager、hr 与宋涛各有已过期或未开始的代理。四个演示账号都不放生效中的代理，免得他们的待办
/// 被转走。没开始与生效中的经代理规则写入（不能交给自己、同一人时段不重叠），已过期的规则不收，直接写行。按委托人只首写：
/// 这个人已有任何代理设置（含删掉的）即跳过
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoWorkflowDelegationSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    /// <summary>
    /// 代理设置：委托人、受托人、相对写入时刻的起止天数与备注
    /// </summary>
    internal static IReadOnlyList<(string UserName, string DelegateUserName, int StartsInDays, int EndsInDays, string Remark)> Delegations { get; } =
    [
        ("denghui", "xiaoyan", -2, 5, "出差期间财务审批由肖燕代理。"),
        ("songtao", "tangmin", -30, -23, "年假期间销售部审批由唐敏代理。"),
        ("admin", "manager", -60, -53, "出国考察期间审批由王建国代理。"),
        ("admin", "manager", 20, 27, "春节前后审批由王建国代理。"),
        ("manager", "lead", -15, -10, "参加培训期间研发审批由李明轩代理。"),
        ("hr", "caixin", 7, 10, "外出参加招聘会期间由蔡欣代理。"),
    ];

    /// <inheritdoc />
    public string Name => "workflow.demo-delegations";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) + 2;

    /// <inheritdoc />
    public async ValueTask<Result> SeedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 没打开演示数据就什么也不写，正式环境保持缺省关闭
        if (!options.EnableDemoData)
        {
            return Result.Success();
        }

        // 种子跑在平台一侧，代理设置在租户分区：以演示租户另起一次调用写入，失败整段回滚
        return await runner.RunAsync(WorkflowDemoSeeder.DemoTenantId, SeedTenantAsync, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 给演示租户里还没有代理设置的成员写几条
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪条写入失败就返回那个失败</returns>
    private static async ValueTask<Result> SeedTenantAsync(InvocationContext context)
    {
        var people = await DemoWorkflowDriver.PeopleAsync(context).ConfigureAwait(false);
        // 委托人或代理人有一个不在用，这条就略过
        var wanted = Delegations.Where(d => people.ContainsKey(d.UserName) && people.ContainsKey(d.DelegateUserName)).ToList();
        var side = SideRows.SideOf(context);
        var users = wanted.Select(d => people[d.UserName]).Distinct().ToList();
        var unitOfWork = context.Services.GetRequiredService<SqlSugarUnitOfWork>();
        // 没有排除已删除的行：本人把种子写的代理删光了，重跑也不会再长回来
        var seeded = (await unitOfWork.ConnectionFor(typeof(SysWorkflowDelegation)).Queryable<SysWorkflowDelegation>()
                .Where(d => d.TenantId == side && users.Contains(d.UserId))
                .Select(d => d.UserId)
                .ToListAsync(context.CancellationToken).ConfigureAwait(false))
            .ToHashSet();
        var delegations = context.Services.GetRequiredService<WorkflowDelegations>();
        var rows = context.Services.GetRequiredService<SideRows>();
        var ids = context.Services.GetRequiredService<IIdGenerator<Guid>>();
        var today = context.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        foreach (var (userName, delegateUserName, startsIn, endsIn, remark) in wanted.Where(d => !seeded.Contains(people[d.UserName])))
        {
            var startsAt = today.AddDays(startsIn);
            var endsAt = today.AddDays(endsIn);
            // 还没结束的照正常规则新建；已结束的规则不收，直接写行留作历史
            if (endsIn > 0)
            {
                var created = await delegations.CreateAsync(side, people[userName], new WorkflowDelegationDraft(people[delegateUserName], startsAt, endsAt, remark), context.CancellationToken).ConfigureAwait(false);
                if (created.IsFailure)
                {
                    return created.ToResult();
                }

                continue;
            }

            await rows.InsertAsync(new SysWorkflowDelegation { Id = ids.NewId(), TenantId = side, UserId = people[userName], DelegateUserId = people[delegateUserName], StartsAt = startsAt, EndsAt = endsAt, Remark = remark }, context.CancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }
}
