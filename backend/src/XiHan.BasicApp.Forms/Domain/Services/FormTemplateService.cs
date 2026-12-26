// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using SqlSugar;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.BasicApp.Forms.Domain.Entities;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Domain.Services;

/// <summary>
/// 表单模板的读写规则
/// </summary>
/// <remarks>
/// 只读写调用方这一侧，别的一侧的模板当作不存在；草稿的修改与发布带并发戳按条件更新，戳不对即 <c>FORMS_CONFLICT_004</c>
/// 发布把草稿复制成新版本：草稿须合格式、至少有一个字段、用到的选项来源都在，与最新版本相同即没有可发布的改动
/// </remarks>
/// <param name="rows">按侧读写</param>
/// <param name="options">选项来源</param>
/// <param name="unitOfWork">工作单元</param>
/// <param name="clock">时钟</param>
public sealed class FormTemplateService(SideRows rows, FormOptionCatalog options, SqlSugarUnitOfWork unitOfWork, TimeProvider clock)
{
    /// <summary>
    /// 模板编码的文法
    /// </summary>
    /// <remarks>
    /// 字母或数字开头，只含字母、数字、<c>.</c>、<c>_</c>、<c>-</c>，不超过 100 个字符
    /// </remarks>
    public const string CodePattern = "^[A-Za-z0-9][A-Za-z0-9._-]{0,99}$";

    /// <summary>
    /// 按 ID 取这一侧的模板
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="id">模板 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>模板，别的一侧的或不存在即 <c>FORMS_NOTFOUND_001</c></returns>
    public async ValueTask<Result<SysFormTemplate>> FindAsync(string side, Guid id, CancellationToken cancellationToken)
    {
        var found = await rows.FindAsync<SysFormTemplate>(side, id, cancellationToken).ConfigureAwait(false);
        return found.TryGetValue(out var template) ? template : NotFound(id);
    }

    /// <summary>
    /// 这一侧是否已有同编码的模板
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="code">模板编码</param>
    /// <param name="cancellationToken">取消令牌</param>
    public Task<bool> CodeTakenAsync(string side, string code, CancellationToken cancellationToken)
        => rows.Query<SysFormTemplate>(side).Where(t => t.TemplateCode == code).AnyAsync(cancellationToken);

    /// <summary>
    /// 新建模板
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="template">模板（已填好 ID 与各字段）</param>
    /// <param name="cancellationToken">取消令牌</param>
    public Task InsertAsync(string side, SysFormTemplate template, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);
        template.TenantId = side;
        return rows.InsertAsync(template, cancellationToken);
    }

    /// <summary>
    /// 按读到的并发戳写回模板
    /// </summary>
    /// <param name="template">改过的模板</param>
    /// <param name="stamp">调用方读到的并发戳</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写成为成功，模板在读取之后被改过即 <c>FORMS_CONFLICT_004</c></returns>
    public async ValueTask<Result> SaveAsync(SysFormTemplate template, string stamp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(template);
        await unitOfWork.EnsureTransactionAsync(cancellationToken).ConfigureAwait(false);
        var id = template.Id;
        var side = template.TenantId;
        template.ModifiedAt = clock.GetUtcNow();
        template.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        // 条件更新：库里的戳还是调用方读到的那个才写得进，被别人先改过就一行都改不到
        var affected = await unitOfWork.ConnectionFor(typeof(SysFormTemplate)).Updateable(template)
            .Where(t => t.Id == id && t.TenantId == side && t.ConcurrencyStamp == stamp && !t.IsDeleted)
            .ExecuteCommandAsync(cancellationToken).ConfigureAwait(false);
        return affected == 1 ? Result.Success() : Error.Conflict(FormsErrors.StaleTemplate, FormsMessages.StaleTemplate);
    }

    /// <summary>
    /// 软删除模板
    /// </summary>
    /// <remarks>
    /// 版本与单据都保留，同编码可以重建
    /// </remarks>
    /// <param name="template">模板</param>
    /// <param name="cancellationToken">取消令牌</param>
    public Task RemoveAsync(SysFormTemplate template, CancellationToken cancellationToken) => rows.SoftDeleteAsync(template, cancellationToken);

    /// <summary>
    /// 把草稿发布成新版本
    /// </summary>
    /// <param name="template">模板</param>
    /// <param name="stamp">调用方读到的并发戳</param>
    /// <param name="versionId">新版本的 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>新版本；草稿不合格式或没有字段 <c>FORMS_VALIDATION_001</c>，选项来源用不了 <c>FORMS_VALIDATION_006</c>，与最新版本相同 <c>FORMS_CONFLICT_003</c>，戳不对 <c>FORMS_CONFLICT_004</c></returns>
    public async ValueTask<Result<SysFormTemplateVersion>> PublishAsync(SysFormTemplate template, string stamp, Guid versionId, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(context);
        var cancellationToken = context.CancellationToken;
        // 读出来的戳已经不对，草稿就不是调用方看到的那一份，不发布
        if (!string.Equals(template.ConcurrencyStamp, stamp, StringComparison.Ordinal))
        {
            return Error.Conflict(FormsErrors.StaleTemplate, FormsMessages.StaleTemplate);
        }

        var parsed = FormSchema.Parse(template.DraftSchema);
        if (!parsed.TryGetValue(out var schema))
        {
            return parsed.Error!;
        }

        // 一个数据字段都没有的表单没有东西可填
        if (schema.Fields.Count == 0)
        {
            return Error.Validation(FormsErrors.SchemaInvalid, FormsMessages.SchemaNoFields);
        }

        // 选项来源写错或已停用，员工打开就没得选，在发布时拦下
        var sources = await options.CheckSourcesAsync(schema, context).ConfigureAwait(false);
        if (sources.IsFailure)
        {
            return sources.Error!;
        }

        // 与最新版本一字不差，没有可发布的改动
        if (template.PublishedVersion > 0
            && (await VersionAsync(template.TenantId, template.Id, template.PublishedVersion, cancellationToken).ConfigureAwait(false)).TryGetValue(out var latest)
            && string.Equals(latest.Schema, template.DraftSchema, StringComparison.Ordinal))
        {
            return Error.Conflict(FormsErrors.NothingToPublish, FormsMessages.NothingToPublish);
        }

        // 先按戳写回版本号：两个人同时发布时只有一个写得进，版本号不会撞
        template.PublishedVersion++;
        var saved = await SaveAsync(template, stamp, cancellationToken).ConfigureAwait(false);
        if (saved.IsFailure)
        {
            return saved.Error!;
        }

        // 再追加版本：文档与字段摘要就此定格，之后改草稿不影响已发布的
        var version = new SysFormTemplateVersion
        {
            Id = versionId,
            TenantId = template.TenantId,
            TemplateId = template.Id,
            Version = template.PublishedVersion,
            Schema = template.DraftSchema,
            Fields = JsonSerializer.Serialize(schema.Summary(), FormsJsonContext.Default.IReadOnlyListFormFieldInfo),
        };
        await rows.AppendAsync(version, cancellationToken).ConfigureAwait(false);
        return version;
    }

    /// <summary>
    /// 取模板的某个版本
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="templateId">模板 ID</param>
    /// <param name="version">版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async ValueTask<Maybe<SysFormTemplateVersion>> VersionAsync(string side, Guid templateId, int version, CancellationToken cancellationToken)
    {
        var found = await rows.Records<SysFormTemplateVersion>(side).Where(v => v.TemplateId == templateId && v.Version == version).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return found.Count == 0 ? Maybe.None<SysFormTemplateVersion>() : Maybe.Some(found[0]);
    }

    /// <summary>
    /// 模板的全部版本（不带文档）
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="templateId">模板 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按版本降序</returns>
    public Task<List<SysFormTemplateVersion>> VersionsAsync(string side, Guid templateId, CancellationToken cancellationToken)
        => rows.Records<SysFormTemplateVersion>(side).Where(v => v.TemplateId == templateId).IgnoreColumns(v => v.Schema).OrderBy(v => v.Version, OrderByType.Desc).ToListAsync(cancellationToken);

    /// <summary>
    /// 版本记下的字段摘要
    /// </summary>
    /// <param name="version">版本</param>
    public static IReadOnlyList<FormFieldInfo> FieldsOf(SysFormTemplateVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return JsonSerializer.Deserialize(version.Fields, FormsJsonContext.Default.IReadOnlyListFormFieldInfo) ?? [];
    }

    /// <summary>
    /// 模板不存在
    /// </summary>
    /// <param name="id">模板 ID</param>
    public static Error NotFound(Guid id) => Error.NotFound(FormsErrors.TemplateNotFound, FormsMessages.TemplateNotFound, MessageArguments.Of(("id", id)));
}
