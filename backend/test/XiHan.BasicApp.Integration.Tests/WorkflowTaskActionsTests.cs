// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.Framework.Messaging.Abstractions;
using XiHan.Framework.Messaging.Abstractions.Envelopes;
using XiHan.Framework.Messaging.Abstractions.Handlers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 待办的审批动作与对外事件、管理员的改派与跳转，以及审批效率统计
/// </summary>
/// <remarks>
/// 退回到上一步与指定节点：可退回的节点、参与关系与分区、审批业务的改动前校验、审批记录与轨迹；并行分支里退回整段并行重来，汇合不会等不齐
/// 催办的冷却与通知；审批代理的校验、只管本人与分区，生效期间新到的待办转给代理人、代理不接力、业务不许转办时留在原处
/// 改派与跳转要实例的执行权限、只在本侧，目标的校验、审批记录与轨迹、不进「我已审批」，审批业务的改动前校验
/// 批量同意只办调用方自己的待办，逐项给结果：要填表单的、业务不许办理的、找不到的记失败、待办不变
/// 常用意见只管本人与分区、内容去空白后不重复、每人至多 50 条
/// 审批效率统计：实例按状态计数，办理按节点与审批人汇总次数与用时，在办的不看范围，范围校验、分区与权限
/// 待办的到达、办理、退回、转办与催办转成公开事件，带操作人、意见与退回到的节点
/// 退回给发起人后只能重新提交、从头再走；减签只减同一节点还没办理的人；撤销只收回自己最近的一票、下一步有人办理后不能再撤，撤销与撤下也转成公开事件
/// 推演按假定的结论走一遍定义，不发起流程，要定义的读权限、只在本侧
/// </remarks>
public sealed class WorkflowTaskActionsTests : IDisposable
{
    private const string TwoSteps = """
        {
          "id": "x", "name": "tests-return", "displayName": "Two steps", "category": "Tests",
          "nodes": [
            { "id": "start", "activityType": "Start" },
            { "id": "first", "activityType": "UserTask", "displayName": "First review", "properties": { "AssigneeRules": [{ "type": "User", "values": ["FIRST"] }] } },
            { "id": "second", "activityType": "UserTask", "displayName": "Second review", "properties": { "AssigneeRules": [{ "type": "User", "values": ["SECOND"] }] } },
            { "id": "approved", "activityType": "End", "properties": { "Outcome": "approved" } },
            { "id": "rejected", "activityType": "End", "properties": { "Outcome": "rejected" } }
          ],
          "transitions": [
            { "id": "t1", "sourceNodeId": "start", "targetNodeId": "first" },
            { "id": "t2", "sourceNodeId": "first", "targetNodeId": "second", "condition": "outcome == 'approved'" },
            { "id": "t3", "sourceNodeId": "first", "targetNodeId": "rejected", "isDefault": true },
            { "id": "t4", "sourceNodeId": "second", "targetNodeId": "approved", "condition": "outcome == 'approved'" },
            { "id": "t5", "sourceNodeId": "second", "targetNodeId": "rejected", "isDefault": true }
          ]
        }
        """;

    private const string WithForm = """
        {
          "id": "x", "name": "NAME", "displayName": "With form", "category": "Tests",
          "nodes": [
            { "id": "start", "activityType": "Start", "properties": { "FormFields": START_FIELDS } },
            { "id": "fill", "activityType": "UserTask", "displayName": "Fill in", "properties": { "AssigneeRules": [{ "type": "User", "values": ["FIRST"] }], "FormFields": { "reason": "Write" } } },
            { "id": "approved", "activityType": "End", "properties": { "Outcome": "approved" } }
          ],
          "transitions": [
            { "id": "t1", "sourceNodeId": "start", "targetNodeId": "fill" },
            { "id": "t2", "sourceNodeId": "fill", "targetNodeId": "approved" }
          ],
          "properties": { "form": { "template": "leave" } }
        }
        """;

    private const string Parallel = """
        {
          "id": "x", "name": "tests-return-parallel", "displayName": "Parallel", "category": "Tests",
          "nodes": [
            { "id": "start", "activityType": "Start" },
            { "id": "fork", "activityType": "Parallel", "displayName": "Parallel review" },
            { "id": "a", "activityType": "UserTask", "displayName": "Branch A", "properties": { "AssigneeRules": [{ "type": "User", "values": ["ALICE"] }] } },
            { "id": "b", "activityType": "UserTask", "displayName": "Branch B", "properties": { "AssigneeRules": [{ "type": "User", "values": ["BOB"] }] } },
            { "id": "join", "activityType": "Join", "properties": { "Mode": "WaitAll" } },
            { "id": "final", "activityType": "UserTask", "displayName": "Final review", "properties": { "AssigneeRules": [{ "type": "User", "values": ["CAROL"] }] } },
            { "id": "approved", "activityType": "End", "properties": { "Outcome": "approved" } },
            { "id": "rejected", "activityType": "End", "properties": { "Outcome": "rejected" } }
          ],
          "transitions": [
            { "id": "t1", "sourceNodeId": "start", "targetNodeId": "fork" },
            { "id": "t2", "sourceNodeId": "fork", "targetNodeId": "a" },
            { "id": "t3", "sourceNodeId": "fork", "targetNodeId": "b" },
            { "id": "t4", "sourceNodeId": "a", "targetNodeId": "join", "condition": "outcome == 'approved'" },
            { "id": "t5", "sourceNodeId": "a", "targetNodeId": "rejected", "isDefault": true },
            { "id": "t6", "sourceNodeId": "b", "targetNodeId": "join", "condition": "outcome == 'approved'" },
            { "id": "t7", "sourceNodeId": "b", "targetNodeId": "rejected", "isDefault": true },
            { "id": "t8", "sourceNodeId": "join", "targetNodeId": "final" },
            { "id": "t9", "sourceNodeId": "final", "targetNodeId": "approved", "condition": "outcome == 'approved'" },
            { "id": "t10", "sourceNodeId": "final", "targetNodeId": "rejected", "isDefault": true }
          ]
        }
        """;

    private const string Countersign = """
        {
          "id": "x", "name": "NAME", "displayName": "Countersign", "category": "Tests",
          "nodes": [
            { "id": "start", "activityType": "Start" },
            { "id": "sign", "activityType": "UserTask", "displayName": "Countersign", "properties": { "CompletionPolicy": "POLICY", "AssigneeRules": [{ "type": "User", "values": ["ALICE", "BOB", "CAROL"] }] } },
            { "id": "approved", "activityType": "End", "properties": { "Outcome": "approved" } },
            { "id": "rejected", "activityType": "End", "properties": { "Outcome": "rejected" } }
          ],
          "transitions": [
            { "id": "t1", "sourceNodeId": "start", "targetNodeId": "sign" },
            { "id": "t2", "sourceNodeId": "sign", "targetNodeId": "approved", "condition": "outcome == 'approved'" },
            { "id": "t3", "sourceNodeId": "sign", "targetNodeId": "rejected", "isDefault": true }
          ]
        }
        """;

    private static readonly string[] _taskTopics = [Topics.WorkflowTaskCreated, Topics.WorkflowTaskCompleted, Topics.WorkflowTaskReturned, Topics.WorkflowTaskTransferred, Topics.WorkflowTaskUrged];

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Return_GoesBackToAnEarlierNode_AndKeepsTheTrail()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddWorkflowBusiness<VetoingBusiness>());
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol");
        await PublishAsync(server, platform, TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));
        var instance = await StartAsync(server, platform, "tests-return", "doc-1");

        // 第一步前面没有可退回的节点
        var (aliceTask, aliceTargets) = await TaskAsync(server, instance, tokens["alice"]);
        Assert.Empty(aliceTargets);
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_130"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{aliceTask}:return", "{}", tokens["alice"])));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{aliceTask}:complete", """{"outcome":"approved","comment":"ok"}""", tokens["alice"])).Status);

        // 第二步能退回到第一步；只有受理人能退回，目标只能是列出的节点
        var (bobTask, bobTargets) = await TaskAsync(server, instance, tokens["bob"]);
        Assert.Equal([("first", "First review")], bobTargets);
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", "{}", tokens["carol"])));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", "{}", tenant)));
        foreach (var target in new[] { "second", "start", "approved", "nope" })
        {
            Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_131"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", Json(new { targetNodeId = target }), tokens["bob"])));
        }

        // 退回：第二步的待办没了，第一步按规则重新找人；退回人有一条退回记录
        var (returned, after) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", Json(new { comment = "amount is wrong" }), tokens["bob"]);
        Assert.Equal((HttpStatusCode.OK, "Running"), (returned, after.GetProperty("instanceStatus").GetString()));
        Assert.Empty(await ListAsync(server, "tasks", tokens["bob"]));
        var again = Assert.Single(await ListAsync(server, "tasks", tokens["alice"]));
        Assert.Equal(("first", instance), (again.GetProperty("nodeId").GetString(), again.GetProperty("instanceId").GetString()));
        var done = Assert.Single(await ListAsync(server, "approvals", tokens["bob"], suffix: "list-done"));
        Assert.Equal(("Returned", "amount is wrong"), (done.GetProperty("action").GetString(), done.GetProperty("comment").GetString()));

        // 轨迹：发起、第一步办理、第二步退回到第一步、第一步待办
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var timeline = detail.GetProperty("timeline").EnumerateArray().ToList();
        Assert.Equal(["Started", "Completed", "Returned", "Pending"], timeline.Select(static t => t.GetProperty("kind").GetString()).ToList());
        Assert.Equal(("Second review", "Bob", "First review", "amount is wrong"), (timeline[2].GetProperty("nodeName").GetString(), timeline[2].GetProperty("userName").GetString(), timeline[2].GetProperty("targetNodeName").GetString(), timeline[2].GetProperty("comment").GetString()));

        // 重新走完照常结束
        await CompleteAsync(server, instance, tokens["alice"]);
        var (_, last) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{(await TaskAsync(server, instance, tokens["bob"])).TaskId}:complete", """{"outcome":"approved"}""", tokens["bob"]);
        Assert.Equal("Completed", last.GetProperty("instanceStatus").GetString());

        // 审批业务的改动前校验拒绝时待办保持不变
        var vetoed = await StartAsync(server, platform, "tests-return", VetoingBusiness.Vetoed);
        await CompleteAsync(server, vetoed, tokens["alice"]);
        var (vetoedTask, _) = await TaskAsync(server, vetoed, tokens["bob"]);
        Assert.Equal((HttpStatusCode.Conflict, "TESTS_CONFLICT_001"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{vetoedTask}:return", "{}", tokens["bob"])));
        Assert.Single(await ListAsync(server, "tasks", tokens["bob"]));
    }

    [Fact]
    public async Task Return_InParallelBranches_RestartsTheWholeParallelStage()
    {
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol");
        await PublishAsync(server, platform, Parallel.Replace("ALICE", ids["alice"], StringComparison.Ordinal).Replace("BOB", ids["bob"], StringComparison.Ordinal).Replace("CAROL", ids["carol"], StringComparison.Ordinal));
        var instance = await StartAsync(server, platform, "tests-return-parallel", null);
        var fork = ("fork", "Parallel review");

        // 两个分支同时在办：互相不能作为退回目标，只能退回到并行网关
        Assert.Equal([fork], (await TaskAsync(server, instance, tokens["alice"])).Targets);
        await CompleteAsync(server, instance, tokens["alice"]);
        var (bobTask, bobTargets) = await TaskAsync(server, instance, tokens["bob"]);
        Assert.Equal([fork], bobTargets);

        // A 已经到了汇合处时 B 退回：整段并行重来，两个分支都重新办理
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", "{}", tokens["bob"])).Status);
        Assert.Equal("a", Assert.Single(await ListAsync(server, "tasks", tokens["alice"])).GetProperty("nodeId").GetString());
        Assert.Equal("b", Assert.Single(await ListAsync(server, "tasks", tokens["bob"])).GetProperty("nodeId").GetString());

        // 汇合之后：并行里的节点不能作为目标，上一步是并行网关
        await CompleteAsync(server, instance, tokens["alice"]);
        await CompleteAsync(server, instance, tokens["bob"]);
        var (carolTask, carolTargets) = await TaskAsync(server, instance, tokens["carol"]);
        Assert.Equal([fork], carolTargets);
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_131"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{carolTask}:return", Json(new { targetNodeId = "a" }), tokens["carol"])));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{carolTask}:return", Json(new { targetNodeId = "fork" }), tokens["carol"])).Status);

        // 重来一遍照常汇合、结束
        await CompleteAsync(server, instance, tokens["alice"]);
        await CompleteAsync(server, instance, tokens["bob"]);
        Assert.Equal([fork], (await TaskAsync(server, instance, tokens["carol"])).Targets);
        await CompleteAsync(server, instance, tokens["carol"]);
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        Assert.Equal(("Completed", "approved"), (detail.GetProperty("status").GetString(), detail.GetProperty("outcome").GetString()));
        Assert.Equal(2, detail.GetProperty("timeline").EnumerateArray().Count(static t => t.GetProperty("kind").GetString() == "Returned"));
    }

    [Fact]
    public async Task Urge_NotifiesCurrentAssignees_OncePerCooldown()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob");
        await PublishAsync(server, platform, TwoSteps.Replace("tests-return", "tests-urge", StringComparison.Ordinal).Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));
        var instance = await StartAsync(server, platform, "tests-urge", null);

        // 只有发起人能催办；别的租户看不到这个实例；详情里发起人看到可以催办
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_102"), Code(await SendAsync(server, HttpMethod.Post, $"/api/approvals/{instance}:urge", "{}", tenant)));
        Assert.Equal((HttpStatusCode.Forbidden, "WORKFLOW_DENIED_130"), Code(await SendAsync(server, HttpMethod.Post, $"/api/approvals/{instance}:urge", "{}", tokens["alice"])));
        Assert.True((await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform)).Body.GetProperty("canUrge").GetBoolean());
        Assert.False((await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, tokens["alice"])).Body.GetProperty("canUrge").GetBoolean());

        // 催办：受理人收到催办通知，链接直达这条待办；记录归发起人，不进「我已审批」
        var (urged, result) = await SendAsync(server, HttpMethod.Post, $"/api/approvals/{instance}:urge", Json(new { comment = "please hurry" }), platform);
        Assert.Equal((HttpStatusCode.OK, 1), (urged, result.GetProperty("urged").GetInt32()));
        await EventuallyAsync(async () => (await ListAsync(server, "inbox", tokens["alice"])).Any(static i => i.GetProperty("content").GetString()!.Contains("please hurry", StringComparison.Ordinal)));
        Assert.Empty(await ListAsync(server, "approvals", platform, suffix: "list-done"));

        // 冷却中再催 409；把上一次催办挪到冷却之前即可再催
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_130"), Code(await SendAsync(server, HttpMethod.Post, $"/api/approvals/{instance}:urge", "{}", platform)));
        Assert.Equal(1, await SettingsTestHost.InvokeAsync(server, null, static async ctx =>
        {
            var unitOfWork = ctx.Services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ctx.CancellationToken);
            var past = DateTimeOffset.UtcNow.AddHours(-1);
            return await unitOfWork.ConnectionFor(typeof(SysWorkflowTaskRecord)).Updateable<SysWorkflowTaskRecord>().SetColumns(r => new SysWorkflowTaskRecord { CreatedAt = past }).Where(r => r.Action == WorkflowTaskRecordAction.Urged).ExecuteCommandAsync(ctx.CancellationToken);
        }));

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/approvals/{instance}:urge", "{}", platform)).Status);

        // 轨迹里是两次催办；办完之后不能再催
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var urges = detail.GetProperty("timeline").EnumerateArray().Where(static t => t.GetProperty("kind").GetString() == "Urged").ToList();
        Assert.Equal(2, urges.Count);
        Assert.Equal(["Alice"], urges[0].GetProperty("targetUserNames").EnumerateArray().Select(static n => n.GetString()).ToList());
        await CompleteAsync(server, instance, tokens["alice"]);
        await CompleteAsync(server, instance, tokens["bob"]);
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_131"), Code(await SendAsync(server, HttpMethod.Post, $"/api/approvals/{instance}:urge", "{}", platform)));
        Assert.False((await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform)).Body.GetProperty("canUrge").GetBoolean());
    }

    [Fact]
    public async Task Delegation_HandsNewTasksToTheDelegate_DuringThePeriod()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddWorkflowBusiness<VetoingBusiness>());
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol");
        await PublishAsync(server, platform, TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));
        var now = DateTimeOffset.UtcNow;
        string Draft(string delegateId, int fromHours, int toHours, string? remark = null) => Json(new { delegateUserId = delegateId, startsAt = now.AddHours(fromHours), endsAt = now.AddHours(toHours), remark });
        const string Path = "/api/my-workflow-delegations";

        // 时间段与代理人的校验；租户侧找不到平台的用户；与本人别的代理重叠 409
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_132"), Code(await SendAsync(server, HttpMethod.Post, Path, Draft(ids["carol"], 2, 1), tokens["alice"])));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_133"), Code(await SendAsync(server, HttpMethod.Post, Path, Draft(ids["carol"], -3, -1), tokens["alice"])));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_134"), Code(await SendAsync(server, HttpMethod.Post, Path, Draft(ids["alice"], -1, 24), tokens["alice"])));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_106"), Code(await SendAsync(server, HttpMethod.Post, Path, Draft(ids["carol"], -1, 24), tenant)));
        var (created, active) = await SendAsync(server, HttpMethod.Post, Path, Draft(ids["carol"], -1, 24, "on leave"), tokens["alice"]);
        Assert.Equal((HttpStatusCode.Created, "Active", "Carol"), (created, active.GetProperty("status").GetString(), active.GetProperty("delegateUserName").GetString()));
        var activeId = active.GetProperty("id").GetString()!;
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_132"), Code(await SendAsync(server, HttpMethod.Post, Path, Draft(ids["bob"], 12, 36), tokens["alice"])));
        var (_, pending) = await SendAsync(server, HttpMethod.Post, Path, Draft(ids["bob"], 48, 72), tokens["alice"]);
        Assert.Equal("Pending", pending.GetProperty("status").GetString());
        var pendingId = pending.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Created, (await SendAsync(server, HttpMethod.Post, Path, Draft(ids["bob"], -1, 24), tokens["carol"])).Status);

        // 只列、只改本人的（开始时间倒序）；租户侧看不到平台侧的
        var (_, listed) = await SendAsync(server, HttpMethod.Get, Path, null, tokens["alice"]);
        Assert.Equal([pendingId, activeId], listed.GetProperty("items").EnumerateArray().Select(static d => d.GetProperty("id").GetString()).ToList());
        Assert.Empty((await SendAsync(server, HttpMethod.Get, Path, null, tenant)).Body.GetProperty("items").EnumerateArray());
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_130"), Code(await SendAsync(server, HttpMethod.Put, $"{Path}/{activeId}", Draft(ids["bob"], -1, 24), tokens["bob"])));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_130"), Code(await SendAsync(server, HttpMethod.Put, $"{Path}/{activeId}", Draft(ids["bob"], -1, 24), tenant)));
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_132"), Code(await SendAsync(server, HttpMethod.Put, $"{Path}/{pendingId}", Draft(ids["bob"], 20, 72), tokens["alice"])));
        var (_, moved) = await SendAsync(server, HttpMethod.Put, $"{Path}/{pendingId}", Draft(ids["bob"], 30, 72, "trip"), tokens["alice"]);
        Assert.Equal(("trip", "Pending"), (moved.GetProperty("remark").GetString(), moved.GetProperty("status").GetString()));

        // 生效期间新到的待办转给代理人，代理人收到写明委托人的通知、委托人不收待办通知；代理人自己的代理不接力
        var instance = await StartAsync(server, platform, "tests-return", "doc-1");
        await EventuallyAsync(async () => (await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, tokens["carol"])).Body is { ValueKind: JsonValueKind.Object } body && body.TryGetProperty("task", out var task) && task.ValueKind == JsonValueKind.Object);
        await EventuallyAsync(async () => (await ListAsync(server, "inbox", tokens["carol"])).Any(static i => i.GetProperty("content").GetString()!.Contains("Alice", StringComparison.Ordinal)));
        Assert.Empty(await WorkflowInboxAsync(server, tokens["alice"]));

        // 轨迹里有一步代理，带着备注；委托人的「我已审批」里有这条
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var delegated = Assert.Single(detail.GetProperty("timeline").EnumerateArray(), static t => t.GetProperty("kind").GetString() == "Delegated");
        Assert.Equal(("Alice", "on leave", "Carol"), (delegated.GetProperty("userName").GetString(), delegated.GetProperty("comment").GetString(), Assert.Single(delegated.GetProperty("targetUserNames").EnumerateArray()).GetString()));
        var done = Assert.Single(await ListAsync(server, "approvals", tokens["alice"], suffix: "list-done"));
        Assert.Equal((instance, "Delegated"), (done.GetProperty("instanceId").GetString(), done.GetProperty("action").GetString()));
        await CompleteAsync(server, instance, tokens["carol"]);
        await CompleteAsync(server, instance, tokens["bob"]);

        // 审批业务不许转办的单据留在委托人名下，照常收待办通知
        var vetoed = await StartAsync(server, platform, "tests-return", VetoingBusiness.Vetoed);
        await EventuallyAsync(async () => (await WorkflowInboxAsync(server, tokens["alice"])).Count == 1);
        Assert.NotNull((await TaskAsync(server, vetoed, tokens["alice"])).TaskId);

        // 别人删不了；删了即不再转交
        var (_, denied) = await SendAsync(server, HttpMethod.Delete, $"{Path}?ids={activeId}", null, tokens["carol"]);
        Assert.Equal("WORKFLOW_NOTFOUND_130", Assert.Single(denied.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        var (_, removed) = await SendAsync(server, HttpMethod.Delete, $"{Path}?ids={activeId}&ids={pendingId}", null, tokens["alice"]);
        Assert.Equal(2, removed.GetProperty("succeeded").GetArrayLength());
        Assert.Empty((await SendAsync(server, HttpMethod.Get, Path, null, tokens["alice"])).Body.GetProperty("items").EnumerateArray());
        var direct = await StartAsync(server, platform, "tests-return", "doc-3");
        await EventuallyAsync(async () => (await WorkflowInboxAsync(server, tokens["alice"])).Count == 2);
        Assert.NotNull((await TaskAsync(server, direct, tokens["alice"])).TaskId);
    }

    [Fact]
    public async Task ReassignAndJump_AreAdministratorInterventions()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddWorkflowBusiness<VetoingBusiness>());
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol");
        await PublishAsync(server, platform, TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));
        var instance = await StartAsync(server, platform, "tests-return", "doc-1");
        var (aliceTask, _) = await TaskAsync(server, instance, tokens["alice"]);
        string Reassign(string taskId, string target, string? reason = null) => Json(new { taskId, targetUserId = target, reason });

        // 改派要实例的执行权限、只在本侧；待办要在这个实例里，新受理人要是在用账号
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:reassign", Reassign(aliceTask, ids["carol"]), tokens["alice"])).Status);
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_102"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:reassign", Reassign(aliceTask, ids["carol"]), tenant)));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:reassign", Reassign(Guid.NewGuid().ToString(), ids["carol"]), platform)));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_106"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:reassign", Reassign(aliceTask, Guid.NewGuid().ToString()), platform)));

        // 改派：新受理人收到带原因的转办通知；原受理人的「我已审批」里没有它，轨迹里是一步改派
        var (reassigned, result) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:reassign", Reassign(aliceTask, ids["carol"], "alice is away"), platform);
        Assert.Equal((HttpStatusCode.OK, "Running"), (reassigned, result.GetProperty("instanceStatus").GetString()));
        Assert.Equal(aliceTask, (await TaskAsync(server, instance, tokens["carol"])).TaskId);
        Assert.Empty(await ListAsync(server, "tasks", tokens["alice"]));
        await EventuallyAsync(async () => (await ListAsync(server, "inbox", tokens["carol"])).Any(static i => i.GetProperty("content").GetString()!.Contains("alice is away", StringComparison.Ordinal)));
        Assert.Empty(await ListAsync(server, "approvals", tokens["alice"], suffix: "list-done"));
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var reassignedStep = Assert.Single(detail.GetProperty("timeline").EnumerateArray(), static t => t.GetProperty("kind").GetString() == "Reassigned");
        Assert.Equal(("Alice", "alice is away", "Carol"), (reassignedStep.GetProperty("userName").GetString(), reassignedStep.GetProperty("comment").GetString(), Assert.Single(reassignedStep.GetProperty("targetUserNames").EnumerateArray()).GetString()));
        await CompleteAsync(server, instance, tokens["carol"]);

        // 跳转：目标只能是这个定义里的审批节点或并行网关；跳回第一步，第二步的待办作废，第一步按规则重新找人
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_135"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:jump", """{"targetNodeId":"approved"}""", platform)));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_135"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:jump", """{"targetNodeId":"nope"}""", platform)));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_102"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:jump", """{"targetNodeId":"first"}""", tenant)));
        var (jumped, jumpedBody) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{instance}:jump", """{"targetNodeId":"first","reason":"redo first"}""", platform);
        Assert.Equal((HttpStatusCode.OK, "Running"), (jumped, jumpedBody.GetProperty("instanceStatus").GetString()));
        Assert.Empty(await ListAsync(server, "tasks", tokens["bob"]));
        Assert.NotEqual(aliceTask, (await TaskAsync(server, instance, tokens["alice"])).TaskId);
        Assert.Empty(await ListAsync(server, "approvals", tokens["bob"], suffix: "list-done"));
        (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var jumpedStep = Assert.Single(detail.GetProperty("timeline").EnumerateArray(), static t => t.GetProperty("kind").GetString() == "Jumped");
        Assert.Equal(("Bob", "redo first", "First review"), (jumpedStep.GetProperty("userName").GetString(), jumpedStep.GetProperty("comment").GetString(), jumpedStep.GetProperty("targetNodeName").GetString()));

        // 审批业务不许改派与跳转的单据两样都拒绝
        var vetoed = await StartAsync(server, platform, "tests-return", VetoingBusiness.Vetoed);
        var (vetoedTask, _) = await TaskAsync(server, vetoed, tokens["alice"]);
        Assert.Equal((HttpStatusCode.Conflict, "TESTS_CONFLICT_001"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{vetoed}:reassign", Reassign(vetoedTask, ids["carol"]), platform)));
        Assert.Equal((HttpStatusCode.Conflict, "TESTS_CONFLICT_001"), Code(await SendAsync(server, HttpMethod.Post, $"/api/workflow-instances/{vetoed}:jump", """{"targetNodeId":"second"}""", platform)));
    }

    [Fact]
    public async Task ApproveTasks_ApprovesEachOfTheCallersTasks_AndReportsTheRest()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddWorkflowBusiness<VetoingBusiness>());
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob");
        await PublishAsync(server, platform, TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));

        // 两个绑定了表单的流程：审批人要填的事由一个在发起时隐藏（没填），一个发起时已填好
        await WorkflowFormsTests.TemplateAsync(server, platform);
        string FormFlow(string name, string startFields) => WithForm.Replace("NAME", name, StringComparison.Ordinal).Replace("START_FIELDS", startFields, StringComparison.Ordinal).Replace("FIRST", ids["alice"], StringComparison.Ordinal);
        await PublishAsync(server, platform, FormFlow("tests-approve-form", """{ "reason": "Hidden" }"""));
        await PublishAsync(server, platform, FormFlow("tests-approve-filled", "{}"));
        var one = await StartAsync(server, platform, "tests-return", "doc-1");
        var two = await StartAsync(server, platform, "tests-return", "doc-2");
        var refused = await StartAsync(server, platform, "tests-return", VetoingBusiness.Refused);
        var form = await LaunchAsync(server, platform, "tests-approve-form", """{"days":2}""");
        var filled = await LaunchAsync(server, platform, "tests-approve-filled", """{"reason":"Family trip","days":2}""");
        var oneTask = (await TaskAsync(server, one, tokens["alice"])).TaskId;
        var twoTask = (await TaskAsync(server, two, tokens["alice"])).TaskId;
        var refusedTask = (await TaskAsync(server, refused, tokens["alice"])).TaskId;
        var formTask = (await TaskAsync(server, form, tokens["alice"])).TaskId;
        var filledTask = (await TaskAsync(server, filled, tokens["alice"])).TaskId;
        var stranger = Guid.NewGuid().ToString();
        string Approve(params string[] taskIds) => Json(new { ids = taskIds, comment = "batch ok" });

        // 一次 1–100 条；别人的待办（另一个人、租户一侧）与不存在的一样
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, "/api/tasks:approve", """{"ids":[]}""", tokens["alice"])).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, "/api/tasks:approve", Approve([.. Enumerable.Range(0, 101).Select(static _ => Guid.NewGuid().ToString())]), tokens["alice"])).Status);
        foreach (var other in new[] { tokens["bob"], tenant })
        {
            var (status, denied) = await SendAsync(server, HttpMethod.Post, "/api/tasks:approve", Approve(oneTask), other);
            Assert.Equal(HttpStatusCode.OK, status);
            Assert.Empty(denied.GetProperty("succeeded").EnumerateArray());
            Assert.Equal("WORKFLOW_NOTFOUND_103", Assert.Single(denied.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());
        }

        // 能办的办掉、走到下一步；表单还有没填的必填字段的、业务不许办理的、找不到的逐项失败，重复的 ID 只办一次
        var (approved, result) = await SendAsync(server, HttpMethod.Post, "/api/tasks:approve", Approve(oneTask, twoTask, filledTask, refusedTask, formTask, stranger, oneTask), tokens["alice"]);
        Assert.Equal(HttpStatusCode.OK, approved);
        Assert.Equal([oneTask, twoTask, filledTask], result.GetProperty("succeeded").EnumerateArray().Select(static i => i.GetString()!));
        var failures = result.GetProperty("failed").EnumerateArray().ToDictionary(static f => f.GetProperty("id").GetString()!, static f => f.GetProperty("code").GetString());
        Assert.Equal(new Dictionary<string, string?> { [refusedTask] = "TESTS_DENIED_001", [formTask] = "FORMS_VALIDATION_003", [stranger] = "WORKFLOW_NOTFOUND_103" }, failures);
        Assert.Equal("Completed", (await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances/{filled}", null, platform)).Body.GetProperty("instance").GetProperty("status").GetString());
        Assert.Equal(2, (await ListAsync(server, "tasks", tokens["bob"])).Count);
        Assert.Equal(new[] { refusedTask, formTask }.Order(StringComparer.Ordinal), (await ListAsync(server, "tasks", tokens["alice"])).Select(static t => t.GetProperty("id").GetString()!).Order(StringComparer.Ordinal));

        // 每条都记一次同意，带同一句意见
        var done = await ListAsync(server, "approvals", tokens["alice"], suffix: "list-done");
        Assert.Equal(3, done.Count);
        Assert.All(done, static d => Assert.Equal(("Completed", "approved", "batch ok"), (d.GetProperty("action").GetString(), d.GetProperty("outcome").GetString(), d.GetProperty("comment").GetString())));
    }

    [Fact]
    public async Task Opinions_ArePerUser_UniqueAndLimited()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (_, tokens) = await UsersAsync(server, platform, "alice", "bob");
        var alice = tokens["alice"];
        string Opinion(string content, int sort = 0) => Json(new { content, sort });
        Task<(HttpStatusCode Status, JsonElement Body)> CreateAsync(string content, string token, int sort = 0) => SendAsync(server, HttpMethod.Post, "/api/my-workflow-opinions", Opinion(content, sort), token);

        // 内容必填，去掉首尾空白后保存；同一人的内容不重复，别人（含租户一侧）存同样的不冲突
        Assert.Equal(HttpStatusCode.BadRequest, (await CreateAsync("   ", alice)).Status);
        var (created, agree) = await CreateAsync("  Agreed  ", alice, 2);
        Assert.Equal((HttpStatusCode.Created, "Agreed"), (created, agree.GetProperty("content").GetString()));
        var agreeId = agree.GetProperty("id").GetString()!;
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_134"), Code(await CreateAsync("Agreed", alice)));
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync("Please attach the invoice", alice, 1)).Status);
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync("Agreed", tokens["bob"])).Status);
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync("Agreed", tenant)).Status);

        // 列表只有本人的，按排序值
        var (_, list) = await SendAsync(server, HttpMethod.Get, "/api/my-workflow-opinions", null, alice);
        Assert.Equal(["Please attach the invoice", "Agreed"], list.GetProperty("items").EnumerateArray().Select(static o => o.GetProperty("content").GetString()!));

        // 只能改、删本人的；改成与本人别的一样也冲突
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_131"), Code(await SendAsync(server, HttpMethod.Put, $"/api/my-workflow-opinions/{agreeId}", Opinion("Taken over"), tokens["bob"])));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_131"), Code(await SendAsync(server, HttpMethod.Put, $"/api/my-workflow-opinions/{agreeId}", Opinion("Taken over"), tenant)));
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_134"), Code(await SendAsync(server, HttpMethod.Put, $"/api/my-workflow-opinions/{agreeId}", Opinion("Please attach the invoice"), alice)));
        var (updated, changed) = await SendAsync(server, HttpMethod.Put, $"/api/my-workflow-opinions/{agreeId}", Opinion(" Agreed, go ahead ", 0), alice);
        Assert.Equal((HttpStatusCode.OK, "Agreed, go ahead", 0), (updated, changed.GetProperty("content").GetString(), changed.GetProperty("sort").GetInt32()));
        var (_, notMine) = await SendAsync(server, HttpMethod.Delete, $"/api/my-workflow-opinions?ids={agreeId}", null, tokens["bob"]);
        Assert.Equal("WORKFLOW_NOTFOUND_131", Assert.Single(notMine.GetProperty("failed").EnumerateArray()).GetProperty("code").GetString());

        // 每人至多 50 条，删掉一条即可再存
        for (var i = 0; i < 48; i++)
        {
            Assert.Equal(HttpStatusCode.Created, (await CreateAsync($"Opinion {i}", alice)).Status);
        }

        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_133"), Code(await CreateAsync("One too many", alice)));
        var (_, deleted) = await SendAsync(server, HttpMethod.Delete, $"/api/my-workflow-opinions?ids={agreeId}", null, alice);
        Assert.Equal(agreeId, Assert.Single(deleted.GetProperty("succeeded").EnumerateArray()).GetString());
        Assert.Equal(HttpStatusCode.Created, (await CreateAsync("One too many", alice)).Status);
    }

    [Fact]
    public async Task Statistics_CountInstancesAndHandling_PerNodeAndApprover()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob");
        await PublishAsync(server, platform, TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));
        var done = await StartAsync(server, platform, "tests-return", "doc-1");
        var returned = await StartAsync(server, platform, "tests-return", "doc-2");
        await StartAsync(server, platform, "tests-return", "doc-3");

        // alice 办两条，bob 办完一条、退回一条；退回后 alice 又有一条待办
        await CompleteAsync(server, done, tokens["alice"]);
        await CompleteAsync(server, returned, tokens["alice"]);
        await CompleteAsync(server, done, tokens["bob"]);
        var (bobTask, _) = await TaskAsync(server, returned, tokens["bob"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", "{}", tokens["bob"])).Status);

        var now = DateTimeOffset.UtcNow;
        var range = $"from={Uri.EscapeDataString(now.AddHours(-1).ToString("O"))}&to={Uri.EscapeDataString(now.AddHours(1).ToString("O"))}";
        var (status, stats) = await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances:statistics?{range}", null, platform);
        Assert.True(status == HttpStatusCode.OK, stats.ToString());
        var summary = stats.GetProperty("summary");
        Assert.Equal((3, 1, 2, 0, 0, 4, 2), (summary.GetProperty("started").GetInt64(), summary.GetProperty("completed").GetInt64(), summary.GetProperty("running").GetInt64(), summary.GetProperty("canceled").GetInt64(), summary.GetProperty("faulted").GetInt64(), summary.GetProperty("handled").GetInt32(), summary.GetProperty("inProgress").GetInt64()));
        Assert.True(summary.GetProperty("averageSeconds").GetInt64() >= 0);

        // 节点：两步各办两次，第二步里有一次退回；记了到达时间的都算用时
        var nodes = stats.GetProperty("nodes").EnumerateArray().ToDictionary(static n => n.GetProperty("nodeId").GetString()!);
        Assert.Equal(["first", "second"], nodes.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(("tests-return", "First review", 2, 0), (nodes["first"].GetProperty("definitionName").GetString(), nodes["first"].GetProperty("nodeName").GetString(), nodes["first"].GetProperty("handled").GetInt32(), nodes["first"].GetProperty("returned").GetInt32()));
        Assert.Equal(("Second review", 2, 1), (nodes["second"].GetProperty("nodeName").GetString(), nodes["second"].GetProperty("handled").GetInt32(), nodes["second"].GetProperty("returned").GetInt32()));
        Assert.All(nodes.Values, static n => Assert.True(n.GetProperty("maxSeconds").GetInt64() >= n.GetProperty("averageSeconds").GetInt64()));

        // 审批人：带名字，各办两次
        var approvers = stats.GetProperty("approvers").EnumerateArray().ToDictionary(static a => a.GetProperty("userName").GetString()!);
        Assert.Equal(["alice", "bob"], approvers.Keys.Order(StringComparer.Ordinal));
        Assert.Equal((ids["alice"], "Alice", 2, 0), (approvers["alice"].GetProperty("userId").GetString(), approvers["alice"].GetProperty("displayName").GetString(), approvers["alice"].GetProperty("handled").GetInt32(), approvers["alice"].GetProperty("returned").GetInt32()));
        Assert.Equal((2, 1), (approvers["bob"].GetProperty("handled").GetInt32(), approvers["bob"].GetProperty("returned").GetInt32()));

        // 只看一个流程：别的流程什么都没有；在办的也按流程过滤，且不看范围
        var (_, other) = await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances:statistics?{range}&definitionName=tests-other", null, platform);
        Assert.Equal((0, 0, 0), (other.GetProperty("summary").GetProperty("started").GetInt64(), other.GetProperty("summary").GetProperty("handled").GetInt32(), other.GetProperty("summary").GetProperty("inProgress").GetInt64()));
        var later = $"from={Uri.EscapeDataString(now.AddHours(1).ToString("O"))}&to={Uri.EscapeDataString(now.AddHours(2).ToString("O"))}&definitionName=tests-return";
        var (_, empty) = await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances:statistics?{later}", null, platform);
        Assert.Equal((0, 0, 2), (empty.GetProperty("summary").GetProperty("started").GetInt64(), empty.GetProperty("summary").GetProperty("handled").GetInt32(), empty.GetProperty("summary").GetProperty("inProgress").GetInt64()));
        Assert.Empty(other.GetProperty("nodes").EnumerateArray());

        // 范围不对：止不晚于起、超过 366 天
        var backwards = $"from={Uri.EscapeDataString(now.ToString("O"))}&to={Uri.EscapeDataString(now.ToString("O"))}";
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_139"), Code(await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances:statistics?{backwards}", null, platform)));
        var tooLong = $"from={Uri.EscapeDataString(now.AddDays(-367).ToString("O"))}&to={Uri.EscapeDataString(now.ToString("O"))}";
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_139"), Code(await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances:statistics?{tooLong}", null, platform)));

        // 分区：租户一侧看不到平台的流程与办理；没有实例读权限的用户不能看
        var (_, tenantStats) = await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances:statistics?{range}", null, tenant);
        Assert.Equal((0, 0, 0), (tenantStats.GetProperty("summary").GetProperty("started").GetInt64(), tenantStats.GetProperty("summary").GetProperty("handled").GetInt32(), tenantStats.GetProperty("summary").GetProperty("inProgress").GetInt64()));
        Assert.Empty(tenantStats.GetProperty("approvers").EnumerateArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Get, $"/api/workflow-instances:statistics?{range}", null, tokens["alice"])).Status);
    }

    [Fact]
    public async Task TaskEvents_AreRelayedAsPublicEvents_WithTheActorAndComment()
    {
        var received = new ConcurrentQueue<MessageDelivery>();
        var (server, platform, _) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddSingleton(received);
            foreach (var topic in _taskTopics)
            {
                builder.Services.AddMessageHandler<RecordingHandler>(topic);
            }
        });
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol");
        var (_, me) = await SendAsync(server, HttpMethod.Get, "/api/auth:me", null, platform);
        var admin = me.GetProperty("user").GetProperty("id").GetString();
        await PublishAsync(server, platform, TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));
        var instance = await StartAsync(server, platform, "tests-return", "doc-9");

        // alice 转给 carol，carol 同意；发起人催 bob，bob 退回到第一步
        var (aliceTask, _) = await TaskAsync(server, instance, tokens["alice"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{aliceTask}:transfer", Json(new { targetUserId = ids["carol"], comment = "carol please" }), tokens["alice"])).Status);
        var (carolTask, _) = await TaskAsync(server, instance, tokens["carol"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{carolTask}:complete", """{"outcome":"approved","comment":"looks fine"}""", tokens["carol"])).Status);
        var (bobTask, _) = await TaskAsync(server, instance, tokens["bob"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/approvals/{instance}:urge", Json(new { comment = "please hurry" }), platform)).Status);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", Json(new { comment = "fix the amount" }), tokens["bob"])).Status);

        // 各主题各自一条队列，主题之间不保证先后：全部等到再断言
        List<(string Topic, JsonElement Data, MessageEnvelope Envelope)> Of(string topic)
            => [.. received.Where(d => d.Topic == topic).Select(static d => (d.Topic, JsonElement.Parse(d.Envelope.Data.Span), d.Envelope)).Where(e => e.Item2.GetProperty("instanceId").GetString() == instance)];
        await EventuallyAsync(() => Task.FromResult(Of(Topics.WorkflowTaskCreated).Count == 3 && Of(Topics.WorkflowTaskTransferred).Count == 1 && Of(Topics.WorkflowTaskCompleted).Count == 1 && Of(Topics.WorkflowTaskUrged).Count == 1 && Of(Topics.WorkflowTaskReturned).Count == 1));

        static string? Text(JsonElement data, string name) => data.GetProperty(name).ValueKind == JsonValueKind.Null ? null : data.GetProperty(name).GetString();

        // 到达：alice 在第一步、bob 在第二步、退回后 alice 又在第一步；带定义、标题与关联 ID，没有操作人
        var created = Of(Topics.WorkflowTaskCreated).Select(static e => e.Data).ToList();
        Assert.Equal([("first", ids["alice"]), ("first", ids["alice"]), ("second", ids["bob"])], created.Select(d => (Text(d, "nodeId")!, Text(d, "assigneeId")!)).Order());
        Assert.All(created, static d => Assert.Equal(("tests-return", "tests-return doc-9", "doc-9", (string?)null), (Text(d, "definitionName"), Text(d, "title"), Text(d, "correlationId"), Text(d, "actorId"))));
        var (_, arrived, envelope) = Of(Topics.WorkflowTaskCreated).First(e => Text(e.Data, "taskId") == aliceTask);
        Assert.Equal((Topics.WorkflowTaskCreated, aliceTask), (envelope.Type, envelope.Subject));
        Assert.Equal("first", Text(arrived, "nodeId"));

        // 转办：受理人是转给的人、操作人是转出的人
        var transferred = Of(Topics.WorkflowTaskTransferred).Single().Data;
        Assert.Equal((aliceTask, ids["carol"], ids["alice"], "carol please"), (Text(transferred, "taskId"), Text(transferred, "assigneeId"), Text(transferred, "actorId"), Text(transferred, "comment")));

        // 办理：结论与意见
        var completed = Of(Topics.WorkflowTaskCompleted).Single().Data;
        Assert.Equal((carolTask, "first", ids["carol"], "approved", "looks fine"), (Text(completed, "taskId"), Text(completed, "nodeId"), Text(completed, "actorId"), Text(completed, "outcome"), Text(completed, "comment")));

        // 催办：操作人是催办人，意见是催办的话
        var urged = Of(Topics.WorkflowTaskUrged).Single().Data;
        Assert.Equal((bobTask, ids["bob"], admin, "please hurry"), (Text(urged, "taskId"), Text(urged, "assigneeId"), Text(urged, "actorId"), Text(urged, "comment")));

        // 退回：节点是退回到的那个
        var returned = Of(Topics.WorkflowTaskReturned).Single().Data;
        Assert.Equal((bobTask, "first", ids["bob"], "fix the amount"), (Text(returned, "taskId"), Text(returned, "nodeId"), Text(returned, "actorId"), Text(returned, "comment")));

        // 平台一侧的实例：信封不带租户
        Assert.All(received, static d => Assert.False(d.Envelope.Extensions.ContainsKey(EnvelopeExtensions.Tenant)));
    }

    [Fact]
    public async Task ReturnToStarter_WaitsForTheStarterToResubmit()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddWorkflowBusiness<VetoingBusiness>());
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol");
        await PublishAsync(server, platform, TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal));
        var instance = await StartAsync(server, platform, "tests-return", "doc-1");
        await CompleteAsync(server, instance, tokens["alice"]);

        // 有发起人的流程可以退回给发起人；不能同时指定节点，只有受理人能退回
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, tokens["bob"]);
        var bobTask = detail.GetProperty("task").GetProperty("taskId").GetString()!;
        Assert.True(detail.GetProperty("task").GetProperty("canReturnToStarter").GetBoolean());
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", Json(new { toStarter = true, targetNodeId = "first" }), tokens["bob"])));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", Json(new { toStarter = true }), tokens["carol"])));
        var (returned, after) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{bobTask}:return", Json(new { toStarter = true, comment = "attach the invoice" }), tokens["bob"]);
        Assert.Equal((HttpStatusCode.OK, "Running"), (returned, after.GetProperty("instanceStatus").GetString()));
        Assert.Empty(await ListAsync(server, "tasks", tokens["bob"]));
        Assert.Empty(await ListAsync(server, "tasks", tokens["alice"]));

        // 发起人收到一条重新提交的待办与通知：不给结论、退回目标与减签，办理与转办都不行
        var resubmit = Assert.Single(await ListAsync(server, "tasks", platform));
        var resubmitTask = resubmit.GetProperty("id").GetString()!;
        Assert.Equal((true, "Starter"), (resubmit.GetProperty("resubmit").GetBoolean(), resubmit.GetProperty("nodeName").GetString()));
        (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var pending = detail.GetProperty("task");
        Assert.Equal((resubmitTask, "Starter", true, false), (pending.GetProperty("taskId").GetString(), pending.GetProperty("nodeName").GetString(), pending.GetProperty("resubmit").GetBoolean(), pending.GetProperty("canReturnToStarter").GetBoolean()));
        var waiting = detail.GetProperty("timeline").EnumerateArray().Last();
        Assert.Equal(("Pending", "Starter"), (waiting.GetProperty("kind").GetString(), waiting.GetProperty("nodeName").GetString()));
        Assert.Empty(pending.GetProperty("allowedOutcomes").EnumerateArray());
        Assert.Empty(pending.GetProperty("returnTargets").EnumerateArray());
        Assert.Empty(pending.GetProperty("removableAssignees").EnumerateArray());
        await EventuallyAsync(async () => (await WorkflowInboxAsync(server, platform)).Any(static i => i.GetProperty("title").GetString()!.StartsWith("Returned to you", StringComparison.Ordinal)));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{resubmitTask}:complete", """{"outcome":"approved"}""", platform)));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{resubmitTask}:transfer", Json(new { targetUserId = ids["carol"] }), platform)));

        // 别人（含租户一侧）不能替发起人重新提交；普通待办不能重新提交
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{resubmitTask}:resubmit", "{}", tokens["bob"])));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{resubmitTask}:resubmit", "{}", tenant)));

        // 重新提交：从第一步重新走，第一步的待办不能再重新提交
        var (resubmitted, body) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{resubmitTask}:resubmit", Json(new { comment = "invoice attached" }), platform);
        Assert.Equal((HttpStatusCode.OK, "Running"), (resubmitted, body.GetProperty("instanceStatus").GetString()));
        var again = Assert.Single(await ListAsync(server, "tasks", tokens["alice"]));
        Assert.Equal(("first", false), (again.GetProperty("nodeId").GetString(), again.GetProperty("resubmit").GetBoolean()));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{again.GetProperty("id").GetString()}:resubmit", "{}", tokens["alice"])));

        // 轨迹：退回的目标是发起人，之后是重新提交
        (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var timeline = detail.GetProperty("timeline").EnumerateArray().ToList();
        Assert.Equal(["Started", "Completed", "Returned", "Resubmitted", "Pending"], timeline.Select(static t => t.GetProperty("kind").GetString()).ToList());
        Assert.Equal(("Bob", "Starter", "attach the invoice"), (timeline[2].GetProperty("userName").GetString(), timeline[2].GetProperty("targetNodeName").GetString(), timeline[2].GetProperty("comment").GetString()));
        Assert.Equal(("Starter", "invoice attached"), (timeline[3].GetProperty("nodeName").GetString(), timeline[3].GetProperty("comment").GetString()));

        // 审批业务不许重新提交的单据：待办留着
        var frozen = await StartAsync(server, platform, "tests-return", VetoingBusiness.Frozen);
        await CompleteAsync(server, frozen, tokens["alice"]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{(await TaskAsync(server, frozen, tokens["bob"])).TaskId}:return", Json(new { toStarter = true }), tokens["bob"])).Status);
        var frozenTask = Assert.Single(await ListAsync(server, "tasks", platform)).GetProperty("id").GetString();
        Assert.Equal((HttpStatusCode.Conflict, "TESTS_CONFLICT_001"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{frozenTask}:resubmit", "{}", platform)));
        Assert.Single(await ListAsync(server, "tasks", platform));
    }

    [Fact]
    public async Task RemoveAssignees_DropsOnlyAssigneesWhoHaveNotActed()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: static builder => builder.Services.AddWorkflowBusiness<VetoingBusiness>());
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol", "dave");
        string Sign(string name, string policy) => Countersign.Replace("NAME", name, StringComparison.Ordinal).Replace("POLICY", policy, StringComparison.Ordinal)
            .Replace("ALICE", ids["alice"], StringComparison.Ordinal).Replace("BOB", ids["bob"], StringComparison.Ordinal).Replace("CAROL", ids["carol"], StringComparison.Ordinal);
        await PublishAsync(server, platform, Sign("tests-return", "All"));
        await PublishAsync(server, platform, Sign("tests-sequential", "Sequential"));
        string Remove(params string[] userIds) => Json(new { userIds, comment = "not needed" });
        async Task<(string TaskId, List<string> Removable)> RemovableAsync(string instance, string token)
        {
            var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, token);
            var task = detail.GetProperty("task");
            return (task.GetProperty("taskId").GetString()!, [.. task.GetProperty("removableAssignees").EnumerateArray().Select(static a => a.GetProperty("userName").GetString()!)]);
        }

        // 会签：可以减掉的是还没办理的别人；只有受理人能减签，自己与不是这个节点的人减不了
        var all = await StartAsync(server, platform, "tests-return", "doc-1");
        var (aliceTask, removable) = await RemovableAsync(all, tokens["alice"]);
        Assert.Equal(["Bob", "Carol"], removable);
        var path = $"/api/tasks/{aliceTask}:remove-assignees";
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, path, Remove(ids["bob"]), tokens["dave"])));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_103"), Code(await SendAsync(server, HttpMethod.Post, path, Remove(ids["bob"]), tenant)));
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(server, HttpMethod.Post, path, """{"userIds":[]}""", tokens["alice"])).Status);
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, path, Remove(ids["alice"]), tokens["alice"])));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, path, Remove(ids["dave"]), tokens["alice"])));

        // carol 办理过后不能再减；减掉 bob：bob 的待办撤下，alice 同意后会签通过
        await CompleteAsync(server, all, tokens["carol"]);
        Assert.Equal(["Bob"], (await RemovableAsync(all, tokens["alice"])).Removable);
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, path, Remove(ids["carol"]), tokens["alice"])));
        var (removed, result) = await SendAsync(server, HttpMethod.Post, path, Remove(ids["bob"]), tokens["alice"]);
        Assert.Equal((HttpStatusCode.OK, "Running"), (removed, result.GetProperty("instanceStatus").GetString()));
        Assert.Empty(await ListAsync(server, "tasks", tokens["bob"]));
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{all}", null, platform);
        var step = Assert.Single(detail.GetProperty("timeline").EnumerateArray(), static t => t.GetProperty("kind").GetString() == "RemovedAssignees");
        Assert.Equal(("Alice", "not needed", "Bob"), (step.GetProperty("userName").GetString(), step.GetProperty("comment").GetString(), Assert.Single(step.GetProperty("targetUserNames").EnumerateArray()).GetString()));
        Assert.Contains(await ListAsync(server, "approvals", tokens["alice"], suffix: "list-done"), static d => d.GetProperty("action").GetString() == "RemovedAssignees");
        var (_, last) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{aliceTask}:complete", """{"outcome":"approved"}""", tokens["alice"]);
        Assert.Equal("Completed", last.GetProperty("instanceStatus").GetString());

        // 依次审批：只能减还没轮到的人，轮到的人前面办过的也减不了
        var sequential = await StartAsync(server, platform, "tests-sequential", null);
        var (first, queued) = await RemovableAsync(sequential, tokens["alice"]);
        Assert.Equal(["Bob", "Carol"], queued);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, $"/api/tasks/{first}:remove-assignees", Remove(ids["carol"]), tokens["alice"])).Status);
        await CompleteAsync(server, sequential, tokens["alice"]);
        var (second, none) = await RemovableAsync(sequential, tokens["bob"]);
        Assert.Empty(none);
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{second}:remove-assignees", Remove(ids["alice"]), tokens["bob"])));
        var (_, done) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{second}:complete", """{"outcome":"approved"}""", tokens["bob"]);
        Assert.Equal("Completed", done.GetProperty("instanceStatus").GetString());
        Assert.Empty(await ListAsync(server, "tasks", tokens["carol"]));

        // 审批业务不许减签的单据：人都还在
        var frozen = await StartAsync(server, platform, "tests-return", VetoingBusiness.Frozen);
        var (frozenTask, _) = await RemovableAsync(frozen, tokens["alice"]);
        Assert.Equal((HttpStatusCode.Conflict, "TESTS_CONFLICT_001"), Code(await SendAsync(server, HttpMethod.Post, $"/api/tasks/{frozenTask}:remove-assignees", Remove(ids["bob"]), tokens["alice"])));
        Assert.Single(await ListAsync(server, "tasks", tokens["bob"]));
    }

    [Fact]
    public async Task Revoke_TakesBackTheLatestVote_UntilTheNextStepActs()
    {
        var received = new ConcurrentQueue<MessageDelivery>();
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddWorkflowBusiness<VetoingBusiness>();
            builder.Services.AddSingleton(received);
            builder.Services.AddMessageHandler<RecordingHandler>(Topics.WorkflowTaskRevoked);
            builder.Services.AddMessageHandler<RecordingHandler>(Topics.WorkflowTaskRemoved);
        });
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob", "carol");

        // 第二步会签：bob 与 carol 都同意才通过
        await PublishAsync(server, platform, TwoSteps.Replace("""["SECOND"] }] }""", """["SECOND", "THIRD"] }], "CompletionPolicy": "All" }""", StringComparison.Ordinal)
            .Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal).Replace("THIRD", ids["carol"], StringComparison.Ordinal));
        var instance = await StartAsync(server, platform, "tests-return", "doc-1");
        var path = $"/api/approvals/{instance}:revoke";
        async Task<bool> CanRevokeAsync(string token) => (await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, token)).Body.GetProperty("canRevoke").GetBoolean();

        // 没办理过的没有可撤销的；租户一侧看不到这个流程
        Assert.False(await CanRevokeAsync(tokens["alice"]));
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_136"), Code(await SendAsync(server, HttpMethod.Post, path, "{}", tokens["alice"])));
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_102"), Code(await SendAsync(server, HttpMethod.Post, path, "{}", tenant)));

        // alice 同意后、第二步还没人办理：撤销后第二步的待办撤下，alice 重新拿到第一步，不能再撤
        await CompleteAsync(server, instance, tokens["alice"]);
        Assert.True(await CanRevokeAsync(tokens["alice"]));
        var (revoked, result) = await SendAsync(server, HttpMethod.Post, path, Json(new { comment = "wrong amount" }), tokens["alice"]);
        Assert.Equal((HttpStatusCode.OK, "Running"), (revoked, result.GetProperty("instanceStatus").GetString()));
        Assert.Empty(await ListAsync(server, "tasks", tokens["bob"]));
        Assert.Empty(await ListAsync(server, "tasks", tokens["carol"]));
        Assert.Equal("first", Assert.Single(await ListAsync(server, "tasks", tokens["alice"])).GetProperty("nodeId").GetString());
        Assert.False(await CanRevokeAsync(tokens["alice"]));
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_136"), Code(await SendAsync(server, HttpMethod.Post, path, "{}", tokens["alice"])));

        // bob 在第二步同意后 alice 不能再撤；会签还在等 carol 时 bob 能收回自己这一票
        await CompleteAsync(server, instance, tokens["alice"]);
        await CompleteAsync(server, instance, tokens["bob"]);
        Assert.False(await CanRevokeAsync(tokens["alice"]));
        Assert.Equal((HttpStatusCode.Conflict, "WORKFLOW_CONFLICT_136"), Code(await SendAsync(server, HttpMethod.Post, path, "{}", tokens["alice"])));
        Assert.True(await CanRevokeAsync(tokens["bob"]));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(server, HttpMethod.Post, path, "{}", tokens["bob"])).Status);
        Assert.Equal("second", Assert.Single(await ListAsync(server, "tasks", tokens["bob"])).GetProperty("nodeId").GetString());
        Assert.Single(await ListAsync(server, "tasks", tokens["carol"]));

        // 轨迹与「我已审批」：撤销带撤掉的那一票
        var (_, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, platform);
        var steps = detail.GetProperty("timeline").EnumerateArray().Where(static t => t.GetProperty("kind").GetString() == "Revoked").ToList();
        Assert.Equal([("Alice", "First review", "approved", "wrong amount"), ("Bob", "Second review", "approved", null)], steps.Select(static t => (t.GetProperty("userName").GetString(), t.GetProperty("nodeName").GetString(), t.GetProperty("outcome").GetString(), t.GetProperty("comment").GetString())).ToList());
        Assert.Contains(await ListAsync(server, "approvals", tokens["alice"], suffix: "list-done"), static d => d.GetProperty("action").GetString() == "Revoked" && d.GetProperty("outcome").GetString() == "approved");

        // 公开事件：两次撤销，撤销第一步时撤下 bob 与 carol 的待办
        List<JsonElement> Of(string topic) => [.. received.Where(d => d.Topic == topic).Select(static d => JsonElement.Parse(d.Envelope.Data.Span))];
        await EventuallyAsync(() => Task.FromResult(Of(Topics.WorkflowTaskRevoked).Count == 2 && Of(Topics.WorkflowTaskRemoved).Count == 2));
        Assert.Equal([(ids["alice"], "first", "wrong amount"), (ids["bob"], "second", null)], Of(Topics.WorkflowTaskRevoked).Select(static d => (d.GetProperty("actorId").GetString()!, d.GetProperty("nodeId").GetString()!, d.GetProperty("comment").GetString())).OrderBy(static e => e.Item2, StringComparer.Ordinal).ToList());
        Assert.Equal(new[] { ids["bob"], ids["carol"] }.Order(StringComparer.Ordinal), Of(Topics.WorkflowTaskRemoved).Select(static d => d.GetProperty("assigneeId").GetString()!).Order(StringComparer.Ordinal));

        // 审批业务不许撤销的单据：下一步的待办留着
        var frozen = await StartAsync(server, platform, "tests-return", VetoingBusiness.Frozen);
        await CompleteAsync(server, frozen, tokens["alice"]);
        Assert.Equal((HttpStatusCode.Conflict, "TESTS_CONFLICT_001"), Code(await SendAsync(server, HttpMethod.Post, $"/api/approvals/{frozen}:revoke", "{}", tokens["alice"])));
        Assert.Equal(2, (await ListAsync(server, "tasks", tokens["bob"])).Count);
    }

    [Fact]
    public async Task Simulate_WalksTheDefinition_WithoutStartingAnInstance()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var (ids, tokens) = await UsersAsync(server, platform, "alice", "bob");
        var document = TwoSteps.Replace("FIRST", ids["alice"], StringComparison.Ordinal).Replace("SECOND", ids["bob"], StringComparison.Ordinal);
        var path = $"/api/workflow-definitions/{await PublishAsync(server, platform, document)}:simulate";
        static List<string> Nodes(JsonElement run) => [.. run.GetProperty("steps").EnumerateArray().Select(static s => s.GetProperty("nodeId").GetString()!)];

        // 没给结论的审批节点按同意：两步各解析出受理人，走到「通过」
        var (status, run) = await SendAsync(server, HttpMethod.Post, path, "{}", platform);
        Assert.True(status == HttpStatusCode.OK, run.ToString());
        Assert.Equal(("Completed", "approved"), (run.GetProperty("end").GetString(), run.GetProperty("outcome").GetString()));
        Assert.Equal(["start", "first", "second", "approved"], Nodes(run));
        var first = run.GetProperty("steps")[1];
        Assert.Equal(("First review", "UserTask", "approved", true), (first.GetProperty("nodeName").GetString(), first.GetProperty("activityType").GetString(), first.GetProperty("outcome").GetString(), first.GetProperty("simulated").GetBoolean()));
        var assignee = Assert.Single(first.GetProperty("assignees").EnumerateArray());
        Assert.Equal((ids["alice"], "Alice"), (assignee.GetProperty("userId").GetString(), assignee.GetProperty("name").GetString()));

        // 假定第一步驳回；结论要在节点允许的范围里
        (_, run) = await SendAsync(server, HttpMethod.Post, path, Json(new { outcomes = new[] { new { nodeId = "first", outcome = "rejected" } } }), platform);
        Assert.Equal(("Completed", "rejected"), (run.GetProperty("end").GetString(), run.GetProperty("outcome").GetString()));
        Assert.Equal(["start", "first", "rejected"], Nodes(run));
        Assert.Equal((HttpStatusCode.BadRequest, "WORKFLOW_VALIDATION_002"), Code(await SendAsync(server, HttpMethod.Post, path, Json(new { outcomes = new[] { new { nodeId = "first", outcome = "maybe" } } }), platform)));

        // 推演设计器里还没保存的内容
        (_, run) = await SendAsync(server, HttpMethod.Post, path, Json(new { document = TwoSteps.Replace("FIRST", ids["bob"], StringComparison.Ordinal).Replace("SECOND", ids["alice"], StringComparison.Ordinal) }), platform);
        Assert.Equal("Bob", Assert.Single(run.GetProperty("steps")[1].GetProperty("assignees").EnumerateArray()).GetProperty("name").GetString());

        // 不发起流程；要定义的读权限，租户一侧看不到平台的定义
        Assert.Empty(await ListAsync(server, "tasks", tokens["alice"]));
        Assert.Empty(await ListAsync(server, "tasks", tokens["bob"]));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(server, HttpMethod.Post, path, "{}", tokens["alice"])).Status);
        Assert.Equal((HttpStatusCode.NotFound, "WORKFLOW_NOTFOUND_101"), Code(await SendAsync(server, HttpMethod.Post, path, "{}", tenant)));
    }

    private static async Task<(Dictionary<string, string> Ids, Dictionary<string, string> Tokens)> UsersAsync(BasicAppTestServer server, string platform, params string[] names)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        var tokens = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            var (created, user) = await SendAsync(server, HttpMethod.Post, "/api/users", $$"""{"userName":"{{name}}","displayName":"{{char.ToUpperInvariant(name[0]) + name[1..]}}","password":"Pass@123456"}""", platform);
            Assert.Equal(HttpStatusCode.Created, created);
            ids[name] = user.GetProperty("id").GetString()!;
            tokens[name] = (await AuthFlowTests.LoginAsync(server, name, "Pass@123456")).GetProperty("accessToken").GetString()!;
        }

        return (ids, tokens);
    }

    private static async Task<string> PublishAsync(BasicAppTestServer server, string token, string document)
    {
        var (drafted, draft) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document }), token);
        Assert.True(drafted == HttpStatusCode.Created, draft.ToString());
        var id = draft.GetProperty("id").GetString()!;
        var (published, body) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{id}:publish", "{}", token);
        Assert.True(published == HttpStatusCode.OK, body.ToString());
        return id;
    }

    private static async Task<string> StartAsync(BasicAppTestServer server, string token, string name, string? correlationId)
    {
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name, displayName = $"{name} {correlationId}", correlationId }), token);
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        return instance.GetProperty("id").GetString()!;
    }

    /// <summary>
    /// 从发起中心填表发起绑定了表单的流程
    /// </summary>
    private static async Task<string> LaunchAsync(BasicAppTestServer server, string token, string name, string data)
    {
        var version = (await SendAsync(server, HttpMethod.Get, $"/api/workflow-launches:get-form?name={name}", null, token)).Body.GetProperty("version").GetInt32();
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-launches:start", Json(new { name, version, data }), token);
        Assert.True(started == HttpStatusCode.OK, instance.ToString());
        return instance.GetProperty("id").GetString()!;
    }

    /// <summary>
    /// 调用方在这个实例里的待办与可退回的节点
    /// </summary>
    private static async Task<(string TaskId, List<(string NodeId, string NodeName)> Targets)> TaskAsync(BasicAppTestServer server, string instance, string token)
    {
        var (status, detail) = await SendAsync(server, HttpMethod.Get, $"/api/approvals/{instance}", null, token);
        Assert.True(status == HttpStatusCode.OK, detail.ToString());
        var task = detail.GetProperty("task");
        Assert.Equal(JsonValueKind.Object, task.ValueKind);
        return (task.GetProperty("taskId").GetString()!, task.GetProperty("returnTargets").EnumerateArray().Select(static t => (t.GetProperty("nodeId").GetString()!, t.GetProperty("nodeName").GetString()!)).ToList());
    }

    private static async Task CompleteAsync(BasicAppTestServer server, string instance, string token)
    {
        var (taskId, _) = await TaskAsync(server, instance, token);
        var (status, body) = await SendAsync(server, HttpMethod.Post, $"/api/tasks/{taskId}:complete", """{"outcome":"approved"}""", token);
        Assert.True(status == HttpStatusCode.OK, body.ToString());
    }

    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("The condition was not met in time.");
    }

    /// <summary>
    /// 收件箱里审批中心的通知（不含登录提醒等）
    /// </summary>
    private static async Task<List<JsonElement>> WorkflowInboxAsync(BasicAppTestServer server, string token)
        => [.. (await ListAsync(server, "inbox", token)).Where(static i => i.GetProperty("link").GetString()?.StartsWith("/workflow/", StringComparison.Ordinal) == true)];

    private static (HttpStatusCode Status, string? Code) Code((HttpStatusCode Status, JsonElement Body) response)
        => (response.Status, response.Body.ValueKind == JsonValueKind.Object && response.Body.TryGetProperty("code", out var code) ? code.GetString() : null);

    private static string Json<T>(T value) => JsonSerializer.Serialize(value);

    private static async Task<(HttpStatusCode Status, JsonElement Body)> SendAsync(BasicAppTestServer server, HttpMethod method, string path, string? body, string token)
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(method, path, body, token));
        return (response.StatusCode, json);
    }

    private static async Task<List<JsonElement>> ListAsync(BasicAppTestServer server, string resource, string token, string body = """{"page":{"index":1,"size":50}}""", string suffix = "list")
    {
        var (response, json) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, $"/api/{resource}:{suffix}", body, token));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return json.GetProperty("items").EnumerateArray().ToList();
    }

    /// <summary>
    /// 按单据拒绝改动与办理的审批业务
    /// </summary>
    /// <remarks>
    /// 单据 <see cref="Vetoed"/> 不许退回、转办、改派与跳转，单据 <see cref="Frozen"/> 不许减签、撤销与重新提交，单据 <see cref="Refused"/> 不许办理
    /// </remarks>
    private sealed class VetoingBusiness : IWorkflowBusinessHandler
    {
        public const string Vetoed = "veto";

        public const string Frozen = "freeze";

        public const string Refused = "refuse";

        public WorkflowBusinessDescriptor Descriptor { get; } = new("tests-return", "tests.return.name", "tests/form/index", [], [], null);

        public ValueTask<Result> OnTaskCompletingAsync(WorkflowBusinessTask task, InvocationContext context)
            => ValueTask.FromResult(task.BusinessId == Refused ? Result.Failure(Error.Denied("TESTS_DENIED_001", "tests.refused")) : Result.Success());

        public ValueTask<Result> OnChangingAsync(WorkflowBusinessChange change, InvocationContext context)
        {
            var vetoed = change.BusinessId switch
            {
                Vetoed => change.Kind is WorkflowBusinessChangeKind.Return or WorkflowBusinessChangeKind.Transfer or WorkflowBusinessChangeKind.Reassign or WorkflowBusinessChangeKind.Jump,
                Frozen => change.Kind is WorkflowBusinessChangeKind.RemoveAssignees or WorkflowBusinessChangeKind.Revoke or WorkflowBusinessChangeKind.Resubmit,
                _ => false,
            };
            return ValueTask.FromResult(vetoed ? Result.Failure(Error.Conflict("TESTS_CONFLICT_001", "tests.locked")) : Result.Success());
        }

        public ValueTask<Result> OnOutcomeAsync(WorkflowBusinessOutcome outcome, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result> OnAbortedAsync(WorkflowBusinessAborted aborted, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result<string>> GetFormDataAsync(string businessId, InvocationContext context) => ValueTask.FromResult(Result.Success("{}"));
    }

    /// <summary>
    /// 把收到的消息记进共享队列的测试处理器
    /// </summary>
    private sealed class RecordingHandler(ConcurrentQueue<MessageDelivery> received) : IMessageHandler
    {
        /// <inheritdoc />
        public ValueTask<Result> HandleAsync(MessageDelivery delivery, InvocationContext context)
        {
            received.Enqueue(delivery);
            return ValueTask.FromResult(Result.Success());
        }
    }
}
