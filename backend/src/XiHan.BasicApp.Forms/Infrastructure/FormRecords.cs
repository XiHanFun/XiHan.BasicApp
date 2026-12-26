// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json.Nodes;
using SqlSugar;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Files;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Forms.Domain.Entities;
using XiHan.BasicApp.Forms.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Infrastructure;

/// <summary>
/// 表单模板与单据的对外实现
/// </summary>
/// <remarks>
/// 都在调用方这一侧、调用方的事务里；模板只取启用且已发布的版本，单据按流程实例一对一，写回带并发戳按条件更新
/// </remarks>
/// <param name="rows">按侧读写</param>
/// <param name="templates">模板规则</param>
/// <param name="attachments">文件字段的附件</param>
/// <param name="options">选项来源</param>
/// <param name="unitOfWork">工作单元</param>
/// <param name="ids">标识生成器</param>
/// <param name="clock">时钟</param>
public sealed class FormRecords(SideRows rows, FormTemplateService templates, FormAttachments attachments, FormOptionCatalog options, SqlSugarUnitOfWork unitOfWork, IIdGenerator<Guid> ids, TimeProvider clock) : IFormRecords
{
    private const int TitleLength = 512;

    /// <inheritdoc />
    public async ValueTask<Result<IReadOnlyList<FormTemplateSummary>>> ListPublishedAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        // 启用且发布过的模板；草稿文档大又用不上，不取
        var published = await rows.Query<SysFormTemplate>(side)
            .Where(t => t.Status == FormTemplateStatus.Active && t.PublishedVersion > 0)
            .IgnoreColumns(t => t.DraftSchema)
            .OrderBy(t => t.Order, OrderByType.Asc).OrderBy(t => t.TemplateCode, OrderByType.Asc)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        if (published.Count == 0)
        {
            return Result.Success<IReadOnlyList<FormTemplateSummary>>([]);
        }

        // 一次查回这些模板的各个版本（不带文档），挑出各自最新发布的那一版读字段摘要
        var templateIds = published.Select(static t => t.Id).ToList();
        var versions = await rows.Records<SysFormTemplateVersion>(side)
            .Where(v => templateIds.Contains(v.TemplateId))
            .IgnoreColumns(v => v.Schema)
            .ToListAsync(context.CancellationToken).ConfigureAwait(false);
        var latest = versions.ToDictionary(static v => (v.TemplateId, v.Version));
        IReadOnlyList<FormTemplateSummary> summaries = published
            // 版本行不在的给不出字段，略过
            .Where(t => latest.ContainsKey((t.Id, t.PublishedVersion)))
            .Select(t => new FormTemplateSummary(t.Id, t.TemplateCode, t.TemplateName, t.Category, t.PublishedVersion, FormTemplateService.FieldsOf(latest[(t.Id, t.PublishedVersion)])))
            .ToList();
        return Result.Success(summaries);
    }

    /// <inheritdoc />
    public async ValueTask<Result<FormTemplateInfo>> FindPublishedAsync(string code, int? version, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        var found = await rows.Query<SysFormTemplate>(side).Where(t => t.TemplateCode == code).IgnoreColumns(t => t.DraftSchema).Take(1).ToListAsync(context.CancellationToken).ConfigureAwait(false);
        // 已停用或从没发布过的，对调用方来说等于没有
        if (found.Count == 0 || found[0].Status != FormTemplateStatus.Active || found[0].PublishedVersion == 0)
        {
            return Error.NotFound(FormsErrors.VersionNotFound, FormsMessages.TemplateUnavailable, MessageArguments.Of(("code", code)));
        }

        var template = found[0];
        // 没指定版本就取最新发布的；指定的要在已发布的范围内
        var target = version ?? template.PublishedVersion;
        if (target < 1 || target > template.PublishedVersion || !(await templates.VersionAsync(side, template.Id, target, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var published))
        {
            return Error.NotFound(FormsErrors.VersionNotFound, FormsMessages.VersionNotFound, MessageArguments.Of(("code", code), ("version", target)));
        }

        return new FormTemplateInfo(template.Id, template.TemplateCode, template.TemplateName, template.Category, published.Version, published.Schema, FormTemplateService.FieldsOf(published));
    }

    /// <inheritdoc />
    public async ValueTask<Result<JsonObject>> PrepareAsync(FormTemplateInfo form, FormAccess access, JsonObject submitted, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(form);
        var parsed = FormSchema.Parse(form.Schema);
        if (!parsed.TryGetValue(out var schema))
        {
            return parsed.Error!;
        }

        // 发起时还没有单据，拿模板的初始值当作当前数据来比对与合并
        var merged = await MergeAsync(schema, access, schema.Initial(), existing: null, submitted, context).ConfigureAwait(false);
        return merged.TryGetValue(out var result) ? result.Data : merged.Error!;
    }

    /// <inheritdoc />
    public async ValueTask<Result<AttachmentFile>> UploadAttachmentAsync(string schema, FormAccess access, FormAttachmentUpload upload, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var parsed = FormSchema.Parse(schema);
        return parsed.TryGetValue(out var document) ? await attachments.UploadAsync(document, access, upload, context).ConfigureAwait(false) : parsed.Error!;
    }

    /// <inheritdoc />
    public async ValueTask<Result<AttachmentLink>> SignAttachmentAsync(FormRecordInfo record, FormAccess access, Guid fileId, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(record);
        var parsed = FormSchema.Parse(record.Schema);
        return parsed.TryGetValue(out var document) ? await attachments.SignAsync(document, access, record.Data, fileId, context).ConfigureAwait(false) : parsed.Error!;
    }

    /// <inheritdoc />
    public async ValueTask<Result> CreateRecordAsync(FormRecordDraft draft, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(draft);
        ArgumentNullException.ThrowIfNull(context);
        var record = new SysFormRecord
        {
            Id = ids.NewId(),
            // 抄下所用的模板与版本：之后模板改了、停用或删了，单据仍按这一版渲染与校验
            TenantId = SideRows.SideOf(context),
            TemplateId = draft.Template.Id,
            TemplateCode = draft.Template.Code,
            TemplateName = draft.Template.Name,
            TemplateVersion = draft.Template.Version,
            // 超过列长就截断，不因标题太长让发起失败
            Title = Texts.Clip(draft.Title, TitleLength),
            Data = draft.Data.ToJsonString(),
            WorkflowInstanceId = draft.InstanceId,
            WorkflowDefinitionName = draft.DefinitionName,
            SubmitterId = draft.SubmitterId,
        };
        await rows.InsertAsync(record, context.CancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <inheritdoc />
    public async ValueTask<Result<Maybe<FormRecordInfo>>> FindRecordAsync(Guid instanceId, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        // 这个流程没绑表单，不是错误
        if (!(await RecordOfAsync(side, instanceId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var record))
        {
            return Maybe.None<FormRecordInfo>();
        }

        // 按单据记下的版本取文档，不取最新版
        var schema = await SchemaOfAsync(side, record, context.CancellationToken).ConfigureAwait(false);
        if (!schema.TryGetValue(out var version))
        {
            return schema.Error!;
        }

        return Maybe.Some(new FormRecordInfo(record.Id, record.TemplateId, record.TemplateCode, record.TemplateName, record.TemplateVersion, version.Schema, record.Title, DataOf(record), record.CreatedAt));
    }

    /// <inheritdoc />
    public async ValueTask<Result<JsonObject>> ApplyAsync(Guid instanceId, FormAccess access, JsonObject submitted, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var side = SideRows.SideOf(context);
        if (!(await RecordOfAsync(side, instanceId, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var record))
        {
            return Error.NotFound(FormsErrors.RecordNotFound, FormsMessages.RecordNotFound, MessageArguments.Of(("id", instanceId)));
        }

        // 按单据记下的版本取规则，以单据现在的数据为底合并；不可写的字段被改会在合并时拒绝
        var found = await SchemaOfAsync(side, record, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var version))
        {
            return found.Error!;
        }

        var parsed = FormSchema.Parse(version.Schema);
        if (!parsed.TryGetValue(out var schema))
        {
            return parsed.Error!;
        }

        var data = DataOf(record);
        var merged = await MergeAsync(schema, access, data, data, submitted, context).ConfigureAwait(false);
        if (!merged.TryGetValue(out var result))
        {
            return merged.Error!;
        }

        // 什么都没改就不写库，并发戳也不动
        if (result.Changed.Count == 0)
        {
            return result.Changed;
        }

        // 换上新的并发戳，按读到的旧戳匹配着更新：期间别人写过就一行也更新不到，返回冲突
        await unitOfWork.EnsureTransactionAsync(context.CancellationToken).ConfigureAwait(false);
        var id = record.Id;
        var stamp = record.ConcurrencyStamp;
        record.Data = result.Data.ToJsonString();
        record.ModifiedAt = clock.GetUtcNow();
        record.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        var affected = await unitOfWork.ConnectionFor(typeof(SysFormRecord)).Updateable(record)
            .Where(r => r.Id == id && r.TenantId == side && r.ConcurrencyStamp == stamp && !r.IsDeleted)
            .ExecuteCommandAsync(context.CancellationToken).ConfigureAwait(false);
        return affected == 1 ? result.Changed : Error.Conflict(FormsErrors.StaleRecord, FormsMessages.RecordStale);
    }

    /// <summary>
    /// 核对附件与选项、合并提交的数据
    /// </summary>
    /// <param name="schema">模板</param>
    /// <param name="access">字段权限</param>
    /// <param name="current">当前的整份数据，发起时是模板的初始值</param>
    /// <param name="existing">单据里已有的数据，发起时还没有单据，为空</param>
    /// <param name="submitted">提交的数据</param>
    /// <param name="context">调用上下文</param>
    /// <returns>合并后的整份数据与这次改了的字段</returns>
    private async Task<Result<FormMerge>> MergeAsync(FormSchema schema, FormAccess access, JsonObject current, JsonObject? existing, JsonObject submitted, InvocationContext context)
    {
        var settled = await attachments.SettleAsync(schema, access, current, submitted, context).ConfigureAwait(false);
        if (!settled.TryGetValue(out var changes))
        {
            return settled.Error!;
        }

        var merged = FormValues.Merge(schema, access, current, changes.Submitted);
        if (!merged.TryGetValue(out var result))
        {
            return merged;
        }

        // 从来源取选项的字段，新选的值要真的在来源里
        var selected = await options.CheckValuesAsync(schema, access, result.Data, existing, context).ConfigureAwait(false);
        if (selected.IsFailure)
        {
            return selected.Error!;
        }

        // 整份数据都合格了才留下附件，随调用方的事务一起提交或回滚
        var kept = await attachments.KeepAsync(changes.Added, context).ConfigureAwait(false);
        return kept.IsFailure ? kept.Error! : merged;
    }

    /// <summary>
    /// 取流程实例的单据
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="instanceId">流程实例</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>单据，这个实例没有单据时为空</returns>
    private async Task<Maybe<SysFormRecord>> RecordOfAsync(string side, Guid instanceId, CancellationToken cancellationToken)
    {
        var found = await rows.Query<SysFormRecord>(side).Where(r => r.WorkflowInstanceId == instanceId).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.Count == 0 ? Maybe.None<SysFormRecord>() : Maybe.Some(found[0]);
    }

    /// <summary>
    /// 取单据所用的模板版本
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="record">单据</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模板版本，版本行不在即 <c>FORMS_NOTFOUND_002</c></returns>
    private async Task<Result<SysFormTemplateVersion>> SchemaOfAsync(string side, SysFormRecord record, CancellationToken cancellationToken)
    {
        var version = await templates.VersionAsync(side, record.TemplateId, record.TemplateVersion, cancellationToken).ConfigureAwait(false);
        return version.TryGetValue(out var found)
            ? found
            : Error.NotFound(FormsErrors.VersionNotFound, FormsMessages.VersionNotFound, MessageArguments.Of(("code", record.TemplateCode), ("version", record.TemplateVersion)));
    }

    /// <summary>
    /// 单据里存的表单数据
    /// </summary>
    /// <param name="record">单据</param>
    /// <returns>表单数据，存的不是 JSON 对象时给空对象</returns>
    private static JsonObject DataOf(SysFormRecord record) => JsonNode.Parse(record.Data) as JsonObject ?? [];
}
