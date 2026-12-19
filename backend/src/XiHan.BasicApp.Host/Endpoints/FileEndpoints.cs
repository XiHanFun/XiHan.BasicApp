// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using Microsoft.AspNetCore.Http.Features;
using XiHan.BasicApp.Files;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Files.Infrastructure;
using XiHan.BasicApp.Files.Operations.Files;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.ObjectStorage.Abstractions;
using XiHan.Framework.ObjectStorage.Abstractions.Blobs;
using XiHan.Framework.ObjectStorage.Abstractions.Signing;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Host.Endpoints;

/// <summary>
/// 文件的普通端点
/// </summary>
/// <remarks>
/// 方案 5.4：只有 JSON 能进操作，上传与下载内容是普通端点，元数据管理是操作
/// <list type="bullet">
/// <item><c>POST /api/files/upload</c>：multipart 表单上传一个文件（字段 <c>file</c>，可选 <c>accessLevel</c>、<c>isTemporary</c>、<c>expiresAt</c>、<c>tags</c>、<c>remark</c>、<c>purpose</c>），要 <c>files.files.create</c>，返回文件；类型按用途的白名单与文件头核对</item>
/// <item><c>GET /api/files/{id}/content</c>：已登录调用方按访问级别读当前一侧的文件内容（接口客户端用），支持单个区间的 <c>Range</c> 请求（206，不可满足 416）</item>
/// <item><c>POST /api/import-tasks/upload</c>：已登录调用方上传导入的源文件（CSV 或 XLSX，字段 <c>file</c>），存成本人的临时文件（1 天），返回文件；再经 <c>import-tasks.submit</c> 提交导入</item>
/// </list>
/// 内容类型是上传方给的，只有 <see cref="FileKinds.IsInlineSafe"/> 放行的类型内联显示，别的类型与查询 <c>download=true</c> 时一样以附件下载（带原始文件名）。三个端点都登记了审计身份，访问日志按 <c>files.upload</c>、<c>import-tasks.upload</c>、<c>files.content</c> 记录
/// 浏览器的图片、链接与新窗口用 <c>files.presign</c> 换的签名地址：对象存储签出，本地存储的由框架的签名端点（<c>MapXiHanBlobs()</c>，访问日志记 <c>xihan.objectstorage.blob.download</c>）收发
/// </remarks>
internal static class FileEndpoints
{
    /// <summary>
    /// 表单除文件外的开销上限（字段与分隔）
    /// </summary>
    private const long FormOverhead = 1024 * 1024;

    /// <summary>
    /// 映射文件端点
    /// </summary>
    /// <param name="endpoints">端点构建器</param>
    /// <returns>同一构建器</returns>
    public static IEndpointRouteBuilder MapFileEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/files/upload", UploadAsync)
            .RequireXiHanPermission(FilesPermissions.FilesCreate)
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<FileResponse>()
            .WithName("files.upload")
            .WithSummary("Upload one file as multipart form data (field `file`).")
            .WithTags("files")
            .AddEndpointFilter(new AuditedEndpointFilter("files.upload", audited: true));
        endpoints.MapPost("/api/import-tasks/upload", UploadImportSourceAsync)
            .RequireXiHanAuthentication()
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<FileResponse>()
            .WithName("import-tasks.upload")
            .WithSummary("Upload the source file of an import (CSV or XLSX) as multipart form data (field `file`).")
            .WithTags("import-tasks")
            .AddEndpointFilter(new AuditedEndpointFilter("import-tasks.upload", audited: true));
        endpoints.MapGet("/api/files/{id:guid}/content", ContentAsync)
            .RequireXiHanAuthentication()
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .Produces(StatusCodes.Status206PartialContent, contentType: "application/octet-stream")
            .WithName("files.content")
            .WithSummary("Read a file's content on the caller's side, subject to its access level.")
            .WithTags("files")
            .AddEndpointFilter(new AuditedEndpointFilter("files.content", audited: false));
        return endpoints;
    }

    /// <summary>
    /// 上传一个文件
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <param name="files">文件服务</param>
    /// <param name="types">按用途的类型规则</param>
    /// <param name="options">文件配置</param>
    /// <returns>新文件，表单里读不出文件或上传失败时是对应的错误</returns>
    private static async Task<IResult> UploadAsync(HttpContext http, FileService files, FileTypeRules types, FilesOptions options)
    {
        var context = ContextOf(http);
        var read = await ReadFormFileAsync(http, options).ConfigureAwait(false);
        if (!read.TryGetValue(out var upload))
        {
            return Fail(context, read.Error!);
        }

        var (form, file) = upload;
        // 附加信息没写或认不出都按缺省：需要授权、不是临时文件、不过期
        var details = new FileDetails(
            Enum.TryParse<FileAccessLevel>(form["accessLevel"], ignoreCase: true, out var level) && Enum.IsDefined(level) ? level : FileAccessLevel.Authorized,
            bool.TryParse(form["isTemporary"], out var temporary) && temporary,
            DateTimeOffset.TryParse(form["expiresAt"], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var expires) ? expires : null,
            Clip(form["tags"], 500),
            Clip(form["remark"], 500));
        // 用途决定收哪些扩展名，没写或认不出按通用
        var purpose = Enum.TryParse<FileUploadPurpose>(form["purpose"], ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed : FileUploadPurpose.General;
        var content = file.OpenReadStream();
        await using (content.ConfigureAwait(false))
        {
            var uploaded = await files.UploadAsync(context, content, file.FileName, file.ContentType, details, types.Of(purpose)).ConfigureAwait(false);
            if (!uploaded.TryGetValue(out var created))
            {
                return Fail(context, uploaded.Error!);
            }

            return Results.Json(FileResponse.From(created), FilesJsonContext.Default.FileResponse);
        }
    }

    /// <summary>
    /// 上传导入的源文件
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <param name="files">文件服务</param>
    /// <param name="options">文件配置</param>
    /// <param name="clock">时钟</param>
    /// <returns>新文件，表单里读不出文件、格式导不了或上传失败时是对应的错误</returns>
    private static async Task<IResult> UploadImportSourceAsync(HttpContext http, FileService files, FilesOptions options, TimeProvider clock)
    {
        var context = ContextOf(http);
        var read = await ReadFormFileAsync(http, options).ConfigureAwait(false);
        if (!read.TryGetValue(out var upload))
        {
            return Fail(context, read.Error!);
        }

        var (_, file) = upload;
        // 先按扩展名挡掉导不了的，不等存下来再报
        if (!ImportTables.IsSupported(file.FileName))
        {
            return Fail(context, Error.Validation(FilesErrors.ImportFileUnsupported, FilesMessages.ImportFileUnsupported, MessageArguments.Of(("name", file.FileName))));
        }

        // 只有本人在 import-tasks.submit 里用得上：需要授权的临时文件，到期由临时文件清理作业删掉
        var details = new FileDetails(FileAccessLevel.Authorized, IsTemporary: true, clock.GetUtcNow().Add(ImportTaskService.SourceLifetime), ImportTaskService.SourceTag, null);
        var content = file.OpenReadStream();
        await using (content.ConfigureAwait(false))
        {
            var uploaded = await files.UploadAsync(context, content, file.FileName, file.ContentType, details, FileTypeRules.Import, source: ImportTaskService.SourceTag).ConfigureAwait(false);
            if (!uploaded.TryGetValue(out var created))
            {
                return Fail(context, uploaded.Error!);
            }

            return Results.Json(FileResponse.From(created), FilesJsonContext.Default.FileResponse);
        }
    }

    /// <summary>
    /// 读文件的内容
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <param name="id">文件</param>
    /// <param name="download">为真即以附件下载，没写时安全的类型内联显示</param>
    /// <param name="files">文件服务</param>
    /// <returns>内容直接写进响应，找不到、无权或范围不可满足时是对应的错误</returns>
    private static async Task<IResult> ContentAsync(HttpContext http, Guid id, bool? download, FileService files)
    {
        var context = ContextOf(http);
        var found = await files.FindAsync(SideRows.SideOf(context), id, http.RequestAborted).ConfigureAwait(false);
        if (!found.TryGetValue(out var file))
        {
            return Fail(context, found.Error!);
        }

        // 按访问级别核对：需要授权的要有文件读权限，其余登录即可
        var allowed = await files.CheckAccessAsync(context, file).ConfigureAwait(false);
        if (allowed.IsFailure)
        {
            return Fail(context, allowed.Error!);
        }

        // 带了单个区间就只读那一段，音视频拖动与断点续传用
        var range = RangeOf(http.Request, file.Size);
        var opened = await files.OpenAsync(file, range, http.RequestAborted).ConfigureAwait(false);
        if (!opened.TryGetValue(out var blob))
        {
            if (opened.Error!.Code == ObjectStorageErrors.RangeNotSatisfiable)
            {
                // 416 自己写出并开始响应：错误仍记为调用结果（访问日志可见），不再被改写成 Problem Details
                http.Response.StatusCode = StatusCodes.Status416RangeNotSatisfiable;
                http.Response.Headers.ContentRange = $"bytes */{file.Size}";
                await http.Response.StartAsync(http.RequestAborted).ConfigureAwait(false);
            }

            return Fail(context, opened.Error!);
        }

        await using (blob.ConfigureAwait(false))
        {
            var response = http.Response;
            response.ContentType = file.ContentType;
            response.Headers.AcceptRanges = "bytes";
            response.Headers.LastModified = blob.Metadata.LastModified.ToString("R", CultureInfo.InvariantCulture);
            // 明确要下载，或内联打开不安全的类型，都作附件
            if (download == true || !FileKinds.IsInlineSafe(file.ContentType))
            {
                response.Headers.ContentDisposition = BlobContentDisposition.Attachment(file.OriginalName);
            }

            // 读到的是一段即 206 并写明范围，整份即 200
            if (blob.Range is { } served)
            {
                response.StatusCode = StatusCodes.Status206PartialContent;
                response.Headers.ContentRange = $"bytes {served.Offset}-{served.Last}/{served.TotalLength}";
                response.ContentLength = served.Length;
            }
            else
            {
                response.ContentLength = blob.Metadata.Length;
            }

            await blob.Content.CopyToAsync(response.Body, http.RequestAborted).ConfigureAwait(false);
        }

        return Results.Empty;
    }

    /// <summary>
    /// 读 multipart 表单里上传的一个文件（字段 <c>file</c>，没有即第一个文件）
    /// </summary>
    /// <remarks>
    /// Kestrel 缺省只收 30 MB 的请求体，按文件上限放宽到这个请求；不是表单、没有文件或空文件是 <c>FILES_VALIDATION</c> 的「没有文件」，超过上限是「文件太大」
    /// </remarks>
    /// <param name="http">请求上下文</param>
    /// <param name="options">文件配置，取上传的大小上限</param>
    /// <returns>整个表单与其中的文件</returns>
    internal static async Task<Result<(IFormCollection Form, IFormFile File)>> ReadFormFileAsync(HttpContext http, FilesOptions options)
    {
        // 上限要赶在开始读请求体之前改，读了就只读了
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = options.MaxUploadBytes + FormOverhead;
        }

        if (!http.Request.HasFormContentType)
        {
            return Error.Validation(FilesErrors.FileEmpty, FilesMessages.FileEmpty);
        }

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = options.MaxUploadBytes + FormOverhead }, http.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException)
        {
            // 读到一半超过上限时抛的就是这两种异常
            return Error.Validation(FilesErrors.FileTooLarge, FilesMessages.FileTooLarge, MessageArguments.Of(("max", options.MaxUploadBytes)));
        }

        var file = form.Files.GetFile("file") ?? (form.Files.Count > 0 ? form.Files[0] : null);
        return file is null || file.Length == 0 ? Error.Validation(FilesErrors.FileEmpty, FilesMessages.FileEmpty) : (form, file);
    }

    /// <summary>
    /// 请求的字节范围
    /// </summary>
    /// <remarks>
    /// 只认单个 <c>bytes</c> 区间（多区间与不合法的头按整读，RFC 9110 允许忽略）；后缀区间（<c>bytes=-n</c>）按文件大小换算成起点
    /// </remarks>
    /// <param name="request">请求</param>
    /// <param name="size">文件大小</param>
    /// <returns>要读的范围，为空即整份读</returns>
    private static BlobRange? RangeOf(HttpRequest request, long size)
    {
        var header = request.GetTypedHeaders().Range;
        if (header is null || !string.Equals(header.Unit.Value, "bytes", StringComparison.OrdinalIgnoreCase) || header.Ranges.Count != 1)
        {
            return null;
        }

        var item = header.Ranges.First();
        return (item.From, item.To) switch
        {
            // 有起点有终点；终点在起点之前不合法，整份读
            ({ } from, { } to) => to >= from ? new BlobRange(from, to - from + 1) : null,
            // 只有起点：从那里读到末尾
            ({ } from, null) => new BlobRange(from),
            // 只有后缀：读最后这么多字节
            (null, { } suffix and > 0) => new BlobRange(Math.Max(0, size - suffix)),
            _ => null,
        };
    }

    /// <summary>
    /// 失败：结果交给框架按 Problem Details 写出（响应还没开始写）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="error">失败原因</param>
    /// <returns>空结果，响应由框架写出</returns>
    internal static IResult Fail(InvocationContext context, Error error)
    {
        context.SetOutcome(error);
        return Results.Empty;
    }

    /// <summary>
    /// 端点的调用上下文（端点都在框架管道里执行，一定有）
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <returns>调用上下文</returns>
    internal static InvocationContext ContextOf(HttpContext http)
        => http.FindXiHanContext().TryGetValue(out var context) ? context : throw new InvalidOperationException("The file endpoints must run inside the XiHan pipeline.");

    /// <summary>
    /// 去掉首尾空白，超长就截断
    /// </summary>
    /// <param name="value">文本</param>
    /// <param name="length">最多留多少个字符</param>
    /// <returns>整理后的文本，空白时为空</returns>
    private static string? Clip(string? value, int length)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed) ? null : trimmed.Length <= length ? trimmed : trimmed[..length];
    }
}
