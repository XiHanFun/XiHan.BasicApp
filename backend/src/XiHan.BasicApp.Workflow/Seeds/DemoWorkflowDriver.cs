// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Seeding;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Workflow.Domain.Entities;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.WorkflowInstances;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Activities;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Seeds;

/// <summary>
/// 演示流程的办理驱动
/// </summary>
/// <remarks>
/// 在一次演示租户调用里以指定的演示成员发起并办理一个实例：引擎调用与审批记录同对应的操作（发起、填表发起、同意、驳回、转办、加签、退回发起人、重新提交、催办、撤销、撤回、改派、跳转、挂起、终止），
/// 只是办理人显式给出、不取调用主体，每一步的时间由 <see cref="DemoWorkflowClock"/> 往前推。第一处失败之后的步骤都不再执行，失败由 <see cref="Error"/> 带出；要发起的定义没有发布（模块关着、定义没建）时整段跳过，什么也不写
/// </remarks>
internal sealed class DemoWorkflowDriver
{
    private readonly InvocationContext _context;

    private readonly IReadOnlyDictionary<string, Guid> _people;

    private readonly IWorkflowEngine _engine;

    private readonly IWorkflowTaskService _tasks;

    private readonly IWorkflowDefinitionCatalog _catalog;

    private readonly WorkflowTaskRecords _records;

    private readonly WorkflowForms _forms;

    private readonly WorkflowBusinessAborts _aborts;

    private readonly string _side;

    private readonly DemoWorkflowClock _clock;

    private readonly IReadOnlyList<double> _hoursAgo;

    private int _step;

    private WorkflowInstance? _instance;

    private bool _started;

    /// <summary>
    /// 构造驱动
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <param name="people">演示成员：登录名到用户 ID</param>
    /// <param name="scenario">演示实例</param>
    private DemoWorkflowDriver(InvocationContext context, IReadOnlyDictionary<string, Guid> people, DemoWorkflowScenario scenario)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _people = people ?? throw new ArgumentNullException(nameof(people));
        CorrelationId = scenario.CorrelationId;
        _hoursAgo = scenario.HoursAgo;
        _clock = new DemoWorkflowClock(context);
        _engine = _clock.Engine();
        _tasks = _clock.Tasks(_engine);
        _catalog = context.Services.GetRequiredService<IWorkflowDefinitionCatalog>();
        _records = _clock.Records();
        _forms = _clock.Forms();
        _aborts = context.Services.GetRequiredService<WorkflowBusinessAborts>();
        _side = SideRows.SideOf(context);
    }

    /// <summary>
    /// 实例的业务键
    /// </summary>
    public string CorrelationId { get; }

    /// <summary>
    /// 第一处失败
    /// </summary>
    public Error? Error { get; private set; }

    /// <summary>
    /// 要发起的定义没有发布，整段跳过
    /// </summary>
    public bool Skipped { get; private set; }

    private bool Stopped => Error is not null || Skipped || (_instance is null && _started);

    private CancellationToken CancellationToken => _context.CancellationToken;

    /// <summary>
    /// 取演示成员
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <returns>登录名到用户 ID，只含在用的账号</returns>
    public static async Task<IReadOnlyDictionary<string, Guid>> PeopleAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var users = await context.Services.GetRequiredService<IUserDirectory>().SearchActiveInSideAsync(WorkflowDemoSeeder.DemoTenantId, null, 200, context.CancellationToken).ConfigureAwait(false);
        return users.ToDictionary(static u => u.UserName, static u => u.Id, StringComparer.Ordinal);
    }

    /// <summary>
    /// 名册里在用的演示成员是否都在
    /// </summary>
    /// <param name="people">演示成员</param>
    /// <returns>都在即真</returns>
    public static bool HasRoster(IReadOnlyDictionary<string, Guid> people)
        => DemoRoster.People.Where(static p => p.State == DemoPersonState.Active).All(p => people.ContainsKey(p.UserName));

    /// <summary>
    /// 已有实例的业务键
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <param name="scenarios">演示实例</param>
    /// <returns>其中已有顶层实例的业务键</returns>
    public static async Task<Result<HashSet<string>>> ExistingAsync(InvocationContext context, IReadOnlyCollection<DemoWorkflowScenario> scenarios)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(scenarios);
        var keys = scenarios.Select(static s => s.CorrelationId).ToList();
        var listed = await context.Services.GetRequiredService<IWorkflowEngine>().ListInstancesAsync(new WorkflowInstanceQuery { CorrelationIds = keys, TopLevelOnly = true, Take = keys.Count * 2 }, context.CancellationToken).ConfigureAwait(false);
        return listed.TryGetValue(out var instances)
            ? instances.Select(static i => i.CorrelationId).OfType<string>().ToHashSet(StringComparer.Ordinal)
            : listed.Error!;
    }

    /// <summary>
    /// 在一次调用里发起并办理一个演示实例
    /// </summary>
    /// <param name="context">演示租户的调用上下文</param>
    /// <param name="people">演示成员</param>
    /// <param name="scenario">演示实例</param>
    /// <returns>第一处失败；跳过也是成功</returns>
    public static async ValueTask<Result> RunAsync(InvocationContext context, IReadOnlyDictionary<string, Guid> people, DemoWorkflowScenario scenario)
    {
        ArgumentNullException.ThrowIfNull(scenario);
        var driver = new DemoWorkflowDriver(context, people, scenario);
        await scenario.RunAsync(driver).ConfigureAwait(false);
        if (!driver.Stopped && driver._step != scenario.HoursAgo.Count)
        {
            throw new InvalidOperationException($"The demo workflow '{scenario.CorrelationId}' has {scenario.HoursAgo.Count} times but took {driver._step} steps.");
        }

        return driver.Error is { } error ? Result.Failure(error) : Result.Success();
    }

    /// <summary>
    /// 发起
    /// </summary>
    /// <param name="name">流程名</param>
    /// <param name="version">版本，空即最新发布的版本</param>
    /// <param name="starter">发起人登录名</param>
    /// <param name="title">实例标题</param>
    /// <param name="variables">流程变量</param>
    public async Task StartAsync(string name, int? version, string starter, string title, JsonObject variables)
    {
        if (await PublishedAsync(name, version).ConfigureAwait(false) is not { } definition)
        {
            return;
        }

        var started = await _engine.StartAsync(new WorkflowStartRequest
        {
            Name = definition.Name,
            Version = definition.Version,
            DisplayName = title,
            Variables = variables,
            CorrelationId = CorrelationId,
            StarterId = User(starter),
        }, CancellationToken).ConfigureAwait(false);
        if (Check(started, out var instance))
        {
            _instance = instance;
        }
    }

    /// <summary>
    /// 在发起中心填表发起绑定表单的流程
    /// </summary>
    /// <remarks>
    /// 同发起中心：按开始节点的字段权限整理表单数据，发起后写表单记录；表单模块关着时跳过
    /// </remarks>
    /// <param name="name">流程名</param>
    /// <param name="starter">发起人登录名</param>
    /// <param name="title">实例标题</param>
    /// <param name="data">表单数据</param>
    public async Task LaunchAsync(string name, string starter, string title, JsonObject data)
    {
        if (Stopped)
        {
            return;
        }

        if (!_forms.Records().TryGetValue(out var records))
        {
            Skipped = true;
            return;
        }

        if (await PublishedAsync(name, null).ConfigureAwait(false) is not { } definition
            || !Check(WorkflowFormDocument.BindingOf(definition), out var bound)
            || !Check(WorkflowFormDocument.StartersOf(definition), out var starters))
        {
            return;
        }

        if (!bound.TryGetValue(out var binding) || !await _forms.AllowsAsync(starters, _people[starter], _context).ConfigureAwait(false))
        {
            Skipped = true;
            return;
        }

        var access = WorkflowFormDocument.StartNode(definition) is { } start ? WorkflowFormDocument.AccessOf(start) : new FormAccess(FormFieldAccess.Write, new Dictionary<string, FormFieldAccess>());
        if (!Check(await records.FindPublishedAsync(binding.Template, binding.Version, _context).ConfigureAwait(false), out var form)
            || !Check(access, out var fields)
            || !Check(records.Prepare(form, fields, data), out var prepared))
        {
            return;
        }

        var started = await _engine.StartAsync(new WorkflowStartRequest
        {
            Name = definition.Name,
            Version = definition.Version,
            DisplayName = title,
            Variables = prepared.DeepClone().AsObject(),
            CorrelationId = CorrelationId,
            StarterId = User(starter),
        }, CancellationToken).ConfigureAwait(false);
        if (!Check(started, out var instance))
        {
            return;
        }

        if (instance.Status == WorkflowInstanceStatus.Faulted)
        {
            Error = Error.Conflict(WorkflowErrors.StartFaulted, WorkflowMessages.StartFaulted, MessageArguments.Of(("reason", instance.Fault?.Localize() ?? string.Empty)));
            return;
        }

        _instance = instance;
        Check(await records.CreateRecordAsync(new FormRecordDraft(WorkflowIds.ToContract(instance.Id), definition.Name.Value, form, instance.Title, prepared, _people[starter]), _context).ConfigureAwait(false));
    }

    /// <summary>
    /// 同意
    /// </summary>
    /// <param name="user">办理人登录名</param>
    /// <param name="comment">审批意见</param>
    /// <param name="values">填写的表单字段</param>
    /// <param name="node">节点，办理人在实例里有多条待办时给出</param>
    public Task ApproveAsync(string user, string? comment, JsonObject? values = null, string? node = null)
        => CompleteAsync(user, UserTaskOutcomes.Approved, comment, values, node);

    /// <summary>
    /// 驳回
    /// </summary>
    /// <param name="user">办理人登录名</param>
    /// <param name="comment">审批意见</param>
    /// <param name="values">填写的表单字段</param>
    /// <param name="node">节点，办理人在实例里有多条待办时给出</param>
    public Task RejectAsync(string user, string? comment, JsonObject? values = null, string? node = null)
        => CompleteAsync(user, UserTaskOutcomes.Rejected, comment, values, node);

    /// <summary>
    /// 转办
    /// </summary>
    /// <param name="user">办理人登录名</param>
    /// <param name="target">接手人登录名</param>
    /// <param name="comment">转办意见</param>
    public async Task TransferAsync(string user, string target, string? comment)
    {
        if (await OwnAsync(user).ConfigureAwait(false) is not { } own)
        {
            return;
        }

        var transferred = await _tasks.TransferAsync([new UserTaskTransfer(own.Task.Id, User(user)) { TargetAssigneeId = User(target), Comment = comment }], CancellationToken).ConfigureAwait(false);
        if (Check(transferred[0]))
        {
            await _records.AppendAsync(_side, own.Snapshot, [_people[user]], WorkflowTaskRecordAction.Transferred, null, comment, [_people[target]], CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 加签
    /// </summary>
    /// <param name="user">办理人登录名</param>
    /// <param name="targets">加上的受理人登录名</param>
    /// <param name="comment">加签意见</param>
    public async Task AddAssigneesAsync(string user, IReadOnlyList<string> targets, string? comment)
    {
        if (await OwnAsync(user).ConfigureAwait(false) is not { } own)
        {
            return;
        }

        var added = await _tasks.AddAssigneesAsync([new UserTaskAddition(own.Task.Id, User(user)) { AssigneeIds = [.. targets.Select(User)], Comment = comment }], CancellationToken).ConfigureAwait(false);
        if (Check(added[0]))
        {
            await _records.AppendAsync(_side, own.Snapshot, [_people[user]], WorkflowTaskRecordAction.AddedAssignees, null, comment, [.. targets.Select(t => _people[t])], CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 退回发起人
    /// </summary>
    /// <param name="user">办理人登录名</param>
    /// <param name="comment">退回意见</param>
    public async Task ReturnToStarterAsync(string user, string? comment)
    {
        if (await OwnAsync(user).ConfigureAwait(false) is not { } own || !Check(await _catalog.FindAsync(own.Instance.DefinitionId, CancellationToken).ConfigureAwait(false), out var definition))
        {
            return;
        }

        // 记录的目标是开始节点
        var target = definition.TryGetValue(out var used) ? used.Nodes.FirstOrDefault(static n => n.ActivityType.Value == ActivityTypes.Start)?.Id : null;
        var returned = await _tasks.ReturnAsync([new UserTaskReturn(own.Task.Id, User(user)) { ToStarter = true, Comment = comment }], CancellationToken).ConfigureAwait(false);
        if (Check(returned[0], out var after))
        {
            _instance = after;
            await _records.AppendAsync(_side, own.Snapshot, [_people[user]], WorkflowTaskRecordAction.Returned, null, comment, null, target, CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 发起人重新提交退回的申请
    /// </summary>
    /// <param name="user">发起人登录名</param>
    /// <param name="comment">提交说明</param>
    /// <param name="variables">改过的流程变量</param>
    public async Task ResubmitAsync(string user, string? comment, JsonObject? variables)
    {
        if (await OwnAsync(user).ConfigureAwait(false) is not { } own || !Check(await _catalog.FindAsync(own.Instance.DefinitionId, CancellationToken).ConfigureAwait(false), out var definition))
        {
            return;
        }

        var values = variables is null ? Maybe.None<JsonObject>() : Maybe.Some(variables);
        var formed = own.Task.Resubmit ? await _forms.CompletingAsync(own, definition, UserTaskOutcomes.Resubmitted, values, _context).ConfigureAwait(false) : values;
        if (!Check(formed, out var submitted))
        {
            return;
        }

        var resubmitted = await _tasks.ResubmitAsync([new UserTaskResubmission(own.Task.Id, User(user)) { Comment = comment, Variables = submitted.TryGetValue(out var given) ? given : null }], CancellationToken).ConfigureAwait(false);
        if (Check(resubmitted[0], out var after))
        {
            _instance = after;
            await _records.AppendAsync(_side, own.Snapshot, [_people[user]], WorkflowTaskRecordAction.Resubmitted, null, comment, null, CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 发起人催办
    /// </summary>
    /// <param name="user">发起人登录名</param>
    /// <param name="comment">催办的话</param>
    public async Task UrgeAsync(string user, string comment)
    {
        if (!Advance() || !Check(await PendingAsync().ConfigureAwait(false), out var pending))
        {
            return;
        }

        var instance = _instance!;
        var urged = await _tasks.UrgeAsync([.. pending.Select(t => new UserTaskUrge(t.Id, User(user)) { Comment = comment })], CancellationToken).ConfigureAwait(false);
        for (var i = 0; i < pending.Count; i++)
        {
            if (!Check(urged[i]))
            {
                return;
            }

            var task = pending[i];
            var snapshot = new WorkflowTaskSnapshot(WorkflowIds.ToContract(task.Id), WorkflowIds.ToContract(instance.Id), instance.DefinitionId, instance.DefinitionName.Value, instance.Title, task.NodeId, task.Title ?? instance.Title, instance.CorrelationId, task.CreatedAt);
            await _records.AppendAsync(_side, snapshot, [_people[user]], WorkflowTaskRecordAction.Urged, null, comment, WorkflowIds.UserOf(task.AssigneeId) is { } assignee ? [assignee] : null, CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 撤销自己在当前节点的办理
    /// </summary>
    /// <param name="user">办理人登录名</param>
    /// <param name="comment">撤销说明</param>
    public async Task RevokeAsync(string user, string? comment)
    {
        if (!Advance() || !Check(await _engine.NodeInstancesAsync(_instance!.Id, CancellationToken).ConfigureAwait(false), out var nodes))
        {
            return;
        }

        var instance = _instance;
        if (WorkflowTaskVotes.Revocable(instance, nodes, User(user)) is not { } revocable)
        {
            Error = Error.Conflict(WorkflowErrors.RevokeNothing, WorkflowMessages.RevokeNothing);
            return;
        }

        var revoked = await _tasks.RevokeAsync([new UserTaskRevocation(revocable.Node.Id, User(user)) { Comment = comment }], CancellationToken).ConfigureAwait(false);
        if (!Check(revoked[0], out var after))
        {
            return;
        }

        // 记录挂在撤掉的那次办理的待办上（标题同那条办理记录）
        _instance = after;
        var instanceId = WorkflowIds.ToContract(instance.Id);
        var history = await _records.OfInstanceAsync(_side, instanceId, CancellationToken).ConfigureAwait(false);
        var handled = history.LastOrDefault(r => r.UserId == _people[user] && r.Action == WorkflowTaskRecordAction.Completed && string.Equals(r.NodeId, revocable.Node.NodeId, StringComparison.Ordinal));
        var snapshot = new WorkflowTaskSnapshot(handled?.TaskId ?? WorkflowIds.ToContract(revocable.Node.Id), instanceId, instance.DefinitionId, instance.DefinitionName.Value, instance.Title, revocable.Node.NodeId, handled?.Title ?? instance.Title, instance.CorrelationId);
        await _records.AppendAsync(_side, snapshot, [_people[user]], WorkflowTaskRecordAction.Revoked, revocable.Outcome, comment, null, CancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 发起人撤回
    /// </summary>
    /// <param name="reason">撤回原因</param>
    public async Task WithdrawAsync(string reason)
    {
        if (!Advance())
        {
            return;
        }

        var canceled = await _engine.CancelAsync([_instance!.Id], reason, CancellationToken).ConfigureAwait(false);
        if (Check(canceled[0], out var after))
        {
            _instance = after;
            Check(await _aborts.NotifyAsync(after, reason, _context).ConfigureAwait(false));
        }
    }

    /// <summary>
    /// 管理员把一条待办改派给别人
    /// </summary>
    /// <param name="user">原受理人登录名</param>
    /// <param name="target">新受理人登录名</param>
    /// <param name="reason">改派原因</param>
    public async Task ReassignAsync(string user, string target, string reason)
    {
        if (await OwnAsync(user).ConfigureAwait(false) is not { } own)
        {
            return;
        }

        var transferred = await _tasks.TransferAsync([new UserTaskTransfer(own.Task.Id, own.Task.AssigneeId) { TargetAssigneeId = User(target), Comment = reason }], CancellationToken).ConfigureAwait(false);
        if (Check(transferred[0]))
        {
            await _records.AppendAsync(_side, WorkflowInterventions.Snapshot(own.Instance, own.Task), [_people[user]], WorkflowTaskRecordAction.Reassigned, null, reason, [_people[target]], CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 管理员跳转到别的节点
    /// </summary>
    /// <param name="actor">操作的管理员登录名</param>
    /// <param name="target">目标节点</param>
    /// <param name="reason">跳转原因</param>
    public async Task JumpAsync(string actor, string target, string reason)
    {
        if (!Advance() || !Check(await PendingAsync().ConfigureAwait(false), out var pending))
        {
            return;
        }

        var instance = _instance!;
        var jumped = await _engine.JumpAsync([new WorkflowJump(instance.Id, target) { Reason = reason, ActorId = User(actor) }], CancellationToken).ConfigureAwait(false);
        if (!Check(jumped[0], out var after))
        {
            return;
        }

        _instance = after;
        foreach (var task in pending)
        {
            if (WorkflowIds.UserOf(task.AssigneeId) is { } assignee)
            {
                await _records.AppendAsync(_side, WorkflowInterventions.Snapshot(instance, task), [assignee], WorkflowTaskRecordAction.Jumped, null, reason, null, target, CancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>
    /// 管理员挂起
    /// </summary>
    /// <param name="reason">挂起原因</param>
    public async Task SuspendAsync(string reason)
    {
        if (!Advance())
        {
            return;
        }

        var suspended = await _engine.SuspendAsync([_instance!.Id], reason, CancellationToken).ConfigureAwait(false);
        if (Check(suspended[0], out var after))
        {
            _instance = after;
        }
    }

    /// <summary>
    /// 管理员终止
    /// </summary>
    /// <param name="reason">终止原因</param>
    public async Task TerminateAsync(string reason)
    {
        if (!Advance())
        {
            return;
        }

        var terminated = await _engine.TerminateAsync([_instance!.Id], reason, CancellationToken).ConfigureAwait(false);
        if (Check(terminated[0], out var after))
        {
            _instance = after;
            Check(await _aborts.NotifyAsync(after, reason, _context).ConfigureAwait(false));
        }
    }

    private async Task CompleteAsync(string user, string outcome, string? comment, JsonObject? values, string? node)
    {
        if (await OwnAsync(user, node).ConfigureAwait(false) is not { } own || !Check(await _catalog.FindAsync(own.Instance.DefinitionId, CancellationToken).ConfigureAwait(false), out var definition))
        {
            return;
        }

        var formed = await _forms.CompletingAsync(own, definition, outcome, values is null ? Maybe.None<JsonObject>() : Maybe.Some(values), _context).ConfigureAwait(false);
        if (!Check(formed, out var submitted))
        {
            return;
        }

        var completed = await _tasks.CompleteAsync([new UserTaskCompletion(own.Task.Id, User(user)) { Outcome = outcome, Comment = comment, Variables = submitted.TryGetValue(out var given) ? given : null }], CancellationToken).ConfigureAwait(false);
        if (Check(completed[0], out var after))
        {
            _instance = after;
            await _records.AppendAsync(_side, own.Snapshot, [_people[user]], WorkflowTaskRecordAction.Completed, outcome, comment, null, CancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 进到下一步：时钟拨到这一步的时间
    /// </summary>
    /// <returns>已经停下即假</returns>
    private bool Advance()
    {
        if (Stopped)
        {
            return false;
        }

        if (_step == _hoursAgo.Count)
        {
            throw new InvalidOperationException($"The demo workflow '{CorrelationId}' has more steps than times.");
        }

        _clock.Ago = TimeSpan.FromHours(_hoursAgo[_step++]);
        return true;
    }

    private async Task<WorkflowDefinition?> PublishedAsync(string name, int? version)
    {
        if (!Advance())
        {
            return null;
        }

        _started = true;
        if (!Check(await _catalog.FindPublishedAsync(new WorkflowName(name), version, CancellationToken).ConfigureAwait(false), out var found))
        {
            return null;
        }

        if (!found.TryGetValue(out var definition))
        {
            Skipped = true;
            return null;
        }

        return definition;
    }

    private Task<Result<IReadOnlyList<UserTask>>> PendingAsync()
        => PendingTasks.OfInstanceAsync(_tasks, _instance!.Id, CancellationToken);

    private async Task<WorkflowOwnTask?> OwnAsync(string user, string? node = null)
    {
        if (!Advance() || !Check(await PendingAsync().ConfigureAwait(false), out var pending))
        {
            return null;
        }

        var instance = _instance!;
        var me = User(user);
        if (pending.FirstOrDefault(t => string.Equals(t.AssigneeId, me, StringComparison.Ordinal) && (node is null || string.Equals(t.NodeId, node, StringComparison.Ordinal))) is not { } task)
        {
            Error = Error.NotFound(WorkflowErrors.TaskNotFound, WorkflowMessages.TaskNotFound, MessageArguments.Of(("id", $"{CorrelationId}:{user}:{node}")));
            return null;
        }

        var snapshot = new WorkflowTaskSnapshot(WorkflowIds.ToContract(task.Id), WorkflowIds.ToContract(instance.Id), instance.DefinitionId, instance.DefinitionName.Value, instance.Title, task.NodeId, task.Title ?? instance.Title, instance.CorrelationId, task.CreatedAt);
        return new WorkflowOwnTask(new WorkflowCaller(_side, _people[user]), task, instance, snapshot);
    }

    private string User(string userName) => WorkflowIds.ToEngineUser(_people[userName]);

    private bool Check(Result result)
    {
        if (result.IsFailure)
        {
            Error = result.Error;
        }

        return result.IsSuccess;
    }

    private bool Check<T>(Result<T> result, [MaybeNullWhen(false)] out T value)
    {
        if (result.TryGetValue(out value))
        {
            return true;
        }

        Error = result.Error;
        return false;
    }
}

/// <summary>
/// 一个演示实例
/// </summary>
/// <param name="CorrelationId">业务键：已有这个业务键的顶层实例即不再写</param>
/// <param name="HoursAgo">发起与之后每一步各在写入前多少小时，个数与步数一致</param>
/// <param name="RunAsync">发起并办理</param>
internal sealed record DemoWorkflowScenario(string CorrelationId, IReadOnlyList<double> HoursAgo, Func<DemoWorkflowDriver, Task> RunAsync);
