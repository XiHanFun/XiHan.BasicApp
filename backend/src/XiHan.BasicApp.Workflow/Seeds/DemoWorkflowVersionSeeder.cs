// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Serialization;

namespace XiHan.BasicApp.Workflow.Seeds;

/// <summary>
/// 演示流程版本种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 30 + 3，<c>BasicApp:Seed:EnableDemoData</c> 打开才写，排在演示流程之后。定义列表里各种状态与多版本都有：
/// 用章申请三个版本（第 1 版的法务审核角色没有成员，上级同意后实例故障，已停用；第 2 版改由人事盖章并抄送发起人，在用；第 3 版是编辑中的草稿），
/// 加班申请（已归档），费用报销的第 2 版草稿（增加财务复核）。停用与归档之前先经引擎在那一版上发起并办理实例，实例列表里能看到停用与归档的版本
/// 留下的实例。用章申请与加班申请按名字只首写（这个名字已有任何版本即跳过），报销的草稿随用章申请第一次写入时一起建（报销还只有第 1 版时）。整段在演示租户里一次调用写入
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class DemoWorkflowVersionSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    /// <summary>
    /// 用章申请
    /// </summary>
    public const string SealName = "demo-seal";

    /// <summary>
    /// 加班申请
    /// </summary>
    public const string OvertimeName = "demo-overtime";

    /// <summary>
    /// 用章申请第 1 版上的实例
    /// </summary>
    internal static IReadOnlyList<DemoWorkflowScenario> SealV1 { get; } =
    [
        // 宋涛的上级 admin 同意后到法务审核，角色 legal 没有成员：实例故障
        new("YZ-0001", [640, 636], static async d =>
        {
            await SealAsync(d, 1, "songtao", "合同章", "华南渠道代理协议", 2).ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意。").ConfigureAwait(false);
        }),
    ];

    /// <summary>
    /// 用章申请第 2 版上的实例
    /// </summary>
    internal static IReadOnlyList<DemoWorkflowScenario> SealV2 { get; } =
    [
        // 运行中：上级同意，等人事盖章
        new("YZ-0002", [31, 27.5], static async d =>
        {
            await SealAsync(d, 2, "lead", "公章", "软件著作权登记申请", 2).ConfigureAwait(false);
            await d.ApproveAsync("manager", "同意。").ConfigureAwait(false);
        }),
        // 已通过：上级同意，人事盖章
        new("YZ-0003", [270, 266, 244], static async d =>
        {
            await SealAsync(d, 2, "manager", "合同章", "外包开发框架合同", 3).ConfigureAwait(false);
            await d.ApproveAsync("admin", "同意，按公司制度执行。").ConfigureAwait(false);
            await d.ApproveAsync("hr", "已盖章，原件已交法务归档。").ConfigureAwait(false);
        }),
        // 已挂起：上级审批之前被管理员挂起
        new("YZ-0004", [125, 100], static async d =>
        {
            await SealAsync(d, 2, "tangmin", "合同章", "年度框架销售合同", 2).ConfigureAwait(false);
            await d.SuspendAsync("合同条款待法务确认，暂停审批。").ConfigureAwait(false);
        }),
    ];

    /// <summary>
    /// 加班申请上的实例
    /// </summary>
    internal static IReadOnlyList<DemoWorkflowScenario> Overtime { get; } =
    [
        // 已通过：上级同意
        new("JB-0001", [560, 555], static async d =>
        {
            await OvertimeAsync(d, "sunhao", 4, "版本上线值守").ConfigureAwait(false);
            await d.ApproveAsync("liuyang", "辛苦了，同意。").ConfigureAwait(false);
        }),
        // 已驳回：上级驳回
        new("JB-0002", [545, 541.5], static async d =>
        {
            await OvertimeAsync(d, "wangfang", 3, "需求评审准备").ConfigureAwait(false);
            await d.RejectAsync("zhangwei", "评审材料可以工作时间内准备，不算加班。").ConfigureAwait(false);
        }),
    ];

    /// <inheritdoc />
    public string Name => "workflow.demo-versions";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3) + 3;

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
    /// 发起一份用章申请
    /// </summary>
    /// <param name="d">演示流程的办理驱动</param>
    /// <param name="version">在哪一版上发起，那一版须已发布</param>
    /// <param name="starter">发起人登录名</param>
    /// <param name="sealType">印章类型</param>
    /// <param name="documentName">用印文件</param>
    /// <param name="copies">用印份数</param>
    private static Task SealAsync(DemoWorkflowDriver d, int version, string starter, string sealType, string documentName, int copies)
        => d.StartAsync(SealName, version, starter, $"用章申请：{documentName}", new JsonObject { ["sealType"] = sealType, ["documentName"] = documentName, ["copies"] = copies });

    /// <summary>
    /// 发起一份加班申请
    /// </summary>
    /// <param name="d">演示流程的办理驱动</param>
    /// <param name="starter">发起人登录名</param>
    /// <param name="hours">加班时长（小时）</param>
    /// <param name="reason">加班事由</param>
    private static Task OvertimeAsync(DemoWorkflowDriver d, string starter, decimal hours, string reason)
        => d.StartAsync(OvertimeName, null, starter, $"加班申请：{reason}", new JsonObject { ["hours"] = hours, ["reason"] = reason });

    /// <summary>
    /// 在演示租户里写用章、报销与加班三个流程的各种版本
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪一步失败就返回那个失败，后面的不再写</returns>
    private static async ValueTask<Result> SeedTenantAsync(InvocationContext context)
    {
        // 目录走这个时钟：后面拨 clock.Ago，拨的就是建版本与发布的时间
        var clock = new DemoWorkflowClock(context);
        var catalog = clock.Catalog();
        var people = await DemoWorkflowDriver.PeopleAsync(context).ConfigureAwait(false);
        // 每个实例都点名由谁办理，名册里缺了人就走不下去，干脆什么也不写
        if (!DemoWorkflowDriver.HasRoster(people))
        {
            return Result.Success();
        }

        var seal = await VersionsAsync(catalog, SealName, context).ConfigureAwait(false);
        if (!seal.TryGetValue(out var sealVersions))
        {
            return seal.ToResult();
        }

        // 用章申请一个版本都没有才写，写过（不论现在什么状态）就不再碰
        if (sealVersions == 0)
        {
            var chained = await SealChainAsync(catalog, clock, people, context).ConfigureAwait(false);
            if (chained.IsFailure)
            {
                return chained;
            }

            // 报销的第 2 版草稿：报销还只有第 1 版时随用章申请第一次写入时建
            var expense = await VersionsAsync(catalog, "demo-expense", context).ConfigureAwait(false);
            if (!expense.TryGetValue(out var expenseVersions))
            {
                return expense.ToResult();
            }

            // 有第 2 版说明草稿写过或被人改过版，一版都没有说明流程没建成，都不动
            if (expenseVersions == 1)
            {
                clock.Ago = TimeSpan.FromDays(2);
                var drafted = await DraftAsync(catalog, "demo-expense", "demo-expense.v2", context).ConfigureAwait(false);
                if (drafted.IsFailure)
                {
                    return drafted.ToResult();
                }
            }
        }

        var overtime = await VersionsAsync(catalog, OvertimeName, context).ConfigureAwait(false);
        if (!overtime.TryGetValue(out var overtimeVersions))
        {
            return overtime.ToResult();
        }

        // 加班申请单独首写，不看用章申请写没写过；时钟拨回最早，建成时间要早于它的实例
        clock.Ago = WorkflowDemoSeeder.PublishedAgo;
        return overtimeVersions == 0 ? await OvertimeChainAsync(catalog, people, context).ConfigureAwait(false) : Result.Success();
    }

    /// <summary>
    /// 用章申请：发布两版并发起实例、停用第 1 版，再建第 3 版草稿
    /// </summary>
    /// <param name="catalog">走演示时钟的定义目录</param>
    /// <param name="clock">目录用的时钟，逐版往后拨</param>
    /// <param name="people">演示成员：登录名到用户 ID</param>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪一步失败就返回那个失败</returns>
    private static async ValueTask<Result> SealChainAsync(IWorkflowDefinitionCatalog catalog, DemoWorkflowClock clock, IReadOnlyDictionary<string, Guid> people, InvocationContext context)
    {
        // 第 1 版最早发布，在它上面发起的实例走到法务审核时故障
        clock.Ago = WorkflowDemoSeeder.PublishedAgo;
        var first = await CreateAsync(catalog, "demo-seal.v1", context).ConfigureAwait(false);
        if (!first.TryGetValue(out var v1))
        {
            return first.ToResult();
        }

        var ran = await RunAsync(SealV1, people, context).ConfigureAwait(false);
        if (ran.IsFailure)
        {
            return ran;
        }

        // 第 2 版在第 1 版的实例故障之后、自己的第一个实例之前发布
        clock.Ago = TimeSpan.FromDays(25);
        var second = await DraftAsync(catalog, SealName, "demo-seal.v2", context).ConfigureAwait(false);
        if (!second.TryGetValue(out var v2))
        {
            return second.ToResult();
        }

        var published = await catalog.PublishAsync(v2.Id, context.CancellationToken).ConfigureAwait(false);
        if (published.IsFailure)
        {
            return published.ToResult();
        }

        ran = await RunAsync(SealV2, people, context).ConfigureAwait(false);
        if (ran.IsFailure)
        {
            return ran;
        }

        // 停用放在实例写完之后：停用的版本不能再发起
        var disabled = await catalog.DisableAsync([v1.Id], context.CancellationToken).ConfigureAwait(false);
        if (disabled[0].IsFailure)
        {
            return disabled[0].ToResult();
        }

        // 第 3 版只开草稿不发布，定义列表里留一个编辑中的版本
        clock.Ago = TimeSpan.FromDays(3);
        return (await DraftAsync(catalog, SealName, "demo-seal.v3", context).ConfigureAwait(false)).ToResult();
    }

    /// <summary>
    /// 加班申请：发布、发起、归档
    /// </summary>
    /// <param name="catalog">走演示时钟的定义目录</param>
    /// <param name="people">演示成员：登录名到用户 ID</param>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪一步失败就返回那个失败</returns>
    private static async ValueTask<Result> OvertimeChainAsync(IWorkflowDefinitionCatalog catalog, IReadOnlyDictionary<string, Guid> people, InvocationContext context)
    {
        var created = await CreateAsync(catalog, OvertimeName, context).ConfigureAwait(false);
        if (!created.TryGetValue(out var definition))
        {
            return created.ToResult();
        }

        var ran = await RunAsync(Overtime, people, context).ConfigureAwait(false);
        if (ran.IsFailure)
        {
            return ran;
        }

        // 归档放在最后：归档的版本不能再发起，先把实例办完
        var archived = await catalog.ArchiveAsync([definition.Id], context.CancellationToken).ConfigureAwait(false);
        return archived[0].ToResult();
    }

    /// <summary>
    /// 依次发起并办理一组演示实例
    /// </summary>
    /// <param name="scenarios">演示实例</param>
    /// <param name="people">演示成员：登录名到用户 ID</param>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪个实例失败就返回那个失败，后面的不再发起</returns>
    private static async ValueTask<Result> RunAsync(IReadOnlyList<DemoWorkflowScenario> scenarios, IReadOnlyDictionary<string, Guid> people, InvocationContext context)
    {
        foreach (var scenario in scenarios)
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
    /// 一个流程名下已有几个版本，不论状态
    /// </summary>
    /// <param name="catalog">定义目录</param>
    /// <param name="name">流程名</param>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>版本数，没建过是 0</returns>
    private static async ValueTask<Result<int>> VersionsAsync(IWorkflowDefinitionCatalog catalog, string name, InvocationContext context)
    {
        // 只用得到总数，取一条就够
        var existing = await catalog.QueryAsync(new WorkflowDefinitionQuery { Name = new WorkflowName(name), Take = 1 }, context.CancellationToken).ConfigureAwait(false);
        return existing.TryGetValue(out var page) ? (int)page.Total : existing.Error!;
    }

    /// <summary>
    /// 建第 1 版并发布
    /// </summary>
    /// <param name="catalog">走演示时钟的定义目录</param>
    /// <param name="document">嵌入的演示定义文件名</param>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>发布后的定义；定义读不出来、建草稿或发布失败时是那个失败</returns>
    private static async ValueTask<Result<WorkflowDefinition>> CreateAsync(IWorkflowDefinitionCatalog catalog, string document, InvocationContext context)
    {
        var json = (JsonObject)JsonNode.Parse(WorkflowDemoSeeder.Load(document))!;
        // 标识与版本号只是占位，落库时由目录重新分配
        json["id"] = WorkflowIds.ToEngine(Guid.CreateVersion7());
        json["version"] = 1;
        var parsed = WorkflowJson.DeserializeDefinition(json.ToJsonString());
        if (!parsed.TryGetValue(out var definition))
        {
            return parsed.Error!;
        }

        // 先建草稿再发布，定义在发布时校验
        var created = await catalog.CreateAsync(definition, context.CancellationToken).ConfigureAwait(false);
        if (!created.TryGetValue(out var draft))
        {
            return created.Error!;
        }

        return await catalog.PublishAsync(draft.Id, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 在最新版本上开一个新版本草稿，内容换成给的定义
    /// </summary>
    /// <param name="catalog">走演示时钟的定义目录</param>
    /// <param name="name">流程名，须已有版本</param>
    /// <param name="document">嵌入的演示定义文件名</param>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>更新后的草稿，没有发布</returns>
    private static async ValueTask<Result<WorkflowDefinition>> DraftAsync(IWorkflowDefinitionCatalog catalog, string name, string document, InvocationContext context)
    {
        // 先以最新版本为底开出下一版草稿
        var opened = await catalog.NewVersionAsync(new WorkflowName(name), context.CancellationToken).ConfigureAwait(false);
        if (!opened.TryGetValue(out var draft))
        {
            return opened.Error!;
        }

        // 再把内容整份换成给的定义：标识要用草稿的，更新才落得到这一版上
        var json = (JsonObject)JsonNode.Parse(WorkflowDemoSeeder.Load(document))!;
        json["id"] = draft.Id;
        json["version"] = draft.Version;
        var parsed = WorkflowJson.DeserializeDefinition(json.ToJsonString());
        return parsed.TryGetValue(out var definition) ? await catalog.UpdateAsync(definition, context.CancellationToken).ConfigureAwait(false) : parsed.Error!;
    }
}
