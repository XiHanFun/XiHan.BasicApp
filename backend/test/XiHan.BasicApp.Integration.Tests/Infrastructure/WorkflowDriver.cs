// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Integration.Tests.Infrastructure;

/// <summary>
/// 在一个租户里发起流程并把它办到结论
/// </summary>
/// <param name="server">测试宿主</param>
/// <param name="clock">宿主用的手动时钟，等待与超时靠拨钟触发</param>
/// <param name="tenantId">流程所在的租户</param>
/// <param name="people">登录名到引擎里的用户 ID</param>
public sealed class WorkflowDriver(BasicAppTestServer server, ManualClock clock, string tenantId, IReadOnlyDictionary<string, string> people)
{
    /// <summary>
    /// 建驱动，经办人取租户里在用的账号
    /// </summary>
    /// <param name="server">测试宿主</param>
    /// <param name="clock">宿主用的手动时钟</param>
    /// <param name="tenantId">流程所在的租户</param>
    /// <returns>驱动</returns>
    public static async Task<WorkflowDriver> CreateAsync(BasicAppTestServer server, ManualClock clock, string tenantId)
        => new(server, clock, tenantId, await SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
            (await ctx.Services.GetRequiredService<IUserDirectory>().SearchActiveInSideAsync(tenantId, null, 50, ctx.CancellationToken)).ToDictionary(static u => u.UserName, static u => WorkflowIds.ToEngineUser(u.Id))));

    /// <summary>
    /// 发起一个流程
    /// </summary>
    /// <param name="name">流程名</param>
    /// <param name="starter">发起人的登录名</param>
    /// <param name="variables">变量，JSON 对象</param>
    /// <returns>实例 ID</returns>
    public async Task<string> StartAsync(string name, string starter, string variables)
        => await SettingsTestHost.InvokeAsync(server, tenantId, async ctx => (await ctx.Services.GetRequiredService<IWorkflowEngine>().StartAsync(new WorkflowStartRequest { Name = new WorkflowName(name), StarterId = people[starter], Variables = JsonNode.Parse(variables)!.AsObject() }, ctx.CancellationToken)).ValueOrThrow().Id);

    /// <summary>
    /// 发起一个流程，取第一批待办的受理人
    /// </summary>
    /// <param name="name">流程名</param>
    /// <param name="starter">发起人的登录名</param>
    /// <param name="variables">变量，JSON 对象</param>
    /// <returns>受理人的登录名，去重、按名字排序</returns>
    public async Task<List<string>> FirstAssigneesAsync(string name, string starter, string variables)
    {
        var id = await StartAsync(name, starter, variables);
        return await SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
        {
            var pending = (await ctx.Services.GetRequiredService<IWorkflowTaskService>().QueryAsync(new UserTaskQuery { InstanceId = id, Take = UserTaskQuery.MaxTake }, ctx.CancellationToken)).ValueOrThrow().Items;
            return pending.Select(t => people.First(p => p.Value == t.AssigneeId).Key).Distinct().Order(StringComparer.Ordinal).ToList();
        });
    }

    /// <summary>
    /// 读一个实例
    /// </summary>
    /// <param name="id">实例 ID</param>
    /// <returns>实例</returns>
    public async Task<WorkflowInstance> InstanceAsync(string id)
        => await SettingsTestHost.InvokeAsync(server, tenantId, async ctx => (await ctx.Services.GetRequiredService<IWorkflowEngine>().FindInstanceAsync(id, ctx.CancellationToken)).ValueOrThrow().ValueOrThrow());

    /// <summary>
    /// 把一个实例一路办下去
    /// </summary>
    /// <remarks>
    /// 每一轮办掉一条待办后重新取（驳回会撤掉并行分支上的待办）；没有可办的时钟往前拨、轮询一次到期的等待。只办这个实例及其子流程的待办
    /// </remarks>
    /// <param name="id">实例 ID</param>
    /// <param name="decide">给一条待办下结论，返回空即不办</param>
    /// <param name="advance">没有可办的待办时是否拨钟；不拨即停在这里</param>
    /// <returns>办掉的待办，形如「节点:登录名」，照办理先后</returns>
    public async Task<List<string>> DriveAsync(string id, Func<UserTask, string?> decide, bool advance = true)
    {
        var handled = new List<string>();
        for (var round = 0; round < 100; round++)
        {
            if ((await InstanceAsync(id)).IsFinal)
            {
                return handled;
            }

            var next = await NextAsync(id, decide);
            if (next.Task is not null)
            {
                await SettingsTestHost.InvokeAsync(server, tenantId, async ctx =>
                    (await ctx.Services.GetRequiredService<IWorkflowTaskService>().CompleteAsync([new UserTaskCompletion(next.Task.Id, next.User) { Outcome = next.Decision }], ctx.CancellationToken))[0].ValueOrThrow());
                handled.Add($"{next.Task.NodeId}:{next.Name}");
                continue;
            }

            if (!advance)
            {
                return handled;
            }

            await AdvanceAsync();
        }

        Assert.Fail($"Workflow instance {id} did not finish.");
        return handled;
    }

    /// <summary>
    /// 时钟往前拨 3 分钟，轮询一次到期的等待
    /// </summary>
    /// <returns>表示轮询的任务</returns>
    public async Task AdvanceAsync()
    {
        clock.Set(clock.GetUtcNow().AddMinutes(3));
        await server.Services.GetRequiredService<DueBookmarkPoller>().PollOnceAsync(100, CancellationToken.None);
    }

    /// <summary>
    /// 找实例及其子流程里下一条要办的待办
    /// </summary>
    /// <param name="id">实例 ID</param>
    /// <param name="decide">给一条待办下结论，返回空即跳过</param>
    /// <returns>经办人、待办与结论；没有可办的即缺省值</returns>
    private async Task<(string Name, string User, UserTask Task, string Decision)> NextAsync(string id, Func<UserTask, string?> decide)
        => await SettingsTestHost.InvokeAsync<(string Name, string User, UserTask Task, string Decision)>(server, tenantId, async ctx =>
        {
            // 子流程逐层收进来：待办挂在子实例上
            var engine = ctx.Services.GetRequiredService<IWorkflowEngine>();
            var tree = new HashSet<string>(StringComparer.Ordinal) { id };
            var parents = new Queue<string>([id]);
            while (parents.TryDequeue(out var parent))
            {
                foreach (var child in (await engine.ListInstancesAsync(new WorkflowInstanceQuery { ParentInstanceId = parent, Take = 1000 }, ctx.CancellationToken)).ValueOrThrow())
                {
                    if (tree.Add(child.Id))
                    {
                        parents.Enqueue(child.Id);
                    }
                }
            }

            var tasks = ctx.Services.GetRequiredService<IWorkflowTaskService>();
            foreach (var (name, user) in people)
            {
                foreach (var task in (await tasks.QueryAsync(new UserTaskQuery { AssigneeId = user, Take = UserTaskQuery.MaxTake }, ctx.CancellationToken)).ValueOrThrow().Items)
                {
                    if (tree.Contains(task.InstanceId) && decide(task) is { } decision)
                    {
                        return (name, user, task, decision);
                    }
                }
            }

            return default;
        });
}
