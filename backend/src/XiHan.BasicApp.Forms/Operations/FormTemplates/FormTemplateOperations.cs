// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.Paging;
using XiHan.BasicApp.Forms.Domain.Entities;
using XiHan.BasicApp.Forms.Domain.Services;
using XiHan.BasicApp.Forms.Queries;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Operations.FormTemplates;

/// <summary>
/// 表单模板列表
/// </summary>
/// <remarks>
/// <c>POST /api/form-templates:list</c>。只看调用方一侧，不带草稿文档；筛选与排序见 <see cref="FormTemplateQueries"/>
/// </remarks>
/// <param name="queries">模板查询</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = FormsPermissions.TemplatesRead)]
public sealed class ListFormTemplates(FormTemplateQueries queries) : IOperation<PageRequest, PageResult<FormTemplateResponse>>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.list";

    /// <inheritdoc />
    public ValueTask<Result<PageResult<FormTemplateResponse>>> HandleAsync(PageRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        return queries.ListAsync(request, context);
    }
}

/// <summary>
/// 表单模板详情
/// </summary>
/// <remarks>
/// <c>GET /api/form-templates/{id}</c>。带草稿文档
/// </remarks>
/// <param name="service">模板规则</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = FormsPermissions.TemplatesRead)]
public sealed class GetFormTemplate(FormTemplateService service) : IOperation<FormTemplateIdRequest, FormTemplateDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.get";

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateDetailResponse>> HandleAsync(FormTemplateIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(SideRows.SideOf(context), request.Id, context.CancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var template) ? FormTemplateDetailResponse.From(template) : found.Error!;
    }
}

/// <summary>
/// 新建表单模板
/// </summary>
/// <remarks>
/// <c>POST /api/form-templates</c>。编码本侧已有 <c>FORMS_CONFLICT_001</c>（并发重复由部分唯一索引兜住）；文档不合格式 <c>FORMS_VALIDATION_001</c>；新模板没有已发布版本
/// </remarks>
/// <param name="service">模板规则</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = FormsPermissions.TemplatesCreate)]
public sealed class CreateFormTemplate(FormTemplateService service, IIdGenerator<Guid> ids) : IOperation<CreateFormTemplateRequest, FormTemplateDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.create";

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateDetailResponse>> HandleAsync(CreateFormTemplateRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var code = request.TemplateCode.Trim();
        // 没给文档就从空白草稿开始
        var schema = string.IsNullOrWhiteSpace(request.DraftSchema) ? FormSchema.Empty : request.DraftSchema;
        var parsed = FormSchema.Parse(schema);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        // 本侧同一个编码只能有一张模板
        if (await service.CodeTakenAsync(side, code, context.CancellationToken).ConfigureAwait(false))
        {
            return Error.Conflict(FormsErrors.TemplateCodeTaken, FormsMessages.TemplateCodeTaken, MessageArguments.Of(("code", code)));
        }

        // 新模板只有草稿，发布之后才能被流程选用
        var template = new SysFormTemplate
        {
            Id = ids.NewId(),
            TemplateCode = code,
            TemplateName = request.TemplateName.Trim(),
            Category = Texts.Trimmed(request.Category),
            Description = Texts.Trimmed(request.Description),
            DraftSchema = schema,
            Order = request.Order,
        };
        await service.InsertAsync(side, template, context.CancellationToken).ConfigureAwait(false);
        return FormTemplateDetailResponse.From(template);
    }
}

/// <summary>
/// 修改表单模板
/// </summary>
/// <remarks>
/// <c>PUT /api/form-templates/{id}</c>。改草稿与元数据，已发布的版本不变；文档不合格式 <c>FORMS_VALIDATION_001</c>，并发戳不对 <c>FORMS_CONFLICT_004</c>
/// </remarks>
/// <param name="service">模板规则</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = FormsPermissions.TemplatesUpdate)]
public sealed class UpdateFormTemplate(FormTemplateService service) : IOperation<UpdateFormTemplateRequest, FormTemplateDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.update";

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateDetailResponse>> HandleAsync(UpdateFormTemplateRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        // 先核对文档，不合格式的草稿不落库
        var parsed = FormSchema.Parse(request.DraftSchema);
        if (parsed.IsFailure)
        {
            return parsed.Error!;
        }

        var found = await service.FindAsync(SideRows.SideOf(context), request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var template))
        {
            return found.Error!;
        }

        // 只改元数据与草稿，已发布的版本不动；并发戳不对说明别人先改过，返回冲突
        template.TemplateName = request.TemplateName.Trim();
        template.Category = Texts.Trimmed(request.Category);
        template.Description = Texts.Trimmed(request.Description);
        template.DraftSchema = request.DraftSchema;
        template.Order = request.Order;
        var saved = await service.SaveAsync(template, request.ConcurrencyStamp, context.CancellationToken).ConfigureAwait(false);
        return saved.IsSuccess ? FormTemplateDetailResponse.From(template) : saved.Error!;
    }
}

/// <summary>
/// 发布表单模板
/// </summary>
/// <remarks>
/// <c>POST /api/form-templates/{id}:publish</c>。把草稿复制成新版本（版本号加一）：草稿不合格式或没有字段 <c>FORMS_VALIDATION_001</c>，
/// 有字段的选项来源用不了 <c>FORMS_VALIDATION_006</c>，与最新版本相同 <c>FORMS_CONFLICT_003</c>，并发戳不对 <c>FORMS_CONFLICT_004</c>；停用的模板也能发布，启用后即可被流程使用
/// </remarks>
/// <param name="service">模板规则</param>
/// <param name="ids">标识生成器</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = FormsPermissions.TemplatesUpdate)]
public sealed class PublishFormTemplate(FormTemplateService service, IIdGenerator<Guid> ids) : IOperation<PublishFormTemplateRequest, FormTemplateDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.publish";

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateDetailResponse>> HandleAsync(PublishFormTemplateRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(SideRows.SideOf(context), request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var template))
        {
            return found.Error!;
        }

        // 草稿能不能用、与最新版本有没有出入由模板规则核对，通过后版本加一并留下这一版的快照
        var published = await service.PublishAsync(template, request.ConcurrencyStamp, ids.NewId(), context).ConfigureAwait(false);
        return published.IsSuccess ? FormTemplateDetailResponse.From(template) : published.Error!;
    }
}

/// <summary>
/// 启用或停用表单模板
/// </summary>
/// <remarks>
/// <c>POST /api/form-templates/{id}:set-status</c>。停用后新流程不能绑定、已绑定的流程不能发起，已有的单据照常显示；并发戳不对 <c>FORMS_CONFLICT_004</c>
/// </remarks>
/// <param name="service">模板规则</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = FormsPermissions.TemplatesUpdate)]
public sealed class SetFormTemplateStatus(FormTemplateService service) : IOperation<SetFormTemplateStatusRequest, FormTemplateDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.set-status";

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateDetailResponse>> HandleAsync(SetFormTemplateStatusRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var found = await service.FindAsync(SideRows.SideOf(context), request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var template))
        {
            return found.Error!;
        }

        // 只切启停：停用后新发起的流程取不到它，已有单据照旧按记下的版本用
        template.Status = request.Status;
        var saved = await service.SaveAsync(template, request.ConcurrencyStamp, context.CancellationToken).ConfigureAwait(false);
        return saved.IsSuccess ? FormTemplateDetailResponse.From(template) : saved.Error!;
    }
}

/// <summary>
/// 批量删除表单模板
/// </summary>
/// <remarks>
/// <c>DELETE /api/form-templates?ids=...</c>。逐项：不存在 <c>FORMS_NOTFOUND_001</c>，仍在启用 <c>FORMS_CONFLICT_002</c>。软删除，版本与单据都保留，同编码可以重建
/// </remarks>
/// <param name="service">模板规则</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, Permission = FormsPermissions.TemplatesDelete)]
public sealed class DeleteFormTemplates(FormTemplateService service) : IOperation<FormTemplateIdsRequest, BatchResult>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.delete";

    /// <inheritdoc />
    public async ValueTask<Result<BatchResult>> HandleAsync(FormTemplateIdsRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐个处理、各记各的结果，一个删不了不影响其余
        foreach (var id in request.Ids.Distinct())
        {
            var found = await service.FindAsync(side, id, context.CancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(out var template))
            {
                failed.Add(BatchFailure.From(id, found.Error!));
                continue;
            }

            // 启用中的不能直接删，先停用
            if (template.Status == FormTemplateStatus.Active)
            {
                failed.Add(new BatchFailure(id, FormsErrors.TemplateEnabled, FormsMessages.TemplateEnabled.L()));
                continue;
            }

            await service.RemoveAsync(template, context.CancellationToken).ConfigureAwait(false);
            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }
}

/// <summary>
/// 表单模板的版本列表
/// </summary>
/// <remarks>
/// <c>GET /api/form-templates/{id}:list-versions</c>。按版本降序，不带文档
/// </remarks>
/// <param name="service">模板规则</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Permission = FormsPermissions.TemplatesRead)]
public sealed class ListFormTemplateVersions(FormTemplateService service) : IOperation<FormTemplateIdRequest, FormTemplateVersionsResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.list-versions";

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateVersionsResponse>> HandleAsync(FormTemplateIdRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var found = await service.FindAsync(side, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var template))
        {
            return found.Error!;
        }

        // 列表不带文档，某一版的文档走 form-templates.get-version
        var versions = await service.VersionsAsync(side, template.Id, context.CancellationToken).ConfigureAwait(false);
        return new FormTemplateVersionsResponse(versions.Select(FormTemplateVersionResponse.From).ToList());
    }
}

/// <summary>
/// 表单模板的一个已发布版本
/// </summary>
/// <remarks>
/// <c>GET /api/form-templates/{id}:get-version</c>。带文档；没有这个版本 <c>FORMS_NOTFOUND_002</c>
/// </remarks>
/// <param name="service">模板规则</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Permission = FormsPermissions.TemplatesRead)]
public sealed class GetFormTemplateVersion(FormTemplateService service) : IOperation<GetFormTemplateVersionRequest, FormTemplateVersionDetailResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.get-version";

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateVersionDetailResponse>> HandleAsync(GetFormTemplateVersionRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        // 先确认模板属于本侧，再取它的版本
        var found = await service.FindAsync(side, request.Id, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var template))
        {
            return found.Error!;
        }

        if (!(await service.VersionAsync(side, template.Id, request.Version, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var version))
        {
            return Error.NotFound(FormsErrors.VersionNotFound, FormsMessages.VersionNotFound, MessageArguments.Of(("code", template.TemplateCode), ("version", request.Version)));
        }

        return FormTemplateVersionDetailResponse.From(template, version);
    }
}

/// <summary>
/// 字段能用的选项来源
/// </summary>
/// <remarks>
/// <c>GET /api/form-templates:list-option-sources</c>。设计器里「选项来源」的下拉：用户、部门、本侧与平台启用的字典，以及别的包登记的来源
/// </remarks>
/// <param name="options">选项来源</param>
[Operation(Id, Stability = Stability.Preview, Expose = Expose.Http, ReadOnly = true, Permission = FormsPermissions.TemplatesRead)]
public sealed class ListFormOptionSources(FormOptionCatalog options) : IOperation<ListFormOptionSourcesRequest, FormOptionSourcesResponse>
{
    /// <summary>
    /// 操作 ID
    /// </summary>
    public const string Id = "form-templates.list-option-sources";

    /// <inheritdoc />
    public async ValueTask<Result<FormOptionSourcesResponse>> HandleAsync(ListFormOptionSourcesRequest request, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return new FormOptionSourcesResponse(await options.SourcesAsync(context).ConfigureAwait(false));
    }
}
