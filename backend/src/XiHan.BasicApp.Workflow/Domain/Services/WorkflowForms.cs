// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Contracts.Organization;
using XiHan.BasicApp.Contracts.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions.Activities;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Tasks;

namespace XiHan.BasicApp.Workflow.Domain.Services;

/// <summary>
/// 流程定义绑定的表单
/// </summary>
/// <param name="Template">表单模板编码</param>
/// <param name="Version">模板的已发布版本</param>
public sealed record WorkflowFormBinding(string Template, int Version);

/// <summary>
/// 流程的可发起范围
/// </summary>
/// <remarks>
/// 三项任一命中即可发起；三项都空即本侧全部成员
/// </remarks>
/// <param name="Roles">角色编码</param>
/// <param name="Departments">部门编码（不含下级）</param>
/// <param name="Users">用户 ID</param>
public sealed record WorkflowStarters(IReadOnlyList<string> Roles, IReadOnlyList<string> Departments, IReadOnlyList<Guid> Users)
{
    /// <summary>
    /// 不限范围
    /// </summary>
    public static WorkflowStarters Everyone { get; } = new([], [], []);

    /// <summary>
    /// 是否不限范围
    /// </summary>
    public bool IsEveryone => Roles.Count == 0 && Departments.Count == 0 && Users.Count == 0;
}

/// <summary>
/// 定义文档里表单相关的写法
/// </summary>
/// <remarks>
/// 定义的 <c>properties.form</c> 是 <c>{"template": 模板编码, "version": 版本号}</c>，<c>properties.starters</c> 是
/// <c>{"roles": [角色编码], "departments": [部门编码], "users": [用户 ID]}</c>；节点的 <c>FormFields</c> 是 <c>{字段键: "Write" | "Read" | "Hidden"}</c>，
/// 没写的字段开始节点缺省可写、其余节点缺省只读
/// </remarks>
public static class WorkflowFormDocument
{
    /// <summary>
    /// 定义属性：绑定的表单
    /// </summary>
    public const string FormProperty = "form";

    /// <summary>
    /// 定义属性：可发起范围
    /// </summary>
    public const string StartersProperty = "starters";

    /// <summary>
    /// 节点属性：字段权限
    /// </summary>
    public const string FieldsProperty = "FormFields";

    /// <summary>
    /// 读定义绑定的表单
    /// </summary>
    /// <param name="definition">定义</param>
    /// <returns>没绑定为空；版本没写时为 0（保存时补成最新的已发布版本）；写法不对 <c>WORKFLOW_VALIDATION_121</c></returns>
    public static Result<Maybe<WorkflowFormBinding>> BindingOf(WorkflowDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        // 没写 form 属性就是没绑定表单
        if (definition.Properties is null || !definition.Properties.TryGetPropertyValue(FormProperty, out var node) || node is null)
        {
            return Maybe.None<WorkflowFormBinding>();
        }

        var invalid = Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormBindingInvalid);
        // 模板编码必填
        if (node is not JsonObject form
            || !form.TryGetPropertyValue("template", out var template) || template?.GetValueKind() != JsonValueKind.String
            || string.IsNullOrWhiteSpace(template.GetValue<string>()))
        {
            return invalid;
        }

        // 版本可以不写，保存时补上；写了就得是正整数
        var version = 0;
        if (form.TryGetPropertyValue("version", out var given) && given is not null
            && (given.GetValueKind() != JsonValueKind.Number || !given.AsValue().TryGetValue(out version) || version < 1))
        {
            return invalid;
        }

        return Maybe.Some(new WorkflowFormBinding(template.GetValue<string>().Trim(), version));
    }

    /// <summary>
    /// 读定义的可发起范围
    /// </summary>
    /// <param name="definition">定义</param>
    /// <returns>没写即不限；写法不对 <c>WORKFLOW_VALIDATION_122</c></returns>
    public static Result<WorkflowStarters> StartersOf(WorkflowDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        // 没写可发起范围就是人人可发起
        if (definition.Properties is null || !definition.Properties.TryGetPropertyValue(StartersProperty, out var node) || node is null)
        {
            return WorkflowStarters.Everyone;
        }

        var invalid = Error.Validation(WorkflowErrors.StartersInvalid, WorkflowMessages.StartersInvalid);
        if (node is not JsonObject starters
            || !TextsOf(starters, "roles", out var roles)
            || !TextsOf(starters, "departments", out var departments)
            || !TextsOf(starters, "users", out var users))
        {
            return invalid;
        }

        // 用户按 ID 写，有一个不是 ID 就整个不收
        var ids = new List<Guid>();
        foreach (var user in users)
        {
            if (!Guid.TryParse(user, out var id))
            {
                return invalid;
            }

            ids.Add(id);
        }

        return new WorkflowStarters(roles, departments, ids.Distinct().ToList());
    }

    /// <summary>
    /// 读节点的字段权限
    /// </summary>
    /// <param name="node">节点</param>
    /// <returns>开始节点缺省可写、其余缺省只读；写法不对 <c>WORKFLOW_VALIDATION_121</c></returns>
    public static Result<FormAccess> AccessOf(WorkflowNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        // 没列出的字段取缺省权限：开始节点是发起人填表，可写；其余节点只读
        var fallback = node.ActivityType.Value == ActivityTypes.Start ? FormFieldAccess.Write : FormFieldAccess.Read;
        if (!node.Properties.TryGetPropertyValue(FieldsProperty, out var value) || value is null)
        {
            return new FormAccess(fallback, new Dictionary<string, FormFieldAccess>());
        }

        if (value is not JsonObject fields)
        {
            return FieldsInvalid(node);
        }

        var access = new Dictionary<string, FormFieldAccess>(StringComparer.Ordinal);
        foreach (var (key, given) in fields)
        {
            // 只收 Write、Read、Hidden 三个名字，大小写不同或写成数字都算写错
            if (given?.GetValueKind() != JsonValueKind.String || !Enum.TryParse<FormFieldAccess>(given.GetValue<string>(), ignoreCase: false, out var parsed)
                || !Enum.IsDefined(parsed) || !string.Equals(parsed.ToString(), given.GetValue<string>(), StringComparison.Ordinal))
            {
                return FieldsInvalid(node);
            }

            access[key] = parsed;
        }

        return new FormAccess(fallback, access);
    }

    /// <summary>
    /// 读待办所在节点的字段权限
    /// </summary>
    /// <param name="definition">实例所用的定义</param>
    /// <param name="nodeId">待办所在的节点</param>
    /// <returns>字段权限；定义里找不到这个节点时一律只读</returns>
    public static Result<FormAccess> AccessAt(WorkflowDefinition definition, string nodeId)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.FindNode(nodeId).TryGetValue(out var node) ? AccessOf(node) : FormAccess.ReadOnly;
    }

    /// <summary>
    /// 节点是否写了字段权限
    /// </summary>
    /// <param name="node">节点</param>
    /// <returns>写了（含空对象）为真</returns>
    public static bool HasFields(WorkflowNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.Properties.TryGetPropertyValue(FieldsProperty, out var value) && value is not null;
    }

    /// <summary>
    /// 开始节点
    /// </summary>
    /// <param name="definition">定义</param>
    /// <returns>第一个开始节点；没有时为空</returns>
    public static WorkflowNode? StartNode(WorkflowDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return definition.Nodes.FirstOrDefault(static n => n.ActivityType.Value == ActivityTypes.Start);
    }

    /// <summary>
    /// 节点的字段权限写法不对
    /// </summary>
    /// <param name="node">节点</param>
    /// <returns>带上节点 ID 的校验错误</returns>
    private static Error FieldsInvalid(WorkflowNode node) => Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormFieldsInvalid, MessageArguments.Of(("node", node.Id)));

    /// <summary>
    /// 读对象里的一个字符串数组
    /// </summary>
    /// <param name="source">对象</param>
    /// <param name="name">属性名</param>
    /// <param name="values">去掉首尾空白与重复后的各项；没写这个属性或写法不对时为空</param>
    /// <returns>写法对（含没写这个属性）为真</returns>
    private static bool TextsOf(JsonObject source, string name, out IReadOnlyList<string> values)
    {
        values = [];
        if (!source.TryGetPropertyValue(name, out var node) || node is null)
        {
            return true;
        }

        if (node is not JsonArray items)
        {
            return false;
        }

        var texts = new List<string>();
        foreach (var item in items)
        {
            // 有一项不是文本或只有空白就整个不收
            if (item?.GetValueKind() != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetValue<string>()))
            {
                return false;
            }

            texts.Add(item.GetValue<string>().Trim());
        }

        values = texts.Distinct(StringComparer.Ordinal).ToList();
        return true;
    }
}

/// <summary>
/// 流程与表单的衔接
/// </summary>
/// <remarks>
/// 表单模块经 Contracts 的 <see cref="IFormRecords"/> 接入，模块关掉时没有实现：定义不能绑定表单，已绑定的流程不能发起、不能提交表单数据
/// </remarks>
/// <param name="forms">表单与单据（表单模块开着时恰有一个）</param>
/// <param name="roles">角色成员目录</param>
/// <param name="organization">组织目录</param>
/// <param name="business">审批业务登记表</param>
public sealed class WorkflowForms(IEnumerable<IFormRecords> forms, IRoleMemberDirectory roles, IOrganizationDirectory organization, WorkflowBusinessRegistry business)
{
    private readonly IFormRecords? _records = forms.SingleOrDefault();

    /// <summary>
    /// 表单模块是否开着
    /// </summary>
    public bool Enabled => _records is not null;

    /// <summary>
    /// 表单与单据
    /// </summary>
    /// <returns>模块关掉时 <c>WORKFLOW_UNAVAILABLE_121</c></returns>
    public Result<IFormRecords> Records()
        => _records is { } records ? Result.Success(records) : Error.Unavailable(WorkflowErrors.FormsUnavailable, WorkflowMessages.FormsUnavailable);

    /// <summary>
    /// 核对定义里的表单绑定、字段权限与可发起范围
    /// </summary>
    /// <remarks>
    /// 建草稿、改草稿与发布都核对：绑定的模板要启用且有这个已发布版本（没写版本即补成最新的），字段权限的键都要在这个版本里；
    /// 审批业务的定义不能绑定；没绑定时节点不能写字段权限
    /// </remarks>
    /// <param name="definition">定义（没写版本时就地补上）</param>
    /// <param name="context">调用上下文</param>
    /// <returns>是否通过</returns>
    public async Task<Result> BindAsync(WorkflowDefinition definition, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var starters = WorkflowFormDocument.StartersOf(definition);
        if (starters.IsFailure)
        {
            return starters.Error!;
        }

        var bound = WorkflowFormDocument.BindingOf(definition);
        if (!bound.TryGetValue(out var maybe))
        {
            return bound.Error!;
        }

        if (!maybe.TryGetValue(out var binding))
        {
            // 没绑定表单就没有字段可管，节点上也不能写字段权限
            var stray = definition.Nodes.FirstOrDefault(WorkflowFormDocument.HasFields);
            return stray is null
                ? Result.Success()
                : Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormFieldsUnbound, MessageArguments.Of(("node", stray.Id)));
        }

        // 表单模块没装，绑定了也发起不了
        if (_records is null)
        {
            return Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormsDisabled);
        }

        // 审批业务的流程由业务自己的单据发起，不能再绑一张表单
        if (business.Find(definition.Name.Value) is not null)
        {
            return Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormBusinessForbidden, MessageArguments.Of(("name", definition.Name.Value)));
        }

        // 模板要启用，且有指定的已发布版本；没写版本就取最新的
        var found = await _records.FindPublishedAsync(binding.Template, binding.Version == 0 ? null : binding.Version, context).ConfigureAwait(false);
        if (!found.TryGetValue(out var form))
        {
            return binding.Version == 0
                ? Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormTemplateUnavailable, MessageArguments.Of(("template", binding.Template)))
                : Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormVersionUnavailable, MessageArguments.Of(("template", binding.Template), ("version", binding.Version)));
        }

        // 各节点配了权限的字段都要在这个版本的表单里
        var keys = form.Fields.Select(static f => f.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var node in definition.Nodes)
        {
            var access = WorkflowFormDocument.AccessOf(node);
            if (!access.TryGetValue(out var fields))
            {
                return access.Error!;
            }

            if (fields.Fields.Keys.FirstOrDefault(k => !keys.Contains(k)) is { } unknown)
            {
                return Error.Validation(WorkflowErrors.FormBindingInvalid, WorkflowMessages.FormFieldUnknown, MessageArguments.Of(("node", node.Id), ("field", unknown), ("template", form.Code), ("version", form.Version)));
            }
        }

        // 把取到的版本写进定义：模板以后再发新版，也不影响这一版流程
        if (binding.Version == 0)
        {
            definition.Properties![WorkflowFormDocument.FormProperty]!["version"] = form.Version;
        }

        return Result.Success();
    }

    /// <summary>
    /// 调用方是否在可发起范围里
    /// </summary>
    /// <param name="starters">可发起范围</param>
    /// <param name="userId">调用方</param>
    /// <param name="context">调用上下文</param>
    /// <returns>是否可发起</returns>
    public async Task<bool> AllowsAsync(WorkflowStarters starters, Guid userId, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(starters);
        // 角色、部门、用户命中一个即可；先看不用查库的
        if (starters.IsEveryone || starters.Users.Contains(userId))
        {
            return true;
        }

        if (starters.Roles.Count > 0 && (await roles.MembersAsync(context, starters.Roles).ConfigureAwait(false)).Contains(userId))
        {
            return true;
        }

        return starters.Departments.Count > 0 && (await organization.DepartmentMembersAsync(context, starters.Departments).ConfigureAwait(false)).Contains(userId);
    }

    /// <summary>
    /// 办理待办前把附加变量交给单据
    /// </summary>
    /// <remarks>
    /// 定义绑定了表单的顶层实例：附加变量只能是这个节点可写的字段，经表单校验后写回单据，改动了的字段作为流程变量交给引擎；
    /// 驳回且没交表单数据时不校验、不写回（驳回不要求填完本节点的字段）；别的实例原样返回；
    /// 表单模块关掉时，绑定了表单的实例带了附加变量即 <c>WORKFLOW_UNAVAILABLE_121</c>，不带照常办理
    /// </remarks>
    /// <param name="task">调用方的待办</param>
    /// <param name="definition">实例所用的定义</param>
    /// <param name="outcome">办理结论</param>
    /// <param name="submitted">附加变量</param>
    /// <param name="context">调用上下文</param>
    /// <returns>交给引擎的变量</returns>
    public async Task<Result<Maybe<JsonObject>>> CompletingAsync(WorkflowOwnTask task, Maybe<WorkflowDefinition> definition, string outcome, Maybe<JsonObject> submitted, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(task);
        // 子流程、定义已不存在与没绑定表单的都不涉及单据，附加变量原样交给引擎
        if (task.Instance.ParentInstanceId is not null || !definition.TryGetValue(out var used))
        {
            return submitted;
        }

        var bound = WorkflowFormDocument.BindingOf(used);
        if (!bound.TryGetValue(out var binding) || !binding.HasValue)
        {
            return submitted;
        }

        // 驳回又没带表单数据：不要求把表单填完，直接办理
        if (string.Equals(outcome, UserTaskOutcomes.Rejected, StringComparison.Ordinal) && (!submitted.TryGetValue(out var rejecting) || rejecting.Count == 0))
        {
            return submitted;
        }

        // 表单模块关掉了：带了数据却没处可写就报不可用，没带的照常办理
        if (_records is null)
        {
            return submitted.TryGetValue(out var given) && given.Count > 0
                ? Error.Unavailable(WorkflowErrors.FormsUnavailable, WorkflowMessages.FormsUnavailable)
                : submitted;
        }

        // 按待办所在节点的字段权限收数据
        var access = WorkflowFormDocument.AccessAt(used, task.Snapshot.NodeId);
        if (!access.TryGetValue(out var fields))
        {
            return access.Error!;
        }

        // 校验并写回单据，只有这次改动了的字段交给引擎当流程变量
        var applied = await _records.ApplyAsync(task.Snapshot.InstanceId, fields, submitted.ValueOr(new JsonObject()), context).ConfigureAwait(false);
        if (!applied.TryGetValue(out var changed))
        {
            return applied.Error!;
        }

        return changed.Count > 0 ? Maybe.Some(changed) : Maybe.None<JsonObject>();
    }
}
