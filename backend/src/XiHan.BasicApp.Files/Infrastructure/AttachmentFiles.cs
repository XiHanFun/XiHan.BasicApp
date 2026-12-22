// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Files;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Files.Infrastructure;

/// <summary>
/// 业务附件的文件
/// </summary>
/// <remarks>
/// 存在调用方所在的一侧，访问级别「需要授权」、记上业务给的来源；签名不核对通用的文件权限，由业务按自己的范围先核对（方案 H2）
/// 类型按来源取白名单（<c>BasicApp:Files:Upload:AttachmentExtensions:&lt;来源&gt;</c>，没设的同通用），扩展名与文件头照普通上传核对
/// </remarks>
/// <param name="files">文件服务</param>
/// <param name="types">上传的类型规则</param>
public sealed class AttachmentFiles(FileService files, FileTypeRules types) : IAttachmentFiles
{
    private static readonly FileDetails _details = new(FileAccessLevel.Authorized, IsTemporary: false, ExpiresAt: null, Tags: null, Remark: null);

    /// <inheritdoc />
    public async Task<Result<AttachmentFile>> UploadAsync(InvocationContext context, string source, Stream content, string? fileName, string? contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var uploaded = await files.UploadAsync(context, content, fileName, contentType, _details, types.AttachmentOf(source), source: source).ConfigureAwait(false);
        return uploaded.TryGetValue(out var file) ? From(file) : uploaded.Error!;
    }

    /// <inheritdoc />
    public async Task<Result<Maybe<AttachmentFile>>> FastUploadAsync(InvocationContext context, string source, string hash, long size, string fileName, string? contentType)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        var reused = await files.FastUploadAsync(context, hash, size, fileName, contentType, _details, types.AttachmentOf(source), source).ConfigureAwait(false);
        if (!reused.TryGetValue(out var hit))
        {
            return reused.Error!;
        }

        // 没命中不是失败：返回无值，前端改走普通上传
        return hit.TryGetValue(out var file) ? Maybe.Some(From(file)) : Maybe.None<AttachmentFile>();
    }

    /// <inheritdoc />
    public async Task<IReadOnlyDictionary<Guid, AttachmentFile>> FindAsync(InvocationContext context, IReadOnlyCollection<Guid> fileIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(fileIds);
        var side = SideRows.SideOf(context);
        var found = new Dictionary<Guid, AttachmentFile>();
        // 查不到、已归档或已损坏的不放进结果
        foreach (var id in fileIds.Distinct())
        {
            if ((await files.FindAsync(side, id, context.CancellationToken).ConfigureAwait(false)).TryGetValue(out var file) && file.Status == FileStatus.Normal)
            {
                found[id] = From(file);
            }
        }

        return found;
    }

    /// <inheritdoc />
    public async Task<Result<AttachmentLink>> SignAsync(InvocationContext context, Guid fileId, bool download)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 这里不查通用的文件权限：业务已按自己的范围核对过
        var found = await files.FindAsync(SideRows.SideOf(context), fileId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var file))
        {
            return found.Error!;
        }

        var signed = await files.SignAsync(file, lifetime: null, download, context.CancellationToken).ConfigureAwait(false);
        return signed.TryGetValue(out var link) ? new AttachmentLink(link.Url, link.ExpiresAt) : signed.Error!;
    }

    /// <inheritdoc />
    public async Task<Result<AttachmentContent>> ReadAsync(InvocationContext context, Guid fileId)
    {
        ArgumentNullException.ThrowIfNull(context);
        // 只找这一侧的，别的租户的文件一律当不存在
        var found = await files.FindAsync(SideRows.SideOf(context), fileId, context.CancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var file))
        {
            return found.Error!;
        }

        var opened = await files.OpenAsync(file, range: null, context.CancellationToken).ConfigureAwait(false);
        if (!opened.TryGetValue(out var blob))
        {
            return opened.Error!;
        }

        await using (blob.ConfigureAwait(false))
        {
            using var content = new MemoryStream();
            await blob.Content.CopyToAsync(content, context.CancellationToken).ConfigureAwait(false);
            return new AttachmentContent(From(file), content.ToArray());
        }
    }

    /// <inheritdoc />
    public async Task<int> DeleteAsync(string side, string source, IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(side);
        ArgumentException.ThrowIfNullOrWhiteSpace(source);
        ArgumentNullException.ThrowIfNull(fileIds);
        // 只删业务自己存的：别的来源的文件即使 ID 撞进来也不动
        var owned = new List<Guid>();
        foreach (var id in fileIds.Distinct())
        {
            if ((await files.FindAsync(side, id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var file) && string.Equals(file.Source, source, StringComparison.Ordinal))
            {
                owned.Add(id);
            }
        }

        return owned.Count == 0 ? 0 : (await files.DeleteAsync(side, owned, cancellationToken).ConfigureAwait(false)).Succeeded.Count;
    }

    /// <summary>
    /// 文件记录换成交给业务的附件信息
    /// </summary>
    /// <param name="file">文件</param>
    /// <returns>附件信息</returns>
    private static AttachmentFile From(SysFile file) => new(file.Id, file.OriginalName, file.ContentType, file.Size, file.Source, file.CreatedBy);
}
