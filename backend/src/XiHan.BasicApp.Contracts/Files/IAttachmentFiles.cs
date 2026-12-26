// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Files;

/// <summary>
/// 业务附件的文件（Files 实现）
/// </summary>
/// <remarks>
/// 给自己界定访问范围的业务（如聊天以会话为范围）存取附件：上传与秒传按调用方所在的一侧存、记上来源，访问级别是「需要授权」（文件管理照旧要 <c>files.files.read</c>）；
/// 业务按自己的范围核对之后经 <see cref="SignAsync"/> 签出地址，不再要通用的文件权限。没装 Files 即没有实现
/// </remarks>
public interface IAttachmentFiles
{
    /// <summary>
    /// 上传一个附件
    /// </summary>
    /// <remarks>
    /// 大小上限、存储配额与内容去重同普通上传。先上传、提交时才用得上的业务给一个有效期：到期还没有 <see cref="KeepAsync"/> 的由临时文件清理作业删掉
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="source">来源（业务名，如 <c>chat</c>）</param>
    /// <param name="content">内容</param>
    /// <param name="fileName">原始文件名</param>
    /// <param name="contentType">内容类型</param>
    /// <param name="lifetime">有效期；为空即一直保留</param>
    /// <returns>新文件</returns>
    Task<Result<AttachmentFile>> UploadAsync(InvocationContext context, string source, Stream content, string? fileName, string? contentType, TimeSpan? lifetime = null);

    /// <summary>
    /// 秒传一个附件
    /// </summary>
    /// <remarks>
    /// 同一侧已有内容相同（SHA-256 与大小）的正常文件时直接得到一条新记录，没命中为无值
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="source">来源</param>
    /// <param name="hash">SHA-256（十六进制）</param>
    /// <param name="size">大小</param>
    /// <param name="fileName">原始文件名</param>
    /// <param name="contentType">内容类型</param>
    /// <returns>新文件；没命中为无值</returns>
    Task<Result<Maybe<AttachmentFile>>> FastUploadAsync(InvocationContext context, string source, string hash, long size, string fileName, string? contentType);

    /// <summary>
    /// 按 ID 取调用方这一侧的正常文件
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="fileIds">文件 ID</param>
    /// <returns>找到的文件；不在这一侧、已删除、归档、损坏或已过有效期的不在其中</returns>
    Task<IReadOnlyDictionary<Guid, AttachmentFile>> FindAsync(InvocationContext context, IReadOnlyCollection<Guid> fileIds);

    /// <summary>
    /// 留下带有效期上传的附件
    /// </summary>
    /// <remarks>
    /// 业务提交时调，与业务自己的写入在同一个事务里：提交失败回滚后附件仍按原来的有效期清理。本来就一直保留的不变
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="source">来源</param>
    /// <param name="fileIds">文件 ID</param>
    /// <returns>有一个不在这一侧、来源不符或已过有效期即失败</returns>
    Task<Result> KeepAsync(InvocationContext context, string source, IReadOnlyCollection<Guid> fileIds);

    /// <summary>
    /// 签出一个附件的下载地址
    /// </summary>
    /// <remarks>
    /// 不再核对通用的文件权限，调用方先按自己的范围核对过；地址的有效期同 <c>files.presign</c> 的缺省值
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="fileId">文件 ID</param>
    /// <param name="download">是否以附件下载（带原始文件名）</param>
    /// <returns>地址与到期时间；文件不在这一侧或不可用为失败</returns>
    Task<Result<AttachmentLink>> SignAsync(InvocationContext context, Guid fileId, bool download);

    /// <summary>
    /// 读出一个附件的全部内容
    /// </summary>
    /// <remarks>
    /// 给要把附件转交给外部系统的业务用，调用方先按自己的范围核对过；整份读进内存，大小由业务在收下时限制
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="fileId">文件 ID</param>
    /// <returns>文件与内容；文件不在这一侧或不可用为失败</returns>
    Task<Result<AttachmentContent>> ReadAsync(InvocationContext context, Guid fileId);

    /// <summary>
    /// 删除这一侧某个来源的附件
    /// </summary>
    /// <remarks>
    /// 给业务的保留清理用，业务先核对过这些文件不再被它引用；在调用方开着的、带这一侧租户的工作单元里执行
    /// 来源不是 <paramref name="source"/> 的与已经删除的跳过；文件与副本软删除，不再被这一侧其他副本引用的存储对象随之删除（对象删不掉只记警告，记录照删）
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="source">来源</param>
    /// <param name="fileIds">文件 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除的条数</returns>
    Task<int> DeleteAsync(string side, string source, IReadOnlyCollection<Guid> fileIds, CancellationToken cancellationToken);
}

/// <summary>
/// 附件文件
/// </summary>
/// <param name="Id">文件 ID</param>
/// <param name="Name">原始文件名</param>
/// <param name="ContentType">内容类型</param>
/// <param name="Size">大小（字节）</param>
/// <param name="Source">来源</param>
/// <param name="UploadedBy">上传人（用户 ID 的文本）</param>
public sealed record AttachmentFile(Guid Id, string Name, string ContentType, long Size, string Source, string? UploadedBy);

/// <summary>
/// 附件的内容
/// </summary>
/// <param name="File">文件</param>
/// <param name="Content">内容</param>
public sealed record AttachmentContent(AttachmentFile File, ReadOnlyMemory<byte> Content);

/// <summary>
/// 附件的下载地址
/// </summary>
/// <param name="Url">地址（对象存储签出，原样使用）</param>
/// <param name="ExpiresAt">到期时间（UTC）</param>
public sealed record AttachmentLink(string Url, DateTimeOffset ExpiresAt);
