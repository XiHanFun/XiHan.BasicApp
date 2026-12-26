// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Contracts.Users;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.BasicApp.Workflow.Operations.WorkflowInstances;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Engine;
using XiHan.Framework.Workflow.Abstractions.Instances;
using InstanceLookup = XiHan.BasicApp.Workflow.Operations.WorkflowInstances.WorkflowInstances;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowLaunches;

/// <summary>
/// 发起中心
/// </summary>
/// <remarks>
/// <c>GET /api/workflow-launches</c>。只要登录：当前一侧已发布、绑定了启用的表单模板、调用方在可发起范围里的流程（每个名字取最新的已发布版本），
/// 审批业务的流程不在这里（由各业务的单据发起）；表单模块关掉时 <c>enabled</c> 为假、列表为空
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="forms">流程与表单的衔接</param>
/// <param name="business">审批业务登记表</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class ListWorkflowLaunches(IWorkflowDefinitionCatalog catalog, WorkflowForms forms, WorkflowBusinessRegistry business) : IOperation<ListWorkflowLaunchesRequest, WorkflowLaunchesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-launches.list";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowLaunchesResponse>> HandleAsync(ListWorkflowLaunchesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 表单模块关着：如实告诉前端未启用，不报错
        if (!forms.Records().TryGetValue(out var records))
        {
            return new WorkflowLaunchesResponse(false, []);
        }

        // 不是本系统的用户，谈不上在不在可发起范围里
        if (WorkflowCaller.Of(context).UserId is not { } userId)
        {
            return new WorkflowLaunchesResponse(true, []);
        }

        var templates = await records.ListPublishedAsync(context).ConfigureAwait(false);
        if (!templates.TryGetValue(out var available))
        {
            return templates.Error!;
        }

        var names = available.ToDictionary(static t => t.Code, static t => t.Name, StringComparer.Ordinal);
        var published = await PublishedAsync(context.CancellationToken).ConfigureAwait(false);
        if (!published.TryGetValue(out var summaries))
        {
            return published.Error!;
        }

        var items = new List<WorkflowLaunchResponse>();
        // 审批业务的流程由各业务的单据发起，不列在这里
        foreach (var summary in summaries.Where(s => business.Find(s.Name.Value) is null))
        {
            var found = await catalog.FindAsync(summary.Id, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var maybe))
            {
                return found.Error!;
            }

            // 定义还在、绑了表单、模板能用、调用方在可发起范围里，四样都满足才列出；不满足的略过，不报错
            if (!maybe.TryGetValue(out var definition)
                || !WorkflowFormDocument.BindingOf(definition).TryGetValue(out var bound) || !bound.TryGetValue(out var binding)
                || !names.TryGetValue(binding.Template, out var templateName)
                || !WorkflowFormDocument.StartersOf(definition).TryGetValue(out var starters)
                || !await forms.AllowsAsync(starters, userId, context).ConfigureAwait(false))
            {
                continue;
            }

            items.Add(new WorkflowLaunchResponse(definition.Name.Value, definition.Version, definition.Title, definition.Description, definition.Category, binding.Template, templateName));
        }

        return new WorkflowLaunchesResponse(true, items.OrderBy(static i => i.Category ?? string.Empty, StringComparer.Ordinal).ThenBy(static i => i.Title, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// 当前一侧每个名字的最新已发布版本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>每个名字一条；查询失败时返回那个失败</returns>
    private async Task<Result<IReadOnlyList<WorkflowDefinitionSummary>>> PublishedAsync(CancellationToken cancellationToken)
    {
        var all = new List<WorkflowDefinitionSummary>();
        while (true)
        {
            // 一页页取完全部已发布的，再按名字留版本号最大的
            var page = await catalog.QueryAsync(new WorkflowDefinitionQuery { Status = WorkflowDefinitionStatus.Published, Skip = all.Count, Take = WorkflowDefinitionQuery.MaxTake }, cancellationToken).ConfigureAwait(false);
            if (!page.TryGetValue(out var found))
            {
                return page.Error!;
            }

            all.AddRange(found.Items);
            if (found.Items.Count < WorkflowDefinitionQuery.MaxTake || all.Count >= found.Total)
            {
                break;
            }
        }

        return all.GroupBy(static s => s.Name.Value, StringComparer.Ordinal).Select(static g => g.MaxBy(static s => s.Version)!).ToList();
    }
}

/// <summary>
/// 发起表单
/// </summary>
/// <remarks>
/// <c>GET /api/workflow-launches:get-form?name=</c>。只要登录：最新已发布版本绑定的表单文档与开始节点的字段权限；不在发起中心里 <c>WORKFLOW_NOTFOUND_121</c>，
/// 不在可发起范围里 <c>WORKFLOW_DENIED_121</c>，模板已停用是表单的 <c>FORMS_NOTFOUND_002</c>，表单模块关掉时 <c>WORKFLOW_UNAVAILABLE_121</c>
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="forms">流程与表单的衔接</param>
/// <param name="business">审批业务登记表</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Policy = Policies.Authenticated)]
public sealed class GetWorkflowLaunchForm(IWorkflowDefinitionCatalog catalog, WorkflowForms forms, WorkflowBusinessRegistry business) : IOperation<GetWorkflowLaunchFormRequest, WorkflowLaunchFormResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-launches.get-form";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowLaunchFormResponse>> HandleAsync(GetWorkflowLaunchFormRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await WorkflowLaunches.FindAsync(catalog, forms, business, request.Name, null, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var launch))
        {
            return found.Error!;
        }

        var definition = launch.Definition;
        var form = launch.Form;
        return new WorkflowLaunchFormResponse(definition.Name.Value, definition.Version, definition.Title, definition.Description, definition.Category, form.Code, form.Name, form.Version, form.Schema, WorkflowFormAccessResponse.From(launch.Access));
    }
}

/// <summary>
/// 填表发起
/// </summary>
/// <remarks>
/// <c>POST /api/workflow-launches:start</c>。只要登录、发起人是调用方：按开始节点的字段权限校验表单数据（没填的取模板缺省值），
/// 表单数据作为流程变量发起，同一个事务里建单据；发起即故障（如首个审批节点找不到人）<c>WORKFLOW_CONFLICT_101</c>，不留半截实例与单据
/// 不在发起中心、不在可发起范围与模块关掉时的错误同 <c>workflow-launches.get-form</c>
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="forms">流程与表单的衔接</param>
/// <param name="business">审批业务登记表</param>
/// <param name="engine">引擎</param>
/// <param name="users">用户目录（发起人显示名）</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Policy = Policies.Authenticated)]
public sealed class StartWorkflowLaunch(IWorkflowDefinitionCatalog catalog, WorkflowForms forms, WorkflowBusinessRegistry business, IWorkflowEngine engine, IUserDirectory users) : IOperation<StartWorkflowLaunchRequest, WorkflowInstanceResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-launches.start";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowInstanceResponse>> HandleAsync(StartWorkflowLaunchRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var read = WorkflowJsonText.ReadObject(request.Data, "data");
        if (!read.TryGetValue(out var given))
        {
            return read.Error!;
        }

        // 按取表单时的那一版发起，填表期间发了新版也不影响；那一版停用了就不能发起
        var found = await WorkflowLaunches.FindAsync(catalog, forms, business, request.Name, request.Version, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var launch))
        {
            return found.Error!;
        }

        // 按开始节点的字段权限校验并合并表单，不合格就不发起
        var prepared = await launch.Records.PrepareAsync(launch.Form, launch.Access, given.ValueOr(new JsonObject()), context).ConfigureAwait(false);
        if (!prepared.TryGetValue(out var data))
        {
            return prepared.Error!;
        }

        var caller = WorkflowCaller.Of(context);
        // 整份表单数据作为流程变量，供条件分支取用
        var started = await engine.StartAsync(
            new WorkflowStartRequest
            {
                Name = launch.Definition.Name,
                Version = launch.Definition.Version,
                DisplayName = Texts.Trimmed(request.DisplayName),
                Variables = data.DeepClone().AsObject(),
                StarterId = caller.EngineUser,
            },
            context.CancellationToken).ConfigureAwait(false);
        if (!started.TryGetValue(out var instance))
        {
            return started.Error!;
        }

        // 发起即故障（如首个审批节点找不到人）：按失败返回，事务回滚，不留半截实例
        if (instance.Status == WorkflowInstanceStatus.Faulted)
        {
            return Error.Conflict(WorkflowErrors.StartFaulted, WorkflowMessages.StartFaulted, MessageArguments.Of(("reason", instance.Fault?.Localize() ?? string.Empty)));
        }

        // 单据挂在实例上，要等实例有了 ID 才能建
        var created = await launch.Records.CreateRecordAsync(new FormRecordDraft(WorkflowIds.ToContract(instance.Id), launch.Definition.Name.Value, launch.Form, instance.Title, data, caller.UserId!.Value), context).ConfigureAwait(false);
        if (created.IsFailure)
        {
            return created.Error!;
        }

        return WorkflowInstanceResponse.From(instance, await InstanceLookup.StartersAsync(users, [instance], context.CancellationToken).ConfigureAwait(false));
    }
}

/// <summary>
/// 一次发起要用的定义、表单与字段权限
/// </summary>
/// <param name="Definition">已发布的定义</param>
/// <param name="Form">绑定的表单模板版本</param>
/// <param name="Access">开始节点的字段权限</param>
/// <param name="Records">表单与单据</param>
internal sealed record WorkflowLaunch(WorkflowDefinition Definition, FormTemplateInfo Form, FormAccess Access, IFormRecords Records);

/// <summary>
/// 发起中心共用的查找与核对
/// </summary>
internal static class WorkflowLaunches
{
    /// <summary>
    /// 取一个能在发起中心发起的流程
    /// </summary>
    /// <param name="catalog">定义目录</param>
    /// <param name="forms">流程与表单的衔接</param>
    /// <param name="business">审批业务登记表</param>
    /// <param name="name">流程名</param>
    /// <param name="version">版本；为空时取最新的已发布版本</param>
    /// <param name="context">调用上下文</param>
    /// <returns>不在发起中心的按找不到处理，不在可发起范围里的为拒绝</returns>
    public static async Task<Result<WorkflowLaunch>> FindAsync(IWorkflowDefinitionCatalog catalog, WorkflowForms forms, WorkflowBusinessRegistry business, string name, int? version, InvocationContext context)
    {
        if (!forms.Records().TryGetValue(out var records))
        {
            return forms.Records().Error!;
        }

        var notFound = Error.NotFound(WorkflowErrors.LaunchNotFound, WorkflowMessages.LaunchNotFound, MessageArguments.Of(("name", name)));
        var found = await catalog.FindPublishedAsync(new WorkflowName(name), version, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var maybe))
        {
            return found.Error!;
        }

        // 没发布的，与由业务单据发起的审批业务，在这里都算没有
        if (!maybe.TryGetValue(out var definition) || business.Find(definition.Name.Value) is not null)
        {
            return notFound;
        }

        var bound = WorkflowFormDocument.BindingOf(definition);
        if (!bound.TryGetValue(out var binding))
        {
            return bound.Error!;
        }

        // 没绑定表单的不能在这里发起
        if (!binding.TryGetValue(out var form) || form.Version == 0)
        {
            return notFound;
        }

        var starters = WorkflowFormDocument.StartersOf(definition);
        if (!starters.TryGetValue(out var allowed))
        {
            return starters.Error!;
        }

        // 列表已经按范围过滤，这里再核对一次，直接调接口也绕不过
        if (WorkflowCaller.Of(context).UserId is not { } userId || !await forms.AllowsAsync(allowed, userId, context).ConfigureAwait(false))
        {
            return Error.Denied(WorkflowErrors.LaunchDenied, WorkflowMessages.LaunchDenied, MessageArguments.Of(("name", name)));
        }

        var template = await records.FindPublishedAsync(form.Template, form.Version, context).ConfigureAwait(false);
        if (!template.TryGetValue(out var info))
        {
            return template.Error!;
        }

        // 发起人填的是开始节点可写的字段
        var access = WorkflowFormDocument.StartNode(definition) is { } start ? WorkflowFormDocument.AccessOf(start) : new FormAccess(FormFieldAccess.Write, new Dictionary<string, FormFieldAccess>());
        if (!access.TryGetValue(out var fields))
        {
            return access.Error!;
        }

        return new WorkflowLaunch(definition, info, fields, records);
    }
}
