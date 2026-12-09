// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Workflow;
using XiHan.BasicApp.Integration.Tests.Infrastructure;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 待办的审批动作：退回、催办、审批代理，以及管理员的改派与跳转
/// </summary>
/// <remarks>
/// 退回到上一步与指定节点：可退回的节点、参与关系与分区、审批业务的改动前校验、审批记录与轨迹；并行分支里退回整段并行重来，汇合不会等不齐
/// 催办的冷却与通知；审批代理的校验、只管本人与分区，生效期间新到的待办转给代理人、代理不接力、业务不许转办时留在原处
/// 改派与跳转要实例的执行权限、只在本侧，目标的校验、审批记录与轨迹、不进「我已审批」，审批业务的改动前校验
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

    private static async Task PublishAsync(BasicAppTestServer server, string token, string document)
    {
        var (drafted, draft) = await SendAsync(server, HttpMethod.Post, "/api/workflow-definitions", Json(new { document }), token);
        Assert.True(drafted == HttpStatusCode.Created, draft.ToString());
        var (published, body) = await SendAsync(server, HttpMethod.Post, $"/api/workflow-definitions/{draft.GetProperty("id").GetString()}:publish", "{}", token);
        Assert.True(published == HttpStatusCode.OK, body.ToString());
    }

    private static async Task<string> StartAsync(BasicAppTestServer server, string token, string name, string? correlationId)
    {
        var (started, instance) = await SendAsync(server, HttpMethod.Post, "/api/workflow-instances:start", Json(new { name, displayName = $"{name} {correlationId}", correlationId }), token);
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
    /// 单据 <see cref="Vetoed"/> 不许退回、转办、改派与跳转的审批业务
    /// </summary>
    private sealed class VetoingBusiness : IWorkflowBusinessHandler
    {
        public const string Vetoed = "veto";

        public WorkflowBusinessDescriptor Descriptor { get; } = new("tests-return", "tests.return.name", "tests/form/index", [], [], null);

        public ValueTask<Result> OnTaskCompletingAsync(WorkflowBusinessTask task, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result> OnChangingAsync(WorkflowBusinessChange change, InvocationContext context)
            => ValueTask.FromResult(change.Kind is WorkflowBusinessChangeKind.Return or WorkflowBusinessChangeKind.Transfer or WorkflowBusinessChangeKind.Reassign or WorkflowBusinessChangeKind.Jump && change.BusinessId == Vetoed ? Result.Failure(Error.Conflict("TESTS_CONFLICT_001", "tests.locked")) : Result.Success());

        public ValueTask<Result> OnOutcomeAsync(WorkflowBusinessOutcome outcome, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result> OnAbortedAsync(WorkflowBusinessAborted aborted, InvocationContext context) => ValueTask.FromResult(Result.Success());

        public ValueTask<Result<string>> GetFormDataAsync(string businessId, InvocationContext context) => ValueTask.FromResult(Result.Success("{}"));
    }
}
