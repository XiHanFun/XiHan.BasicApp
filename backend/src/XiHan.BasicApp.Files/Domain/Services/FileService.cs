// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Batch;
using XiHan.BasicApp.Contracts.MultiTenancy;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Infrastructure;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.ObjectStorage.Abstractions;
using XiHan.Framework.ObjectStorage.Abstractions.Blobs;
using XiHan.Framework.ObjectStorage.Abstractions.Keys;
using XiHan.Framework.ObjectStorage.Abstractions.Signing;
using XiHan.Framework.Persistence.Abstractions.Identifiers;
using XiHan.Framework.Persistence.SqlSugar;
using XiHan.Framework.Primitives;
using XiHan.Framework.Security.Abstractions.Permissions;

namespace XiHan.BasicApp.Files.Domain.Services;

/// <summary>
/// 文件的附加信息（上传与修改时给）
/// </summary>
/// <param name="AccessLevel">访问级别</param>
/// <param name="IsTemporary">是否临时文件</param>
/// <param name="ExpiresAt">到期时间</param>
/// <param name="Tags">标签（逗号分隔）</param>
/// <param name="Remark">备注</param>
public sealed record FileDetails(FileAccessLevel AccessLevel, bool IsTemporary, DateTimeOffset? ExpiresAt, string? Tags, string? Remark);

/// <summary>
/// 文件服务：上传、读取、访问与副本管理
/// </summary>
/// <remarks>
/// 上传（边写临时文件边算 SHA-256，同一侧已有相同内容就共用对象）、秒传、读取、访问级别、签名地址、归档、删除与副本管理
/// 上传与秒传按调用方给的类型规则（<see cref="FileTypeRules"/>）核对扩展名与文件头，系统自己写的文件不核对
/// 相同内容的上传与秒传各得一条新记录、不改写已有的记录；删到最后一条引用才删对象；副本校验按 SHA-256 比对内容
/// 下载计数：按身份读整个内容或从头读的范围记一次，签发签名地址记一次（之后经地址的读取不经应用）
/// </remarks>
/// <param name="rows">文件与副本的读写</param>
/// <param name="configs">存储配置</param>
/// <param name="stores">存储配置对应的对象存储实例</param>
/// <param name="permissions">权限判定（访问级别）</param>
/// <param name="options">文件包配置</param>
/// <param name="types">上传的类型规则</param>
/// <param name="ids">ID 生成器</param>
/// <param name="clock">时钟</param>
/// <param name="scopes">作用域工厂（下载计数在独立的短事务里写）</param>
/// <param name="quotas">租户配额（存储空间；没装 Tenancy 即不限）</param>
/// <param name="logger">日志</param>
public sealed partial class FileService(
    SideRows rows,
    StorageConfigService configs,
    StorageInstances stores,
    IPermissionChecker permissions,
    FilesOptions options,
    FileTypeRules types,
    IIdGenerator<Guid> ids,
    TimeProvider clock,
    IServiceScopeFactory scopes,
    IEnumerable<ITenantQuota> quotas,
    ILogger<FileService> logger)
{
    /// <summary>
    /// 来源：上传
    /// </summary>
    public const string SourceUpload = "upload";

    /// <summary>
    /// 来源：秒传
    /// </summary>
    public const string SourceFastUpload = "fast-upload";

    /// <summary>
    /// 一次清理的到期临时文件条数
    /// </summary>
    public const int PurgeBatchSize = 100;

    private const int BufferSize = 81920;

    /// <summary>
    /// 一侧的文件
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="id">文件 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>文件；没有为失败</returns>
    public async Task<Result<SysFile>> FindAsync(string side, Guid id, CancellationToken cancellationToken)
        => (await rows.FindAsync<SysFile>(side, id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var file)
            ? file
            : Error.NotFound(FilesErrors.FileNotFound, FilesMessages.FileNotFound, MessageArguments.Of(("id", id)));

    /// <summary>
    /// 上传一个文件
    /// </summary>
    /// <remarks>
    /// 先按类型规则核对扩展名；内容先写到临时文件并算 SHA-256，超过上限即停，再按文件头核对内容与扩展名；
    /// 同一侧已有相同内容的正常文件就共用它的对象，否则写进上传目标配置
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="content">内容</param>
    /// <param name="fileName">原始文件名</param>
    /// <param name="contentType">上传方给的内容类型（核对过类型的按扩展名定，见 <see cref="FileKinds.CheckedContentTypeOf"/>）</param>
    /// <param name="details">附加信息</param>
    /// <param name="rule">类型规则；系统自己写的文件给 <see cref="FileTypeRule.Trusted"/></param>
    /// <param name="side">存到哪一侧；为空即调用方所在的一侧（头像固定存平台侧，不计入租户的存储配额）</param>
    /// <param name="source">来源；为空即 <see cref="SourceUpload"/>（聊天附件记 <c>chat</c>）</param>
    /// <returns>新文件</returns>
    public async Task<Result<SysFile>> UploadAsync(InvocationContext context, Stream content, string? fileName, string? contentType, FileDetails details, FileTypeRule rule, string? side = null, string? source = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(rule);
        var name = NameOf(fileName);
        // 去掉路径与空白后没剩下名字，按空文件拒绝
        if (name is null)
        {
            return Error.Validation(FilesErrors.FileEmpty, FilesMessages.FileEmpty);
        }

        // 先看扩展名：不收的类型不用读内容就能拒绝
        var target = side ?? SideRows.SideOf(context);
        var named = types.CheckName(context, rule, target, name);
        if (named.IsFailure)
        {
            return named.Error!;
        }

        var type = TypeOf(rule, contentType, name);
        var cancellationToken = context.CancellationToken;
        var temp = Path.Combine(Path.GetTempPath(), "xihan-upload-" + Guid.NewGuid().ToString("N"));
        // 内容落到临时文件，边写边算散列、数字节，超过上限即停
        try
        {
            var spooled = await SpoolAsync(content, temp, options.MaxUploadBytes, cancellationToken).ConfigureAwait(false);
            if (!spooled.TryGetValue(out var written))
            {
                return spooled.Error!;
            }

            // 扩展名能随便改，落盘之后再按文件头核对内容真的是这一类
            var matched = types.CheckContent(context, rule, target, name, await HeadOfAsync(temp, cancellationToken).ConfigureAwait(false));
            if (matched.IsFailure)
            {
                return matched.Error!;
            }

            // 读完才知道真实大小，按它核对存储配额
            var allowed = await EnsureQuotaAsync(context, target, written.Size).ConfigureAwait(false);
            if (allowed.IsFailure)
            {
                return allowed.Error!;
            }

            // 同一侧已有相同内容就共用那个对象，不再写一份；内容刚核对过，不限定签名
            var reused = await ReuseAsync(target, written.Hash, written.Size, name, type, details, source ?? SourceUpload, sameKindAs: null, cancellationToken).ConfigureAwait(false);
            if (reused.TryGetValue(out var copy))
            {
                return copy;
            }

            // 没有可共用的，写进上传目标配置
            return await StoreAsync(target, temp, written.Size, written.Hash, name, type, details, source ?? SourceUpload, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            // 成功、被拒还是抛异常，临时文件都要清掉
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>
    /// 秒传：同一侧已有相同内容的正常文件时直接得到一条新记录
    /// </summary>
    /// <remarks>
    /// 内容相同即 SHA-256 与大小都相同，新记录共用它的对象；没有为无值，前端再走普通上传
    /// 秒传看不到内容：扩展名照普通上传核对，命中的文件还要与新扩展名是同一种签名（<see cref="FileSignatures.SameKind"/>），
    /// 否则按没命中回答，前端退回普通上传、在那里按文件头核对，所以秒传绕不过内容核对
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="hash">SHA-256</param>
    /// <param name="size">大小</param>
    /// <param name="fileName">原始文件名</param>
    /// <param name="contentType">内容类型</param>
    /// <param name="details">附加信息</param>
    /// <param name="rule">类型规则</param>
    /// <param name="source">来源；为空即 <see cref="SourceFastUpload"/>（聊天附件记 <c>chat</c>）</param>
    /// <returns>新文件；没命中为无值</returns>
    public async Task<Result<Maybe<SysFile>>> FastUploadAsync(InvocationContext context, string hash, long size, string fileName, string? contentType, FileDetails details, FileTypeRule rule, string? source = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(rule);
        var normalized = hash.Trim().ToLowerInvariant();
        if (normalized.Length != 64 || !normalized.All(char.IsAsciiHexDigitLower))
        {
            return Error.Validation(FilesErrors.HashInvalid, FilesMessages.HashInvalid);
        }

        var name = NameOf(fileName);
        if (name is null || size <= 0)
        {
            return Error.Validation(FilesErrors.FileEmpty, FilesMessages.FileEmpty);
        }

        if (size > options.MaxUploadBytes)
        {
            return Error.Validation(FilesErrors.FileTooLarge, FilesMessages.FileTooLarge, MessageArguments.Of(("max", options.MaxUploadBytes)));
        }

        var side = SideRows.SideOf(context);
        var named = types.CheckName(context, rule, side, name);
        if (named.IsFailure)
        {
            return named.Error!;
        }

        // 秒传也计入存储配额：用量按记录算，共用对象的文件各自占空间
        var allowed = await EnsureQuotaAsync(context, side, size).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return allowed.Error!;
        }

        // 秒传看不到内容，要核对类型的只认与新扩展名同一种签名的文件
        var sameKindAs = rule.Extensions is null ? null : FileKinds.ExtensionOf(name);
        return Result.Success(await ReuseAsync(side, normalized, size, name, TypeOf(rule, contentType, name), details, source ?? SourceFastUpload, sameKindAs, context.CancellationToken).ConfigureAwait(false));
    }

    /// <summary>
    /// 判定调用方能否换取这个文件的下载地址
    /// </summary>
    /// <remarks>
    /// 访问级别「需要授权」的要持有 <c>files.files.read</c>，「已登录」的同一侧已登录即可
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="file">文件</param>
    /// <returns>能为成功</returns>
    public async Task<Result> CheckAccessAsync(InvocationContext context, SysFile file)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(file);
        // 「已登录」与「公开」的不看文件权限：文件已按调用方能取的范围查出来，登录即可
        if (file.AccessLevel != FileAccessLevel.Authorized)
        {
            return Result.Success();
        }

        var granted = await permissions.HasPermissionAsync(context.GetSecurity(), FilesPermissions.FilesRead, context.CancellationToken).ConfigureAwait(false);
        if (!granted.TryGetValue(out var allowed))
        {
            return granted.Error!;
        }

        return allowed ? Result.Success() : Error.Denied(FilesErrors.FileAccessDenied, FilesMessages.FileAccessDenied);
    }

    /// <summary>
    /// 签发主副本的下载地址，并记一次下载
    /// </summary>
    /// <remarks>
    /// 地址由对象存储签出（ADR-0049）：S3 兼容存储是直连存储的完整地址，本地存储是宿主签名端点的路径（<c>/blobs/…</c>，调用方按接口地址拼完整地址）
    /// 地址指向对象本身、有效期内不再经过应用：签出之后归档、损坏或改访问级别都不影响它，对象删掉（删到最后一条引用）即失效
    /// </remarks>
    /// <param name="file">文件</param>
    /// <param name="lifetime">有效期；为空取缺省值</param>
    /// <param name="download">是否以附件下载（带原始文件名）；否则按内容类型内联显示，只有 <see cref="FileKinds.IsInlineSafe"/> 放行的类型才内联</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>地址与到期时间</returns>
    public async Task<Result<(string Url, DateTimeOffset ExpiresAt)>> SignAsync(SysFile file, TimeSpan? lifetime, bool download, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var span = lifetime ?? options.LinkLifetime;
        // 地址签出后谁拿到都能用，有效期限制在一分钟到配置的上限之间
        if (span < TimeSpan.FromMinutes(1) || span > options.MaxLinkLifetime)
        {
            return Error.Validation(FilesErrors.LinkLifetimeInvalid, FilesMessages.LinkLifetimeInvalid, MessageArguments.Of(("min", 60), ("max", (long)options.MaxLinkLifetime.TotalSeconds)));
        }

        var located = await LocateAsync(file, cancellationToken).ConfigureAwait(false);
        if (!located.TryGetValue(out var target))
        {
            return located.Error!;
        }

        // 内联打开可能跑脚本的类型一律改为附件下载，不看调用方怎么要
        var request = BlobUrlRequest.ForDownload(span, download || !FileKinds.IsInlineSafe(file.ContentType) ? DownloadNameOf(file.OriginalName) : null);
        var signed = await stores.SignerOf(target.Config, target.Store).SignAsync(new ContainerName(target.Storage.Bucket), new BlobKey(target.Storage.Key), request, cancellationToken).ConfigureAwait(false);
        if (!signed.TryGetValue(out var url))
        {
            return signed.Error!;
        }

        // 之后经地址的读取不经过应用、数不到，所以签出时就记一次
        await CountDownloadAsync(file, cancellationToken).ConfigureAwait(false);
        return (url.Url.OriginalString, url.ExpiresAt);
    }

    /// <summary>
    /// 读主副本的内容
    /// </summary>
    /// <remarks>
    /// 给了范围就只读那一段（音视频拖动、断点续传），起点不在内容里是 <see cref="ObjectStorageErrors.RangeNotSatisfiable"/>
    /// 读整个内容或从头读的范围记一次下载：计数在独立的短事务里原子加一，不随下载期间的调用事务一直占着行
    /// </remarks>
    /// <param name="file">文件</param>
    /// <param name="range">要读的范围；为空读整个内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内容（调用方释放）</returns>
    public async Task<Result<BlobContent>> OpenAsync(SysFile file, BlobRange? range, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var located = await LocateAsync(file, cancellationToken).ConfigureAwait(false);
        if (!located.TryGetValue(out var target))
        {
            return located.Error!;
        }

        // 给了范围只读那一段，否则读整个内容
        var opened = range is null
            ? await target.Store.GetAsync(new ContainerName(target.Storage.Bucket), new BlobKey(target.Storage.Key), cancellationToken).ConfigureAwait(false)
            : await target.Store.GetAsync(new ContainerName(target.Storage.Bucket), new BlobKey(target.Storage.Key), range, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            return opened.Error!;
        }

        // 拖动、续传取的是后面的片段，不重复计数，只有从头读才记一次
        if (range is null || range.Offset == 0)
        {
            await CountDownloadAsync(file, cancellationToken).ConfigureAwait(false);
        }

        return opened;
    }

    /// <summary>
    /// 修改附加信息
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="details">附加信息</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task UpdateAsync(SysFile file, FileDetails details, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(details);
        Apply(file, details);
        await rows.UpdateAsync(file, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 归档或恢复文件
    /// </summary>
    /// <remarks>
    /// 只在正常与已归档之间切换；损坏的文件先换主副本
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="fileIds">文件 ID</param>
    /// <param name="status">目标状态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐项结果</returns>
    public async Task<Result<BatchResult>> SetStatusAsync(string side, IReadOnlyList<Guid> fileIds, FileStatus status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        // 能手工切换的只有正常与已归档，已损坏只由副本校验得出
        if (status is not (FileStatus.Normal or FileStatus.Archived))
        {
            return Error.Validation(FilesErrors.FileStatusInvalid, FilesMessages.FileStatusInvalid, MessageArguments.Of(("status", status)));
        }

        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项处理：查不到、已损坏的记为失败，不影响其余的
        foreach (var id in fileIds.Distinct())
        {
            if (!(await rows.FindAsync<SysFile>(side, id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var file))
            {
                failed.Add(new BatchFailure(id, FilesErrors.FileNotFound, FilesMessages.FileNotFound.L(("id", id))));
                continue;
            }

            if (file.Status == FileStatus.Corrupted)
            {
                failed.Add(new BatchFailure(id, FilesErrors.FileUnavailable, FilesMessages.FileUnavailable.L(("status", file.Status))));
                continue;
            }

            // 已经是目标状态也算成功，只是不重复写库
            if (file.Status != status)
            {
                file.Status = status;
                await rows.UpdateAsync(file, cancellationToken).ConfigureAwait(false);
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 删除文件：文件与副本软删除
    /// </summary>
    /// <remarks>
    /// 不再被这一侧其他副本引用的对象随之删除（对象删不掉只记警告，记录照删）
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="fileIds">文件 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>逐项结果</returns>
    public async Task<BatchResult> DeleteAsync(string side, IReadOnlyList<Guid> fileIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(fileIds);
        var succeeded = new List<Guid>();
        var failed = new List<BatchFailure>();
        // 逐项处理：查不到的记为失败，不影响其余的
        foreach (var id in fileIds.Distinct())
        {
            if (!(await rows.FindAsync<SysFile>(side, id, cancellationToken).ConfigureAwait(false)).TryGetValue(out var file))
            {
                failed.Add(new BatchFailure(id, FilesErrors.FileNotFound, FilesMessages.FileNotFound.L(("id", id))));
                continue;
            }

            // 先把文件与它的副本都软删除
            var copies = await rows.Query<SysFileStorage>(side).Where(s => s.FileId == id).ToListAsync(cancellationToken).ConfigureAwait(false);
            foreach (var copy in copies)
            {
                await rows.SoftDeleteAsync(copy, cancellationToken).ConfigureAwait(false);
            }

            await rows.SoftDeleteAsync(file, cancellationToken).ConfigureAwait(false);
            // 记录删完再清对象：这时查引用已不含这个文件自己的副本，剩下的都是别的文件在用
            foreach (var copy in copies)
            {
                await RemoveObjectIfUnusedAsync(side, copy, cancellationToken).ConfigureAwait(false);
            }

            succeeded.Add(id);
        }

        return new BatchResult(succeeded, failed);
    }

    /// <summary>
    /// 删除一批到期的临时文件
    /// </summary>
    /// <remarks>
    /// 取这一侧标为临时、到期时间已过的文件（不论状态，先到期的先删），至多 <see cref="PurgeBatchSize"/> 条，照 <see cref="DeleteAsync"/> 删：
    /// 文件与副本软删除，不再被这一侧其他副本引用的对象随之删除（对象删不掉只记警告，记录照删）。代码生成的产物包与导出中心的结果文件都是这样存的；
    /// 没标为临时的文件即使写了到期时间也不删
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>这一批删除的条数</returns>
    public async Task<int> PurgeExpiredAsync(string side, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        // 只取标了临时且已到期的，先到期的先删；一次一批，余下的由作业接着删
        var due = await rows.Query<SysFile>(side)
            .Where(f => f.IsTemporary && f.ExpiresAt.HasValue && f.ExpiresAt.Value <= now)
            .OrderBy(f => f.ExpiresAt)
            .Take(PurgeBatchSize)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        if (due.Count == 0)
        {
            return 0;
        }

        var deleted = await DeleteAsync(side, [.. due.Select(static f => f.Id)], cancellationToken).ConfigureAwait(false);
        return deleted.Succeeded.Count;
    }

    /// <summary>
    /// 文件的副本（主副本在前）
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>副本</returns>
    public async Task<List<SysFileStorage>> StoragesOfAsync(SysFile file, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        var fileId = file.Id;
        var copies = await rows.Query<SysFileStorage>(file.TenantId).Where(s => s.FileId == fileId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. copies.OrderByDescending(static s => s.IsPrimary).ThenBy(static s => s.CreatedAt)];
    }

    /// <summary>
    /// 文件的一个副本
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="storageId">副本 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>副本；没有为失败</returns>
    public async Task<Result<SysFileStorage>> StorageOfAsync(SysFile file, Guid storageId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        return (await rows.FindAsync<SysFileStorage>(file.TenantId, storageId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var storage) && storage.FileId == file.Id
            ? storage
            : Error.NotFound(FilesErrors.FileStorageNotFound, FilesMessages.FileStorageNotFound, MessageArguments.Of(("id", storageId)));
    }

    /// <summary>
    /// 把一个副本设为主副本
    /// </summary>
    /// <remarks>
    /// 目标须正常且校验过；损坏的文件随之恢复正常
    /// </remarks>
    /// <param name="file">文件</param>
    /// <param name="storage">副本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result> SetPrimaryAsync(SysFile file, SysFileStorage storage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(storage);
        // 停用、校验没过或从没校验过的副本不能当主副本，读出来的内容没有保证
        if (storage.Status != FileStorageStatus.Normal || storage.VerifiedAt is null)
        {
            return Error.Conflict(FilesErrors.FileStorageNotUsable, FilesMessages.FileStorageNotUsable);
        }

        // 一个文件只有一个主副本：目标置上、其余取下，本来就对的不重复写
        foreach (var other in await StoragesOfAsync(file, cancellationToken).ConfigureAwait(false))
        {
            var isTarget = other.Id == storage.Id;
            if (other.IsPrimary != isTarget)
            {
                other.IsPrimary = isTarget;
                await rows.UpdateAsync(other, cancellationToken).ConfigureAwait(false);
            }
        }

        // 上面改的是重新读出来的行，调用方手上这一条也跟着更新
        storage.IsPrimary = true;
        // 已损坏 → 正常：主副本换成了校验过的，文件又能读了
        if (file.Status == FileStatus.Corrupted)
        {
            file.Status = FileStatus.Normal;
            await rows.UpdateAsync(file, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 校验副本：读出内容按 SHA-256 比对
    /// </summary>
    /// <remarks>
    /// 读不到或不符记校验失败，是主副本时文件记为损坏；通过时记校验时间，主副本通过时损坏的文件恢复正常，手工停用的副本通过了也不会启用
    /// 存储本身不可用（网络、权限）时不改状态，返回存储的错误
    /// </remarks>
    /// <param name="file">文件</param>
    /// <param name="storage">副本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result> VerifyAsync(SysFile file, SysFileStorage storage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(storage);
        var store = await StoreOfAsync(storage, cancellationToken).ConfigureAwait(false);
        if (!store.TryGetValue(out var blobs))
        {
            return store.Error!;
        }

        string? problem;
        var opened = await blobs.GetAsync(new ContainerName(storage.Bucket), new BlobKey(storage.Key), cancellationToken).ConfigureAwait(false);
        // 读得到就比对散列，对象不存在算校验没过；存储本身出错说明不了内容好坏，不改状态、原样返回
        if (opened.TryGetValue(out var blob))
        {
            await using (blob.ConfigureAwait(false))
            {
                var (hash, _) = await DigestAsync(blob.Content, cancellationToken).ConfigureAwait(false);
                problem = string.Equals(hash, file.Hash, StringComparison.Ordinal) ? null : "hash-mismatch";
            }
        }
        else if (string.Equals(opened.Error!.Code, ObjectStorageErrors.BlobNotFound, StringComparison.Ordinal))
        {
            problem = "missing";
        }
        else
        {
            return opened.Error!;
        }

        // 结论记到副本上：没过的写明原因，通过的回到正常；手工停用的通过了也仍是停用，要用得另外启用
        storage.Status = (problem, storage.Status) switch
        {
            (null, FileStorageStatus.Unavailable) => FileStorageStatus.Unavailable,
            (null, _) => FileStorageStatus.Normal,
            _ => FileStorageStatus.VerificationFailed,
        };
        storage.VerifiedAt = clock.GetUtcNow();
        storage.Remark = problem;
        await rows.UpdateAsync(storage, cancellationToken).ConfigureAwait(false);
        // 主副本决定文件能不能读：没过 → 已损坏，通过 → 只把已损坏的恢复正常，已归档的保持归档
        if (storage.IsPrimary)
        {
            var status = problem is null ? (file.Status == FileStatus.Corrupted ? FileStatus.Normal : file.Status) : FileStatus.Corrupted;
            if (status != file.Status)
            {
                file.Status = status;
                await rows.UpdateAsync(file, cancellationToken).ConfigureAwait(false);
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 启用或停用副本
    /// </summary>
    /// <remarks>
    /// 主副本不能停用；校验失败的副本要重新校验才回到正常
    /// </remarks>
    /// <param name="storage">副本</param>
    /// <param name="status">目标状态</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>结果</returns>
    public async Task<Result> SetStorageStatusAsync(SysFileStorage storage, FileStorageStatus status, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(storage);
        // 能手工切换的只有启用与停用，校验失败只由校验得出
        if (status is not (FileStorageStatus.Normal or FileStorageStatus.Unavailable))
        {
            return Error.Validation(FilesErrors.FileStorageStatusInvalid, FilesMessages.FileStorageStatusInvalid, MessageArguments.Of(("status", status)));
        }

        // 主副本停用了文件就读不出来，要先换主副本
        if (status == FileStorageStatus.Unavailable && storage.IsPrimary)
        {
            return Error.Conflict(FilesErrors.FileStorageNotUsable, FilesMessages.PrimaryStorageLocked);
        }

        // 校验没过的不能直接启用，重新校验通过才回到正常
        if (status == FileStorageStatus.Normal && storage.Status == FileStorageStatus.VerificationFailed)
        {
            return Error.Conflict(FilesErrors.FileStorageNotUsable, FilesMessages.FileStorageNotUsable);
        }

        if (storage.Status != status)
        {
            storage.Status = status;
            await rows.UpdateAsync(storage, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    /// <summary>
    /// 把文件复制一份到另一条存储配置
    /// </summary>
    /// <remarks>
    /// 主副本的内容先落到临时文件、按 SHA-256 核对与文件记录一致，再以新的对象键写进目标配置，记为正常、已校验的非主副本；之后把它设为主副本即完成迁移
    /// 目标要是这一侧或平台的启用配置，同一配置里只放一份；读出的内容与记录不符即拒绝，先校验主副本。副本不计入存储配额（配额按文件计）
    /// </remarks>
    /// <param name="file">文件</param>
    /// <param name="storageConfigId">目标存储配置 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新副本与它的配置</returns>
    public async Task<Result<(SysFileStorage Storage, SysStorageConfig Config)>> CopyAsync(SysFile file, Guid storageConfigId, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(file);
        // 目标要是这一侧能用的配置、处于启用，并且还没放过这个文件
        if (!(await configs.FindForSideAsync(storageConfigId, file.TenantId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var config))
        {
            return Error.NotFound(FilesErrors.StorageConfigNotFound, FilesMessages.StorageConfigNotFound, MessageArguments.Of(("id", storageConfigId)));
        }

        if (config.Status != StorageConfigStatus.Active)
        {
            return Error.Conflict(FilesErrors.CopyTargetDisabled, FilesMessages.CopyTargetDisabled, MessageArguments.Of(("name", config.Name)));
        }

        if ((await StoragesOfAsync(file, cancellationToken).ConfigureAwait(false)).Any(s => s.StorageConfigId == config.Id))
        {
            return Error.Conflict(FilesErrors.StorageCopyExists, FilesMessages.StorageCopyExists, MessageArguments.Of(("name", config.Name)));
        }

        // 从主副本读，写到目标配置的对象存储
        var located = await LocateAsync(file, cancellationToken).ConfigureAwait(false);
        if (!located.TryGetValue(out var source))
        {
            return located.Error!;
        }

        var store = await stores.GetAsync(config, cancellationToken).ConfigureAwait(false);
        if (!store.TryGetValue(out var blobs))
        {
            return store.Error!;
        }

        var temp = Path.Combine(Path.GetTempPath(), "xihan-copy-" + Guid.NewGuid().ToString("N"));
        // 先落到临时文件再写目标，中间好核对；已经收下的文件不再受上传上限限制
        try
        {
            var opened = await source.Store.GetAsync(new ContainerName(source.Storage.Bucket), new BlobKey(source.Storage.Key), cancellationToken).ConfigureAwait(false);
            if (!opened.TryGetValue(out var blob))
            {
                return opened.Error!;
            }

            Result<(long Size, string Hash)> spooled;
            await using (blob.ConfigureAwait(false))
            {
                spooled = await SpoolAsync(blob.Content, temp, long.MaxValue, cancellationToken).ConfigureAwait(false);
            }

            // 读出的内容与文件记录不符就不复制，免得把坏内容带到新副本
            if (!spooled.TryGetValue(out var read) || read.Size != file.Size || !string.Equals(read.Hash, file.Hash, StringComparison.Ordinal))
            {
                return Error.Conflict(FilesErrors.CopySourceMismatch, FilesMessages.CopySourceMismatch);
            }

            var now = clock.GetUtcNow();
            // 对象键按侧与日期分目录，末尾是文件 ID
            var key = $"{file.TenantId}/{now:yyyy}/{now:MM}/{now:dd}/{file.Id:N}{file.Extension}";
            var put = new BlobPutOptions
            {
                ContentType = file.ContentType,
                Metadata = new Dictionary<string, string>(StringComparer.Ordinal) { ["file-id"] = file.Id.ToString("N"), ["sha256"] = file.Hash },
                Overwrite = StorageInstances.UploadOverwrites(config),
            };
            var content = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
            await using (content.ConfigureAwait(false))
            {
                var written = await blobs.PutAsync(new ContainerName(config.Bucket), new BlobKey(key), content, put, cancellationToken).ConfigureAwait(false);
                if (written.IsFailure)
                {
                    return written.Error!;
                }
            }

            // 对象写成功才记副本：内容刚核对过，算已校验；主副本仍是原来那个
            var copy = new SysFileStorage
            {
                Id = ids.NewId(),
                TenantId = file.TenantId,
                FileId = file.Id,
                StorageConfigId = config.Id,
                StorageType = config.Type,
                Bucket = config.Bucket,
                Key = key,
                IsPrimary = false,
                Status = FileStorageStatus.Normal,
                VerifiedAt = now,
            };
            await rows.InsertAsync(copy, cancellationToken).ConfigureAwait(false);
            return (copy, config);
        }
        finally
        {
            // 成败都要清掉临时文件
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }
        }
    }

    /// <summary>
    /// 副本所在配置的对象存储
    /// </summary>
    /// <param name="storage">副本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>对象存储</returns>
    public async Task<Result<IBlobStore>> StoreOfAsync(SysFileStorage storage, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(storage);
        // 配置已经删掉、或不归这一侧与平台的，都算找不到
        if (!(await configs.FindForSideAsync(storage.StorageConfigId, storage.TenantId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var config))
        {
            return Error.NotFound(FilesErrors.StorageConfigNotFound, FilesMessages.StorageConfigNotFound, MessageArguments.Of(("id", storage.StorageConfigId)));
        }

        return await stores.GetAsync(config, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 正常文件的主副本、它的配置与对象存储
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>能读的主副本；文件不是正常状态、没有主副本或它的配置取不到为失败</returns>
    private async Task<Result<Located>> LocateAsync(SysFile file, CancellationToken cancellationToken)
    {
        // 已归档、已损坏的文件不给读
        if (file.Status != FileStatus.Normal || !(await PrimaryOfAsync(file, cancellationToken).ConfigureAwait(false)).TryGetValue(out var storage))
        {
            return Error.Conflict(FilesErrors.FileUnavailable, FilesMessages.FileUnavailable, MessageArguments.Of(("status", file.Status)));
        }

        if (!(await configs.FindForSideAsync(storage.StorageConfigId, storage.TenantId, cancellationToken).ConfigureAwait(false)).TryGetValue(out var config))
        {
            return Error.NotFound(FilesErrors.StorageConfigNotFound, FilesMessages.StorageConfigNotFound, MessageArguments.Of(("id", storage.StorageConfigId)));
        }

        var store = await stores.GetAsync(config, cancellationToken).ConfigureAwait(false);
        return store.TryGetValue(out var blobs) ? new Located(storage, config, blobs) : store.Error!;
    }

    /// <summary>
    /// 在独立的短事务里给下载次数原子加一
    /// </summary>
    /// <remarks>
    /// 计数失败只记警告，不影响下载本身
    /// </remarks>
    /// <param name="file">文件；记上之后它的下载次数与时间跟着更新</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task CountDownloadAsync(SysFile file, CancellationToken cancellationToken)
    {
        var fileId = file.Id;
        var now = clock.GetUtcNow();
        // 不放在调用自己的事务里：那个事务要到下载结束才提交，会一直占着这一行
        var counted = await StoreScope.WriteAsync(scopes, async (services, ct) =>
        {
            var unitOfWork = services.GetRequiredService<SqlSugarUnitOfWork>();
            await unitOfWork.EnsureTransactionAsync(ct).ConfigureAwait(false);
            await unitOfWork.ConnectionFor(typeof(SysFile)).Updateable<SysFile>().SetColumns(f => new SysFile { DownloadCount = f.DownloadCount + 1, LastDownloadedAt = now }).Where(f => f.Id == fileId).ExecuteCommandAsync(ct).ConfigureAwait(false);
            return Result.Success();
        }, cancellationToken).ConfigureAwait(false);
        if (counted.IsFailure)
        {
            LogDownloadNotCounted(logger, fileId, counted.Error!.Code);
            return;
        }

        // 库里已经加过，手上这条跟着对齐
        file.DownloadCount++;
        file.LastDownloadedAt = now;
    }

    /// <summary>
    /// 把分片上传拼好的对象落成文件
    /// </summary>
    /// <remarks>
    /// 内容按回读算出的 SHA-256 记；同一侧已有内容相同的正常文件就共用它的对象，刚拼好的对象随即删掉（删不掉只记警告），
    /// 否则以发起时定下的文件 ID 新建文件与指向这个对象的主副本
    /// </remarks>
    /// <param name="upload">分片上传</param>
    /// <param name="store">它的对象存储</param>
    /// <param name="hash">回读算出的 SHA-256</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新文件</returns>
    internal async Task<SysFile> AdoptAsync(SysFileUpload upload, IBlobStore store, string hash, CancellationToken cancellationToken)
    {
        var details = new FileDetails(upload.AccessLevel, upload.IsTemporary, upload.FileExpiresAt, upload.Tags, upload.Remark);
        // 同一侧已有相同内容就共用它的对象，刚拼好的这份多余，删掉
        var reused = await ReuseAsync(upload.TenantId, hash, upload.Size, upload.OriginalName, upload.ContentType, details, SourceUpload, sameKindAs: null, cancellationToken).ConfigureAwait(false);
        if (reused.TryGetValue(out var copy))
        {
            var removed = await store.DeleteAsync(new ContainerName(upload.Bucket), new BlobKey(upload.Key), cancellationToken).ConfigureAwait(false);
            if (removed.Error is { } error)
            {
                LogDuplicateNotRemoved(logger, upload.Id, upload.Bucket, upload.Key, error.Code);
            }

            return copy;
        }

        // 没有可共用的：拼好的对象直接当主副本，文件 ID 用发起时定下、对象键里已经带着的那个
        var file = NewFile(upload.TenantId, upload.OriginalName, upload.ContentType, upload.Size, hash, details, SourceUpload, upload.FileId);
        await rows.InsertAsync(file, cancellationToken).ConfigureAwait(false);
        await rows.InsertAsync(new SysFileStorage
        {
            Id = ids.NewId(),
            TenantId = upload.TenantId,
            FileId = file.Id,
            StorageConfigId = upload.StorageConfigId,
            StorageType = upload.StorageType,
            Bucket = upload.Bucket,
            Key = upload.Key,
            IsPrimary = true,
            Status = FileStorageStatus.Normal,
            VerifiedAt = clock.GetUtcNow(),
        }, cancellationToken).ConfigureAwait(false);
        return file;
    }

    /// <summary>
    /// 核对一侧的存储配额
    /// </summary>
    /// <remarks>
    /// 只约束租户主体的调用；没装 Tenancy 即不限
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="side">文件要存到的侧</param>
    /// <param name="bytes">要新增的字节数</param>
    /// <returns>放得下为成功，超出配额返回那个失败</returns>
    internal async Task<Result> EnsureQuotaAsync(InvocationContext context, string side, long bytes)
    {
        // 没装 Tenancy 时一个配额都没登记，循环不执行即不限
        foreach (var quota in quotas)
        {
            var allowed = await quota.EnsureStorageAsync(context, side, bytes).ConfigureAwait(false);
            if (allowed.IsFailure)
            {
                return allowed;
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 规范原始文件名
    /// </summary>
    /// <remarks>
    /// 去掉路径与首尾空白，过长的截掉主名、保留扩展名；为空时为 <see langword="null"/>
    /// </remarks>
    /// <param name="fileName">上传方给的文件名</param>
    /// <returns>规范后的文件名；没有名字为 <see langword="null"/></returns>
    internal static string? NameOf(string? fileName)
    {
        var name = Path.GetFileName(fileName?.Trim() ?? string.Empty);
        if (name.Length == 0)
        {
            return null;
        }

        if (name.Length <= 255)
        {
            return name;
        }

        // 过长的名字截掉主名，保留扩展名
        var extension = FileKinds.ExtensionOf(name) ?? string.Empty;
        return name[..(255 - extension.Length)] + extension;
    }

    /// <summary>
    /// 签名下载地址里保存的文件名
    /// </summary>
    /// <remarks>
    /// 签名地址的文件名按 UTF-8 计长、不超过 <see cref="BlobUrlRequest.MaxDownloadFileNameBytes"/> 字节，原始文件名按字符存：超出的截掉主名、保留扩展名，不拆开代理对
    /// </remarks>
    /// <param name="originalName">原始文件名</param>
    /// <returns>不超过字节上限的文件名</returns>
    internal static string DownloadNameOf(string originalName)
    {
        if (Encoding.UTF8.GetByteCount(originalName) <= BlobUrlRequest.MaxDownloadFileNameBytes)
        {
            return originalName;
        }

        // 扩展名只有 ASCII（FileKinds.ExtensionOf），字节数即长度
        var split = originalName.Length - (FileKinds.ExtensionOf(originalName)?.Length ?? 0);
        var stem = originalName[..split];
        var extension = originalName[split..];
        var budget = BlobUrlRequest.MaxDownloadFileNameBytes - extension.Length;
        var length = 0;
        // 按完整字符累加字节数，装不下就停，不会切出半个字符
        foreach (var rune in stem.EnumerateRunes())
        {
            budget -= rune.Utf8SequenceLength;
            if (budget < 0)
            {
                break;
            }

            length += rune.Utf16SequenceLength;
        }

        return stem[..length] + extension;
    }

    /// <summary>
    /// 读完内容，算 SHA-256 与长度
    /// </summary>
    /// <param name="content">内容</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>SHA-256（小写十六进制）与长度</returns>
    internal static async Task<(string Hash, long Length)> DigestAsync(Stream content, CancellationToken cancellationToken)
    {
        var (hash, length, _) = await DigestAsync(content, [], cancellationToken).ConfigureAwait(false);
        return (hash, length);
    }

    /// <summary>
    /// 读完内容，算 SHA-256 与长度，顺带把开头留在 <paramref name="head"/> 里
    /// </summary>
    /// <param name="content">内容</param>
    /// <param name="head">放开头的缓冲区，它多长就至多留多长；空数组即不留</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>SHA-256、长度与留下的开头的长度</returns>
    internal static async Task<(string Hash, long Length, int HeadLength)> DigestAsync(Stream content, byte[] head, CancellationToken cancellationToken)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        long length = 0;
        var kept = 0;
        try
        {
            int read;
            // 一段一段读，大文件不整个放进内存
            while ((read = await content.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false)) > 0)
            {
                hasher.AppendData(buffer, 0, read);
                // 一次不一定读满，开头没装满就接着装
                if (kept < head.Length)
                {
                    var take = Math.Min(read, head.Length - kept);
                    buffer.AsSpan(0, take).CopyTo(head.AsSpan(kept));
                    kept += take;
                }

                length += read;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        return (Convert.ToHexStringLower(hasher.GetHashAndReset()), length, kept);
    }

    /// <summary>
    /// 核对过类型的上传按扩展名定内容类型，系统自己写的照上传方给的
    /// </summary>
    /// <param name="rule">类型规则</param>
    /// <param name="declared">上传方给的内容类型</param>
    /// <param name="name">规范过的文件名</param>
    /// <returns>内容类型；系统自己写的没给就是空</returns>
    private static string? TypeOf(FileTypeRule rule, string? declared, string name)
        => rule.Extensions is null ? declared : FileKinds.CheckedContentTypeOf(declared, name);

    /// <summary>
    /// 临时文件的开头（核对文件头用）
    /// </summary>
    /// <param name="path">临时文件的路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>至多前 <see cref="FileSignatures.HeadLength"/> 字节，不够长的是全部内容</returns>
    private static async Task<byte[]> HeadOfAsync(string path, CancellationToken cancellationToken)
    {
        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous);
        await using (stream.ConfigureAwait(false))
        {
            var head = new byte[(int)Math.Min(stream.Length, FileSignatures.HeadLength)];
            await stream.ReadExactlyAsync(head, cancellationToken).ConfigureAwait(false);
            return head;
        }
    }

    /// <summary>
    /// 把附加信息写到文件上
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="details">附加信息</param>
    private static void Apply(SysFile file, FileDetails details)
    {
        file.AccessLevel = details.AccessLevel;
        file.IsTemporary = details.IsTemporary;
        file.ExpiresAt = details.ExpiresAt;
        file.Tags = Normalize(details.Tags);
        file.Remark = string.IsNullOrWhiteSpace(details.Remark) ? null : details.Remark.Trim();
    }

    /// <summary>
    /// 规范标签
    /// </summary>
    /// <remarks>
    /// 中英文逗号都认，去掉空白与重复的，再用英文逗号连起来
    /// </remarks>
    /// <param name="tags">标签原文</param>
    /// <returns>规范后的标签；一个也没有为 <see langword="null"/></returns>
    private static string? Normalize(string? tags)
    {
        if (string.IsNullOrWhiteSpace(tags))
        {
            return null;
        }

        var parts = tags.Split([',', '，'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.Ordinal);
        var joined = string.Join(',', parts);
        return joined.Length == 0 ? null : joined;
    }

    /// <summary>
    /// 内容写到临时文件，边写边算 SHA-256
    /// </summary>
    /// <param name="content">内容</param>
    /// <param name="path">临时文件的路径（还不存在）</param>
    /// <param name="maxBytes">大小上限（字节）</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>大小与 SHA-256；超过上限或没有内容为失败</returns>
    private static async Task<Result<(long Size, string Hash)>> SpoolAsync(Stream content, string path, long maxBytes, CancellationToken cancellationToken)
    {
        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = ArrayPool<byte>.Shared.Rent(BufferSize);
        long size = 0;
        try
        {
            var spool = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous);
            await using (spool.ConfigureAwait(false))
            {
                int read;
                while ((read = await content.ReadAsync(buffer.AsMemory(0, BufferSize), cancellationToken).ConfigureAwait(false)) > 0)
                {
                    size += read;
                    // 一超过上限就停，不等读完；写了一半的文件由调用方清掉
                    if (size > maxBytes)
                    {
                        return Error.Validation(FilesErrors.FileTooLarge, FilesMessages.FileTooLarge, MessageArguments.Of(("max", maxBytes)));
                    }

                    hasher.AppendData(buffer, 0, read);
                    await spool.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }

        // 一个字节都没有的当空文件拒绝
        if (size == 0)
        {
            return Error.Validation(FilesErrors.FileEmpty, FilesMessages.FileEmpty);
        }

        return (size, Convert.ToHexStringLower(hasher.GetHashAndReset()));
    }

    /// <summary>
    /// 复用同一侧内容相同的正常文件的对象
    /// </summary>
    /// <remarks>
    /// 同一侧有内容相同的正常文件（主副本正常）就复制出一条新记录与一个指向同一对象的主副本
    /// 给了 <paramref name="sameKindAs"/>（秒传，看不到内容）时只认与它同一种签名的文件
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="hash">SHA-256</param>
    /// <param name="size">大小</param>
    /// <param name="name">新文件的名字</param>
    /// <param name="contentType">新文件的内容类型</param>
    /// <param name="details">附加信息</param>
    /// <param name="origin">新文件的来源</param>
    /// <param name="sameKindAs">新文件的扩展名，只共用与它同一种签名的文件；为空即不限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新文件；没有可共用的为无值</returns>
    private async Task<Maybe<SysFile>> ReuseAsync(string side, string hash, long size, string name, string? contentType, FileDetails details, string origin, string? sameKindAs, CancellationToken cancellationToken)
    {
        // 多取几个候选：排在前面的主副本可能停用或校验没过，逐个试到能用的
        var candidates = await rows.Query<SysFile>(side).Where(f => f.Hash == hash && f.Size == size && f.Status == FileStatus.Normal).Take(5).ToListAsync(cancellationToken).ConfigureAwait(false);
        foreach (var candidate in candidates)
        {
            if (sameKindAs is not null && !FileSignatures.SameKind(candidate.Extension, sameKindAs))
            {
                continue;
            }

            if (!(await PrimaryOfAsync(candidate, cancellationToken).ConfigureAwait(false)).TryGetValue(out var primary) || primary.Status != FileStorageStatus.Normal)
            {
                continue;
            }

            // 新文件自成一条记录，共用的只是对象；校验时间沿用那个对象原来的
            var file = NewFile(side, name, contentType, size, hash, details, origin);
            await rows.InsertAsync(file, cancellationToken).ConfigureAwait(false);
            await rows.InsertAsync(new SysFileStorage
            {
                Id = ids.NewId(),
                TenantId = side,
                FileId = file.Id,
                StorageConfigId = primary.StorageConfigId,
                StorageType = primary.StorageType,
                Bucket = primary.Bucket,
                Key = primary.Key,
                IsPrimary = true,
                Status = FileStorageStatus.Normal,
                VerifiedAt = primary.VerifiedAt,
            }, cancellationToken).ConfigureAwait(false);
            return Maybe.Some(file);
        }

        return Maybe.None<SysFile>();
    }

    /// <summary>
    /// 写进上传目标配置，记下文件与主副本
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="temp">已经落好内容的临时文件</param>
    /// <param name="size">大小</param>
    /// <param name="hash">SHA-256</param>
    /// <param name="name">文件名</param>
    /// <param name="contentType">内容类型</param>
    /// <param name="details">附加信息</param>
    /// <param name="origin">来源</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>新文件；没有可用的存储配置或写不进存储为失败</returns>
    private async Task<Result<SysFile>> StoreAsync(string side, string temp, long size, string hash, string name, string? contentType, FileDetails details, string origin, CancellationToken cancellationToken)
    {
        // 上传目标是这一侧的缺省配置，租户没有就落到平台的
        var target = await configs.UploadTargetAsync(side, cancellationToken).ConfigureAwait(false);
        if (!target.TryGetValue(out var config))
        {
            return target.Error!;
        }

        var store = await stores.GetAsync(config, cancellationToken).ConfigureAwait(false);
        if (!store.TryGetValue(out var blobs))
        {
            return store.Error!;
        }

        // 对象键按侧与日期分目录，末尾是新文件的 ID，不会重复
        var file = NewFile(side, name, contentType, size, hash, details, origin);
        var now = clock.GetUtcNow();
        var key = $"{side}/{now:yyyy}/{now:MM}/{now:dd}/{file.Id:N}{file.Extension}";
        var put = new BlobPutOptions
        {
            ContentType = file.ContentType,
            Metadata = new Dictionary<string, string>(StringComparer.Ordinal) { ["file-id"] = file.Id.ToString("N"), ["sha256"] = hash },
            Overwrite = StorageInstances.UploadOverwrites(config),
        };
        var source = new FileStream(temp, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, FileOptions.Asynchronous | FileOptions.SequentialScan);
        await using (source.ConfigureAwait(false))
        {
            var written = await blobs.PutAsync(new ContainerName(config.Bucket), new BlobKey(key), source, put, cancellationToken).ConfigureAwait(false);
            if (written.IsFailure)
            {
                return written.Error!;
            }
        }

        // 对象写成功才记文件与主副本；内容刚算过散列，算已校验
        await rows.InsertAsync(file, cancellationToken).ConfigureAwait(false);
        await rows.InsertAsync(new SysFileStorage
        {
            Id = ids.NewId(),
            TenantId = side,
            FileId = file.Id,
            StorageConfigId = config.Id,
            StorageType = config.Type,
            Bucket = config.Bucket,
            Key = key,
            IsPrimary = true,
            Status = FileStorageStatus.Normal,
            VerifiedAt = now,
        }, cancellationToken).ConfigureAwait(false);
        return file;
    }

    /// <summary>
    /// 拼出一条正常状态的文件记录，还没写库
    /// </summary>
    /// <param name="side">侧</param>
    /// <param name="name">文件名</param>
    /// <param name="contentType">内容类型；没有或不合法按扩展名推</param>
    /// <param name="size">大小</param>
    /// <param name="hash">SHA-256</param>
    /// <param name="details">附加信息</param>
    /// <param name="source">来源</param>
    /// <param name="fileId">文件 ID；为空即新取一个（分片上传发起时就定下了）</param>
    /// <returns>文件记录</returns>
    private SysFile NewFile(string side, string name, string? contentType, long size, string hash, FileDetails details, string source, Guid? fileId = null)
    {
        var extension = FileKinds.ExtensionOf(name);
        var type = FileKinds.ContentTypeOf(contentType, name);
        var id = fileId ?? ids.NewId();
        var file = new SysFile
        {
            Id = id,
            TenantId = side,
            Name = id.ToString("N") + extension,
            OriginalName = name,
            Extension = extension,
            ContentType = type,
            Kind = FileKinds.KindOf(type, extension),
            Size = size,
            Hash = hash,
            Status = FileStatus.Normal,
            Source = source,
        };
        Apply(file, details);
        return file;
    }

    /// <summary>
    /// 文件的主副本
    /// </summary>
    /// <param name="file">文件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>主副本；没有为无值</returns>
    private async Task<Maybe<SysFileStorage>> PrimaryOfAsync(SysFile file, CancellationToken cancellationToken)
    {
        var fileId = file.Id;
        var primary = await rows.Query<SysFileStorage>(file.TenantId).Where(s => s.FileId == fileId && s.IsPrimary).Take(1).ToListAsync(cancellationToken).ConfigureAwait(false);
        return primary.Count == 0 ? Maybe.None<SysFileStorage>() : Maybe.Some(primary[0]);
    }

    /// <summary>
    /// 没有别的副本在用这个对象就删掉它
    /// </summary>
    /// <remarks>
    /// 删不掉只记警告，不影响已经删除的记录
    /// </remarks>
    /// <param name="side">侧</param>
    /// <param name="copy">已经软删除的副本</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RemoveObjectIfUnusedAsync(string side, SysFileStorage copy, CancellationToken cancellationToken)
    {
        var configId = copy.StorageConfigId;
        var bucket = copy.Bucket;
        var key = copy.Key;
        var others = await rows.Query<SysFileStorage>(side).Where(s => s.StorageConfigId == configId && s.Bucket == bucket && s.Key == key).CountAsync(cancellationToken).ConfigureAwait(false);
        // 相同内容的文件共用一个对象，还有副本指着它就留下
        if (others > 0)
        {
            return;
        }

        var store = await StoreOfAsync(copy, cancellationToken).ConfigureAwait(false);
        var error = store.Error;
        if (store.TryGetValue(out var blobs))
        {
            var removed = await blobs.DeleteAsync(new ContainerName(copy.Bucket), new BlobKey(copy.Key), cancellationToken).ConfigureAwait(false);
            error = removed.Error;
        }

        // 配置取不到、存储删不掉都走到这里：对象留着只占空间，记下来由人处理
        if (error is not null)
        {
            LogObjectNotRemoved(logger, copy.Id, copy.Bucket, copy.Key, error.Code);
        }
    }

    /// <summary>
    /// 能读的主副本
    /// </summary>
    /// <param name="Storage">主副本</param>
    /// <param name="Config">主副本所在的存储配置</param>
    /// <param name="Store">配置对应的对象存储</param>
    private sealed record Located(SysFileStorage Storage, SysStorageConfig Config, IBlobStore Store);

    /// <summary>
    /// 记警告：与已有内容重复的拼合对象没删掉
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="uploadId">分片上传 ID</param>
    /// <param name="bucket">桶名</param>
    /// <param name="key">对象键</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 3, Level = LogLevel.Warning, Message = "The object {Bucket}/{Key} assembled by upload {UploadId} duplicates stored content and was not removed ({Code}).")]
    private static partial void LogDuplicateNotRemoved(ILogger logger, Guid uploadId, string bucket, string key, string code);

    /// <summary>
    /// 记警告：这次下载没计上数
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="fileId">文件 ID</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "The download of file {FileId} was not counted ({Code}).")]
    private static partial void LogDownloadNotCounted(ILogger logger, Guid fileId, string code);

    /// <summary>
    /// 记警告：副本的对象没删掉，记录已删除
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="storageId">副本 ID</param>
    /// <param name="bucket">桶名</param>
    /// <param name="key">对象键</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The object {Bucket}/{Key} of file copy {StorageId} was not removed ({Code}); the records are deleted.")]
    private static partial void LogObjectNotRemoved(ILogger logger, Guid storageId, string bucket, string key, string code);
}
