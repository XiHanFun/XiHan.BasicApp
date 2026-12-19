// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Runtime.Seeding;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Serialization;

namespace XiHan.BasicApp.Workflow.Seeds;

/// <summary>
/// 演示流程种子
/// </summary>
/// <remarks>
/// 号段 900 + 模块偏移 30，<c>BasicApp:Seed:EnableDemoData</c> 打开才写。在演示租户 <c>demo</c> 里建并发布五个演示流程：
/// 费用报销（直属主管或签，超过 10000 再由总经理审批）、请假（两级主管依次审批，找不到人转管理员，抄送人事，超过 3 天再由人事部审批）、
/// 采购（指定用户会签与总部负责人审核并行，汇聚后总经理审批，120 秒没办走超时）、入职（设置变量、人事准备抄送发起人、导师确认、等 60 秒、
/// 逐件起采购子流程、差旅报销子流程）、请假申请（绑定表单演示种子的「请假申请单」，在发起中心填表发起，直属上级审批时填主管意见，超过 3 天再由人事部审批）
/// 定义是嵌入的 WorkflowJson，<c>$user:登录名$</c> 换成演示成员的用户 ID（缺了谁就不建那个流程）；绑定的表单取不到（表单模块关着、模板没发布）也不建；
/// 按名字只首写（这个名字已有任何版本即跳过）。流程数据在租户分区，经 <see cref="ITenantScopeRunner"/> 以 <c>demo</c> 另起一次调用写入
/// </remarks>
/// <param name="runner">按租户发起调用的运行器</param>
/// <param name="options">种子配置</param>
public sealed class WorkflowDemoSeeder(ITenantScopeRunner runner, SeedOptions options) : ISeeder
{
    /// <summary>
    /// 演示租户（Tenancy 的演示租户种子写入）
    /// </summary>
    public const string DemoTenantId = "demo";

    /// <summary>
    /// 演示流程在写入前多久建成并发布，早于所有演示实例
    /// </summary>
    internal static TimeSpan PublishedAgo { get; } = TimeSpan.FromDays(35);

    /// <summary>
    /// 演示流程的名字（子流程在前，发起时按名字取已发布的版本）
    /// </summary>
    public static IReadOnlyList<string> Names { get; } = ["demo-expense", "demo-leave", "demo-procurement", "demo-onboarding", "demo-leave-form"];

    /// <inheritdoc />
    public string Name => "workflow.demo";

    /// <inheritdoc />
    public int Order => SeedOrders.Demo + (SeedOrders.ModuleOffset * 3);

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
        return await runner.RunAsync(DemoTenantId, SeedTenantAsync, context.CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 读一个嵌入的演示定义
    /// </summary>
    /// <param name="name">流程名</param>
    /// <returns>WorkflowJson 文本（用户占位符未替换）</returns>
    public static string Load(string name)
    {
        using var stream = typeof(WorkflowDemoSeeder).Assembly.GetManifestResourceStream($"Demo/{name}.json")
            ?? throw new InvalidOperationException($"The demo workflow '{name}' is not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 在演示租户里建并发布还没有的演示流程
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>哪个流程失败就返回那个失败，后面的不再建</returns>
    private static async ValueTask<Result> SeedTenantAsync(InvocationContext context)
    {
        // 目录的时钟往前拨，发布时间早于所有演示实例
        var catalog = new DemoWorkflowClock(context) { Ago = PublishedAgo }.Catalog();
        // 备好登录名到用户标识的对照，用来替换定义里的受理人占位符
        var users = await context.Services.GetRequiredService<IUserDirectory>().SearchActiveInSideAsync(DemoTenantId, null, 200, context.CancellationToken).ConfigureAwait(false);
        var ids = users.ToDictionary(static u => u.UserName, static u => WorkflowIds.ToEngineUser(u.Id), StringComparer.Ordinal);
        foreach (var name in Names)
        {
            var existing = await catalog.QueryAsync(new WorkflowDefinitionQuery { Name = new WorkflowName(name), Take = 1 }, context.CancellationToken).ConfigureAwait(false);
            if (!existing.TryGetValue(out var page))
            {
                return existing.ToResult();
            }

            // 这个名字已有任何版本就不再写；定义点名的成员缺了谁，这个流程也不建
            if (page.Total > 0 || !TryResolve(Load(name), ids, out var document))
            {
                continue;
            }

            var json = (JsonObject)JsonNode.Parse(document)!;
            // 绑定的表单取不到时建出来也发起不了，跳过
            if (!await FormAvailableAsync(json, context).ConfigureAwait(false))
            {
                continue;
            }

            // 标识与版本号只是占位，落库时由目录重新分配
            json["id"] = WorkflowIds.ToEngine(Guid.CreateVersion7());
            json["version"] ??= 1;
            var parsed = WorkflowJson.DeserializeDefinition(json.ToJsonString());
            if (!parsed.TryGetValue(out var definition))
            {
                return parsed.ToResult();
            }

            // 先建草稿再发布，定义在发布时校验
            var created = await catalog.CreateAsync(definition, context.CancellationToken).ConfigureAwait(false);
            if (!created.TryGetValue(out var draft))
            {
                return created.ToResult();
            }

            var published = await catalog.PublishAsync(draft.Id, context.CancellationToken).ConfigureAwait(false);
            if (published.IsFailure)
            {
                return published.ToResult();
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 定义绑定的表单能否取到：没绑表单即能
    /// </summary>
    /// <param name="definition">演示定义</param>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>没绑表单，或绑定的模板有已发布的版本为真</returns>
    private static async ValueTask<bool> FormAvailableAsync(JsonObject definition, InvocationContext context)
    {
        // 没绑表单的流程不依赖表单模块
        if (definition["properties"]?["form"] is not JsonObject form)
        {
            return true;
        }

        // 表单模块关着时没有登记这个服务，绑了表单的流程用不了
        var records = context.Services.GetServices<IFormRecords>().SingleOrDefault();
        if (records is null)
        {
            return false;
        }

        var found = await records.FindPublishedAsync(form["template"]!.GetValue<string>(), form["version"]?.GetValue<int>(), context).ConfigureAwait(false);
        return found.IsSuccess;
    }

    /// <summary>
    /// 把定义里的用户占位符换成演示成员的用户标识
    /// </summary>
    /// <param name="document">定义文本，占位符形如 <c>$user:登录名$</c></param>
    /// <param name="ids">登录名到引擎里的用户标识</param>
    /// <param name="resolved">换好的文本；返回假时只换了一部分，不能用</param>
    /// <returns>占位符里的人都找得到为真</returns>
    private static bool TryResolve(string document, Dictionary<string, string> ids, out string resolved)
    {
        resolved = document;
        var start = resolved.IndexOf("$user:", StringComparison.Ordinal);
        // 每换掉一个就从头再找下一个，直到没有占位符
        while (start >= 0)
        {
            var end = resolved.IndexOf('$', start + 6);
            var userName = resolved[(start + 6)..end];
            // 缺了这个人，流程就少一个受理人，整份定义不用
            if (!ids.TryGetValue(userName, out var id))
            {
                return false;
            }

            resolved = string.Concat(resolved.AsSpan(0, start), id, resolved.AsSpan(end + 1));
            start = resolved.IndexOf("$user:", StringComparison.Ordinal);
        }

        return true;
    }
}
