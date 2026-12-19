// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Unicode;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Workflow.Domain.Services;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Primitives;
using XiHan.Framework.Workflow.Abstractions;
using XiHan.Framework.Workflow.Abstractions.Definitions;
using XiHan.Framework.Workflow.Abstractions.Serialization;

namespace XiHan.BasicApp.Workflow.Operations.WorkflowDefinitions;

/// <summary>
/// 复制流程定义
/// </summary>
/// <remarks>
/// <c>POST /api/workflow-definitions/{id}:copy</c>。任何状态的定义都能复制成另一个名字的版本 1 草稿（节点、连线与执行设置原样带过去），
/// 名字在这一侧已有定义（任何状态）即 <c>WORKFLOW_CONFLICT_135</c>；复制品按新名字关联审批业务，与原来的流程互不影响
/// 绑定的表单与可发起范围按新名字重新核对（<c>WORKFLOW_VALIDATION_121</c> / <c>122</c>，如新名字是审批业务的业务码、模板已停用）
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="business">审批业务登记表</param>
/// <param name="forms">流程与表单的衔接（核对表单绑定）</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WorkflowPermissions.DefinitionsCreate)]
public sealed class CopyWorkflowDefinition(IWorkflowDefinitionCatalog catalog, WorkflowBusinessRegistry business, WorkflowForms forms) : IOperation<CopyWorkflowDefinitionRequest, WorkflowDefinitionDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-definitions.copy";

    /// <inheritdoc />
    public async ValueTask<Result<WorkflowDefinitionDetailResponse>> HandleAsync(CopyWorkflowDefinitionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await WorkflowDefinitions.FindAsync(catalog, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var source))
        {
            return found.Error!;
        }

        var name = new WorkflowName(request.Name);
        // 只能复制成没用过的名字：任何状态的同名定义都算占用
        var taken = await catalog.QueryAsync(new WorkflowDefinitionQuery { Name = name, Take = 1 }, context.CancellationToken).ConfigureAwait(false);
        if (!taken.TryGetValue(out var page))
        {
            return taken.Error!;
        }

        if (page.Items.Count > 0)
        {
            return Error.Conflict(WorkflowErrors.DefinitionNameTaken, WorkflowMessages.DefinitionNameTaken, MessageArguments.Of(("name", request.Name)));
        }

        // 只换名字与显示名，其余原样；ID、版本与状态由目录重新分配
        var copy = source with
        {
            Name = name,
            DisplayName = string.IsNullOrWhiteSpace(request.DisplayName) ? source.DisplayName : request.DisplayName.Trim(),
        };
        // 换了名字要重新核对：新名字可能是审批业务的业务码，原来的模板也可能停用了
        var bound = await forms.BindAsync(copy, context).ConfigureAwait(false);
        if (bound.IsFailure)
        {
            return bound.Error!;
        }

        var created = await catalog.CreateAsync(copy, context.CancellationToken).ConfigureAwait(false);
        return created.TryGetValue(out var draft) ? WorkflowDefinitionDetailResponse.From(draft, business) : created.Error!;
    }
}

/// <summary>
/// 导出流程定义
/// </summary>
/// <remarks>
/// <c>GET /api/workflow-definitions:export?ids=</c>。把选中的定义（任何状态）写成一个 JSON 文件，去掉 ID、版本、状态、租户与时间这些由目录分配的字段；
/// 有一个不存在即整批 <c>WORKFLOW_NOTFOUND_101</c>。文件格式由 <c>workflow-definitions.import</c> 读回
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="clock">时间源（导出时间与文件名）</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Permission = WorkflowPermissions.DefinitionsRead)]
public sealed class ExportWorkflowDefinitions(IWorkflowDefinitionCatalog catalog, TimeProvider clock) : IOperation<WorkflowDefinitionIdsRequest, ExportWorkflowDefinitionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-definitions.export";

    /// <inheritdoc />
    public async ValueTask<Result<ExportWorkflowDefinitionsResponse>> HandleAsync(WorkflowDefinitionIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var definitions = new List<WorkflowDefinition>();
        foreach (var id in request.Ids.Distinct())
        {
            // 有一个找不到就整个不导出，不给少了几份的文件
            var found = await WorkflowDefinitions.FindAsync(catalog, id, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var definition))
            {
                return found.Error!;
            }

            definitions.Add(definition);
        }

        var now = clock.GetUtcNow();
        // 单个按名字与版本起名，多个按时间
        var fileName = definitions.Count == 1
            ? string.Create(CultureInfo.InvariantCulture, $"{definitions[0].Name.Value}-v{definitions[0].Version}.json")
            : string.Create(CultureInfo.InvariantCulture, $"workflow-definitions-{now:yyyyMMddHHmmss}.json");
        return new ExportWorkflowDefinitionsResponse(fileName, WorkflowDefinitionPackage.Write(definitions, now), definitions.Count);
    }
}

/// <summary>
/// 导入流程定义
/// </summary>
/// <remarks>
/// <c>POST /api/workflow-definitions:import</c>。读 <c>workflow-definitions.export</c> 导出的文件，每个定义在这一侧建一份草稿：同名的接着最大版本编号，没有的从版本 1 起；
/// 文件不认识即 <c>WORKFLOW_VALIDATION_137</c>，定义个数不在 1 到 100 之间即 <c>WORKFLOW_VALIDATION_138</c>；单个定义不合法只让它这一项失败，其余照常建成
/// 绑定的表单与可发起范围按这一侧核对（<c>WORKFLOW_VALIDATION_121</c> / <c>122</c>，如这一侧没有那个模板或版本）
/// </remarks>
/// <param name="catalog">定义目录</param>
/// <param name="forms">流程与表单的衔接（核对表单绑定）</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = WorkflowPermissions.DefinitionsCreate)]
public sealed class ImportWorkflowDefinitions(IWorkflowDefinitionCatalog catalog, WorkflowForms forms) : IOperation<ImportWorkflowDefinitionsRequest, ImportWorkflowDefinitionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "workflow-definitions.import";

    /// <inheritdoc />
    public async ValueTask<Result<ImportWorkflowDefinitionsResponse>> HandleAsync(ImportWorkflowDefinitionsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var read = WorkflowDefinitionPackage.Read(request.Content);
        if (!read.TryGetValue(out var documents))
        {
            return read.Error!;
        }

        var succeeded = new List<ImportedWorkflowDefinition>();
        var failed = new List<WorkflowDefinitionImportFailure>();
        // 一份一份地导，哪份不对只记那一份，其余照常建成草稿
        for (var index = 0; index < documents.Count; index++)
        {
            var document = documents[index];
            var name = document["name"] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
            var parsed = WorkflowDefinitions.Parse(document.ToJsonString(), WorkflowIds.ToEngine(Guid.CreateVersion7()));
            if (!parsed.TryGetValue(out var definition))
            {
                failed.Add(new WorkflowDefinitionImportFailure(index, name, parsed.Error!.Code, parsed.Error.LocalizedMessage()));
                continue;
            }

            var bound = await forms.BindAsync(definition, context).ConfigureAwait(false);
            if (bound.IsFailure)
            {
                failed.Add(new WorkflowDefinitionImportFailure(index, name, bound.Error!.Code, bound.Error.LocalizedMessage()));
                continue;
            }

            // 同名已有定义时目录接着编版本号，不覆盖现有的
            var created = await catalog.CreateAsync(definition, context.CancellationToken).ConfigureAwait(false);
            if (created.TryGetValue(out var draft))
            {
                succeeded.Add(new ImportedWorkflowDefinition(index, WorkflowIds.ToContract(draft.Id), draft.Name.Value, draft.Version));
            }
            else
            {
                failed.Add(new WorkflowDefinitionImportFailure(index, name, created.Error!.Code, created.Error.LocalizedMessage()));
            }
        }

        return new ImportWorkflowDefinitionsResponse(succeeded, failed);
    }
}

/// <summary>
/// 流程定义导出文件的格式
/// </summary>
/// <remarks>
/// 一个 JSON 对象：<c>format</c> 固定为 <see cref="Format"/>，<c>revision</c> 是格式修订号，<c>exportedAt</c> 是导出时间，<c>definitions</c> 是各定义的 WorkflowJson（去掉 <see cref="SystemFields"/>）
/// </remarks>
public static class WorkflowDefinitionPackage
{
    /// <summary>
    /// 文件格式的标识
    /// </summary>
    public const string Format = "xihan.workflow-definitions";

    /// <summary>
    /// 格式修订号
    /// </summary>
    /// <remarks>
    /// 改格式时加 1；导入只认相同的修订号
    /// </remarks>
    public const int Revision = 1;

    /// <summary>
    /// 一个文件里定义个数的上限
    /// </summary>
    public const int MaxDefinitions = 100;

    /// <summary>
    /// 文件内容的最大长度（字符）
    /// </summary>
    public const int MaxLength = 10_000_000;

    /// <summary>
    /// 由目录分配的字段：导出时去掉，导入时也不读
    /// </summary>
    public static IReadOnlyList<string> SystemFields { get; } = ["id", "version", "status", "tenantId", "createdAt", "publishedAt"];

    private static readonly JsonSerializerOptions _indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All),
    };

    /// <summary>
    /// 写出导出文件
    /// </summary>
    /// <param name="definitions">定义</param>
    /// <param name="exportedAt">导出时间</param>
    /// <returns>文件内容</returns>
    public static string Write(IReadOnlyList<WorkflowDefinition> definitions, DateTimeOffset exportedAt)
    {
        ArgumentNullException.ThrowIfNull(definitions);
        var items = new JsonArray();
        foreach (var definition in definitions)
        {
            var document = (JsonObject)JsonNode.Parse(WorkflowJson.Serialize(definition))!;
            // 去掉由目录分配的字段，导入时会重新分配
            Strip(document);
            items.Add(document);
        }

        var package = new JsonObject
        {
            ["format"] = Format,
            ["revision"] = Revision,
            ["exportedAt"] = exportedAt.ToString("O", CultureInfo.InvariantCulture),
            ["definitions"] = items,
        };
        return package.ToJsonString(_indented);
    }

    /// <summary>
    /// 读导出文件，取出各定义的文档（已去掉 <see cref="SystemFields"/>）
    /// </summary>
    /// <param name="content">文件内容</param>
    /// <returns>各定义的文档；不认识的文件为 <c>WORKFLOW_VALIDATION_137</c>，个数不对为 <c>WORKFLOW_VALIDATION_138</c></returns>
    public static Result<IReadOnlyList<JsonObject>> Read(string content)
    {
        ArgumentNullException.ThrowIfNull(content);
        JsonObject? package;
        // 不是 JSON 与不是对象一视同仁，都当作不认识的文件
        try
        {
            package = JsonNode.Parse(content) as JsonObject;
        }
        catch (JsonException)
        {
            package = null;
        }

        // 格式标识、修订号与定义数组都对得上才收，修订号不同的不猜着读
        if (package is null
            || !(package["format"] is JsonValue format && format.TryGetValue<string>(out var formatText) && string.Equals(formatText, Format, StringComparison.Ordinal))
            || !(package["revision"] is JsonValue revision && revision.TryGetValue<int>(out var revisionNumber) && revisionNumber == Revision)
            || package["definitions"] is not JsonArray items
            || items.Any(static item => item is not JsonObject))
        {
            return Error.Validation(WorkflowErrors.DefinitionImportInvalid, WorkflowMessages.DefinitionImportInvalid);
        }

        if (items.Count is 0 or > MaxDefinitions)
        {
            return Error.Validation(WorkflowErrors.DefinitionImportCount, WorkflowMessages.DefinitionImportCount, MessageArguments.Of(("max", MaxDefinitions)));
        }

        var documents = new List<JsonObject>(items.Count);
        foreach (var item in items)
        {
            var document = (JsonObject)item!;
            // 手改过的文件可能带着这些字段，同样去掉
            Strip(document);
            documents.Add(document);
        }

        return documents;
    }

    /// <summary>
    /// 去掉由目录分配的字段
    /// </summary>
    /// <param name="document">定义文档，就地改</param>
    private static void Strip(JsonObject document)
    {
        foreach (var field in SystemFields)
        {
            document.Remove(field);
        }
    }
}
