// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using System.Text.Json.Nodes;
using XiHan.BasicApp.Contracts.Files;
using XiHan.BasicApp.Contracts.Forms;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Forms.Domain.Services;

/// <summary>
/// 表单里文件字段的附件（作用域）
/// </summary>
/// <remarks>
/// 选了文件就先上传成带有效期的附件，提交时核对过再留下，没提交的由临时文件清理作业删掉
/// 提交的附件只认文件 ID：新加的须是本人经这里上传的，名称、大小与类型以文件记录为准；原来就在这个字段里的照原样留着，
/// 不能把别的字段里的挪进来（否则能借此看到隐藏字段里的文件）。谁能上传、谁能看由调用方给的字段权限决定，不要通用的文件权限
/// </remarks>
/// <param name="attachments">附件存取（没装 Files 时没有实现）</param>
public sealed class FormAttachments(IEnumerable<IAttachmentFiles> attachments)
{
    /// <summary>
    /// 附件的来源
    /// </summary>
    public const string Source = "workflow-form";

    /// <summary>
    /// 上传之后多久没提交就删掉
    /// </summary>
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromHours(24);

    private readonly IAttachmentFiles? _files = attachments.FirstOrDefault();

    /// <summary>
    /// 往一个文件字段上传
    /// </summary>
    /// <param name="schema">模板</param>
    /// <param name="access">上传人的字段权限</param>
    /// <param name="upload">字段与内容</param>
    /// <param name="context">调用上下文</param>
    /// <returns>新附件；字段不是文件字段、不可写或不收这种类型即失败</returns>
    public async Task<Result<AttachmentFile>> UploadAsync(FormSchema schema, FormAccess access, FormAttachmentUpload upload, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(upload);
        // 沿数据键一层层找到文件字段，任一层锁住都算不可写
        var keys = upload.Field.Split('.');
        var field = schema.Find(keys[0]);
        var writable = field is not null && FormValues.Writable(field, access);
        foreach (var key in keys.Skip(1))
        {
            field = field?.Rows?.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.Ordinal));
            writable = writable && field is { Locked: false };
        }

        if (field?.Files is not { } limits)
        {
            return Error.Validation(FormsErrors.FieldUnknown, FormsMessages.FieldUnknown, MessageArguments.Of(("field", upload.Field)));
        }

        if (!writable)
        {
            return Error.Denied(FormsErrors.FieldNotWritable, FormsMessages.FieldNotWritable, MessageArguments.Of(("field", field.Label)));
        }

        // 类型在上传时就挡住，不等填完整张表再报
        if (!limits.Accepts(upload.FileName, upload.ContentType))
        {
            return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.AttachmentType, MessageArguments.Of(("field", field.Label), ("name", upload.FileName), ("accept", string.Join(", ", limits.Accept))));
        }

        return _files is null
            ? Unavailable(field.Label)
            : await _files.UploadAsync(context, Source, upload.Content, upload.FileName, upload.ContentType, PendingLifetime).ConfigureAwait(false);
    }

    /// <summary>
    /// 核对提交的附件，换成服务端的记录
    /// </summary>
    /// <remarks>
    /// 在合并之前调：换过之后，没动过的附件与单据里的一模一样，合并时才认得出没改。不可写的字段里认不出的附件原样留着，由合并报不可写
    /// </remarks>
    /// <param name="schema">模板</param>
    /// <param name="access">提交人的字段权限</param>
    /// <param name="current">当前的整份数据</param>
    /// <param name="submitted">提交的数据</param>
    /// <param name="context">调用上下文</param>
    /// <returns>换过附件的数据（新对象）与新加的附件；有一个不可用即失败</returns>
    public async Task<Result<FormAttachmentChanges>> SettleAsync(FormSchema schema, FormAccess access, JsonObject current, JsonObject submitted, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(submitted);
        var settled = (JsonObject)submitted.DeepClone();
        var pending = new List<PendingAttachment>();
        // 第一遍：原来就有的直接换成单据里的记录，新加的记下位置，等一起查
        foreach (var field in schema.Fields.Where(f => settled.ContainsKey(f.Key)))
        {
            var kept = new Dictionary<(string Path, Guid Id), JsonObject>();
            Collect(field, current[field.Key], field.Key, kept);
            var walked = Settle(field, settled[field.Key], field.Key, field.Label, FormValues.Writable(field, access), kept, pending);
            if (walked.IsFailure)
            {
                return walked.Error!;
            }
        }

        if (pending.Count == 0)
        {
            return new FormAttachmentChanges(settled, []);
        }

        // 第二遍：新加的要是本人经表单上传、还没过期的，名称、大小与类型都以文件记录为准
        var ids = pending.Select(static p => p.Id).Distinct().ToList();
        var found = _files is null ? new Dictionary<Guid, AttachmentFile>() : await _files.FindAsync(context, ids).ConfigureAwait(false);
        foreach (var item in pending)
        {
            if (!found.TryGetValue(item.Id, out var file) || !IsOwn(file, context))
            {
                return Unavailable(item.Label);
            }

            item.List[item.Index] = RecordOf(file);
        }

        return new FormAttachmentChanges(settled, ids);
    }

    /// <summary>
    /// 留下提交了的附件
    /// </summary>
    /// <remarks>
    /// 与单据写在同一个事务里：提交失败回滚后附件仍按原来的有效期清理
    /// </remarks>
    /// <param name="fileIds">新加的附件</param>
    /// <param name="context">调用上下文</param>
    /// <returns>有一个已不可用即失败</returns>
    public async Task<Result> KeepAsync(IReadOnlyCollection<Guid> fileIds, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        return fileIds.Count == 0 || _files is null ? Result.Success() : await _files.KeepAsync(context, Source, fileIds).ConfigureAwait(false);
    }

    /// <summary>
    /// 签出单据里一个附件的地址
    /// </summary>
    /// <param name="schema">单据所用的模板版本</param>
    /// <param name="access">查看人的字段权限</param>
    /// <param name="data">单据的整份数据</param>
    /// <param name="fileId">文件 ID</param>
    /// <param name="context">调用上下文</param>
    /// <returns>地址；附件不在单据里，或在对查看人隐藏的字段里时是同一个找不到，不透露它存在</returns>
    public async Task<Result<AttachmentLink>> SignAsync(FormSchema schema, FormAccess access, JsonObject data, Guid fileId, InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(access);
        ArgumentNullException.ThrowIfNull(data);
        var visible = new Dictionary<(string Path, Guid Id), JsonObject>();
        foreach (var field in schema.Fields.Where(f => access.Of(f.Key) != FormFieldAccess.Hidden))
        {
            Collect(field, data[field.Key], field.Key, visible);
        }

        return _files is null || !visible.Keys.Any(k => k.Id == fileId)
            ? Error.NotFound(FormsErrors.AttachmentNotFound, FormsMessages.AttachmentNotFound)
            : await _files.SignAsync(context, fileId, download: false).ConfigureAwait(false);
    }

    /// <summary>
    /// 收出一个字段里的附件，子表单与子表连同行里的
    /// </summary>
    /// <param name="field">字段</param>
    /// <param name="value">字段的值，没填时为空</param>
    /// <param name="path">数据键连成的路径，不带行号</param>
    /// <param name="into">按路径与文件 ID 收进来的附件记录，往里追加</param>
    private static void Collect(FormSchemaField field, JsonNode? value, string path, Dictionary<(string Path, Guid Id), JsonObject> into)
    {
        if (field.Files is not null)
        {
            foreach (var record in (value as JsonArray ?? []).OfType<JsonObject>())
            {
                if (IdOf(record) is { } id)
                {
                    into[(path, id)] = record;
                }
            }

            return;
        }

        // 行没有标识，同一个字段在各行里的附件合在一起认：行可以增删挪动
        foreach (var row in field.Rows is null ? [] : (value as JsonArray ?? []).OfType<JsonObject>())
        {
            foreach (var nested in field.Rows!)
            {
                Collect(nested, row[nested.Key], $"{path}.{nested.Key}", into);
            }
        }
    }

    /// <summary>
    /// 走一遍提交的值，认出原有的附件，记下新加的
    /// </summary>
    /// <param name="field">字段</param>
    /// <param name="value">提交的值，就地改</param>
    /// <param name="path">数据键连成的路径，不带行号</param>
    /// <param name="label">报错时显示的名称</param>
    /// <param name="writable">提交人能不能改这个字段</param>
    /// <param name="kept">这个字段里原有的附件</param>
    /// <param name="pending">新加的附件，往里追加</param>
    /// <returns>可写的字段里有一项不是附件即失败</returns>
    private static Result Settle(FormSchemaField field, JsonNode? value, string path, string label, bool writable, Dictionary<(string Path, Guid Id), JsonObject> kept, List<PendingAttachment> pending)
    {
        if (field.Files is null)
        {
            // 普通字段没有附件；子表单与子表逐行往下走，形状不对的留给规则核对去报
            var rows = field.Rows is null ? [] : value as JsonArray ?? [];
            for (var i = 0; i < rows.Count; i++)
            {
                if (rows[i] is not JsonObject row)
                {
                    continue;
                }

                foreach (var nested in field.Rows!)
                {
                    var walked = Settle(nested, row[nested.Key], $"{path}.{nested.Key}", $"{FormValues.RowLabel(label, i)} · {nested.Label}", writable, kept, pending);
                    if (walked.IsFailure)
                    {
                        return walked;
                    }
                }
            }

            return Result.Success();
        }

        if (value is not JsonArray list)
        {
            return Result.Success();
        }

        for (var i = 0; i < list.Count; i++)
        {
            var id = IdOf(list[i]);
            if (id is { } known && kept.TryGetValue((path, known), out var record))
            {
                list[i] = record.DeepClone();
            }
            else if (writable)
            {
                if (id is not { } added)
                {
                    return Error.Validation(FormsErrors.FieldInvalid, FormsMessages.FieldType, MessageArguments.Of(("field", label)));
                }

                pending.Add(new PendingAttachment(list, i, added, label));
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 附件记录里的文件 ID
    /// </summary>
    /// <param name="item">列表里的一项</param>
    /// <returns>文件 ID；不是对象、没有 <c>id</c> 或写得不对为空</returns>
    private static Guid? IdOf(JsonNode? item)
        => item is JsonObject record && record["id"] is JsonValue value && value.GetValueKind() == JsonValueKind.String && Guid.TryParse(value.GetValue<string>(), out var id) ? id : null;

    /// <summary>
    /// 是不是调用方自己经表单上传的
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="context">调用上下文</param>
    /// <returns>来源是表单、上传人是调用方为真</returns>
    private static bool IsOwn(AttachmentFile file, InvocationContext context)
        => string.Equals(file.Source, Source, StringComparison.Ordinal) && Guid.TryParse(file.UploadedBy, out var uploader)
            && Guid.TryParse(context.GetSecurity().Principal.Id, out var caller) && uploader == caller;

    /// <summary>
    /// 存进单据的附件记录，写法同表单设计器的文件字段
    /// </summary>
    /// <param name="file">文件</param>
    /// <returns>附件记录</returns>
    private static JsonObject RecordOf(AttachmentFile file) => new() { ["id"] = file.Id.ToString(), ["name"] = file.Name, ["size"] = file.Size, ["type"] = file.ContentType };

    /// <summary>
    /// 附件不可用
    /// </summary>
    /// <param name="label">报错时显示的字段名称</param>
    /// <returns>错误；不存在、过期、别人的与别处上传的不分开说</returns>
    private static Error Unavailable(string label) => Error.Validation(FormsErrors.AttachmentUnavailable, FormsMessages.AttachmentUnavailable, MessageArguments.Of(("field", label)));

    /// <summary>
    /// 一个新加的附件和它在提交数据里的位置
    /// </summary>
    /// <param name="List">所在的列表</param>
    /// <param name="Index">第几项</param>
    /// <param name="Id">文件 ID</param>
    /// <param name="Label">报错时显示的字段名称</param>
    private sealed record PendingAttachment(JsonArray List, int Index, Guid Id, string Label);
}

/// <summary>
/// 核对过附件的提交
/// </summary>
/// <param name="Submitted">换过附件的提交数据</param>
/// <param name="Added">新加的附件</param>
public sealed record FormAttachmentChanges(JsonObject Submitted, IReadOnlyCollection<Guid> Added);
