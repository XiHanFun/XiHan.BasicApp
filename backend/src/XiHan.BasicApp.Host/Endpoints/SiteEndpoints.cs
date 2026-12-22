// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.AspNetCore.Http.Features;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Files;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Settings;
using XiHan.BasicApp.Settings.Domain.Services;
using XiHan.BasicApp.Settings.Operations.Site;
using XiHan.Framework.Hosting.AspNetCore.Endpoints;
using XiHan.Framework.Kernel.Pipeline;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Host.Endpoints;

/// <summary>
/// 站点设置的图片端点
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><c>POST /api/site/assets/{slot}</c>（multipart，字段 <c>file</c>）：要 <c>settings.site.update</c>，换掉调用方这一侧的 Logo（<c>logo</c>）或浏览器图标（<c>favicon</c>），旧图随即回收；回设置页看到的站点设置</item>
/// <item><c>GET /api/site/assets/{id}</c>：匿名读站点图片（登录页在登录之前就要显示），只认经上面的端点上传的文件；文件 ID 不变，按不可变内容缓存一年</item>
/// </list>
/// 按文件头认 PNG、JPEG、WebP 与 ICO（不认 SVG：同源打开会执行脚本），不超过 2 MB；存平台侧、公开级别，不计入租户的存储配额（与头像同一做法）
/// 读的时候只放行这四种内容类型、带沙箱 CSP：通用上传也能写站点标签与任意内容类型，不能让它借这个匿名同源地址内联出 HTML
/// </remarks>
internal static class SiteEndpoints
{
    /// <summary>
    /// 站点图片的大小上限
    /// </summary>
    public const long MaxAssetBytes = 2 * 1024 * 1024;

    /// <summary>
    /// 站点图片在文件库里的标签
    /// </summary>
    public const string AssetTag = "site";

    private const long FormOverhead = 64 * 1024;

    private static readonly string[] _extensions = [".png", ".jpg", ".webp", ".ico"];

    private static readonly FileTypeRule _rule = FileTypeRule.Only(_extensions);

    // 存下的内容类型按扩展名定，读取时只认这几种
    private static readonly string[] _contentTypes = [.. _extensions.Select(static extension => FileKinds.CheckedContentTypeOf(null, "asset" + extension))];

    /// <summary>
    /// 映射站点图片端点
    /// </summary>
    /// <param name="endpoints">端点构建器</param>
    /// <returns>同一构建器</returns>
    public static IEndpointRouteBuilder MapSiteEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapPost("/api/site/assets/{slot}", UploadAsync)
            .RequireXiHanPermission(SettingsPermissions.SiteUpdate)
            .DisableAntiforgery()
            .Accepts<IFormFile>("multipart/form-data")
            .Produces<SiteSettingsResponse>()
            .WithName("site.upload-asset")
            .WithSummary("Replace the caller's side's logo or favicon (PNG, JPEG, WebP or ICO, at most 2 MB) with an image uploaded as multipart form data (field `file`).")
            .WithTags("site")
            .AddEndpointFilter(new AuditedEndpointFilter("site.upload-asset", audited: true));
        endpoints.MapGet("/api/site/assets/{id:guid}", ContentAsync)
            .Produces(StatusCodes.Status200OK, contentType: "application/octet-stream")
            .WithName("site.asset")
            .WithSummary("Read a site image anonymously, so the sign-in page can show it before anyone signs in.")
            .WithTags("site")
            .AddEndpointFilter(new AuditedEndpointFilter("site.asset", audited: false));
        return endpoints;
    }

    /// <summary>
    /// 换掉本侧的 Logo 或浏览器图标
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <param name="slot">换哪一张：<c>logo</c> 或 <c>favicon</c></param>
    /// <param name="files">文件服务</param>
    /// <param name="profiles">站点设置</param>
    /// <returns>换好后的站点设置，位置不认识、图片不合要求或上传失败时是对应的错误</returns>
    private static async Task<IResult> UploadAsync(HttpContext http, string slot, FileService files, SiteProfiles profiles)
    {
        var context = ContextOf(http);
        if (slot is not ("logo" or "favicon"))
        {
            return Fail(context, Error.Validation(SettingsErrors.SiteAssetUnknown, SettingsMessages.SiteAssetUnknown, MessageArguments.Of(("field", slot), ("id", string.Empty))));
        }

        // 图片很小，开始读请求体之前先把上限收紧
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
        {
            limit.MaxRequestBodySize = MaxAssetBytes + FormOverhead;
        }

        // 不是表单、超过上限、没有文件、空文件与不认识的图片，都说成图片不合要求
        if (!http.Request.HasFormContentType)
        {
            return Fail(context, Invalid());
        }

        IFormCollection form;
        try
        {
            form = await http.Request.ReadFormAsync(new FormOptions { MultipartBodyLengthLimit = MaxAssetBytes + FormOverhead }, http.RequestAborted).ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is InvalidDataException or BadHttpRequestException)
        {
            return Fail(context, Invalid());
        }

        var file = form.Files.GetFile("file") ?? (form.Files.Count > 0 ? form.Files[0] : null);
        if (file is null || file.Length == 0 || file.Length > MaxAssetBytes || await SniffAsync(file, http.RequestAborted).ConfigureAwait(false) is not { } extension)
        {
            return Fail(context, Invalid());
        }

        // 取本侧自己存着的设置（不叠平台的），只换其中一张图，别的项原样存回
        var owner = SideRows.SideOf(context);
        var current = await profiles.OwnAsync(owner, http.RequestAborted).ConfigureAwait(false);
        if (!current.TryGetValue(out var own))
        {
            return Fail(context, current.Error!);
        }

        var content = file.OpenReadStream();
        await using (content.ConfigureAwait(false))
        {
            // 存成平台侧的公开文件并打上站点标签，读取端点只认带这个标签的
            var details = new FileDetails(FileAccessLevel.Public, IsTemporary: false, ExpiresAt: null, Tags: AssetTag, Remark: null);
            var uploaded = await files.UploadAsync(context, content, slot + extension, contentType: null, details, _rule, TenantIds.Platform).ConfigureAwait(false);
            if (!uploaded.TryGetValue(out var created))
            {
                return Fail(context, uploaded.Error!);
            }

            var next = slot switch
            {
                "logo" => own with { Logo = created.Id },
                _ => own with { Favicon = created.Id },
            };
            // 保存时顺带回收换下的旧图
            var saved = await profiles.SaveAsync(owner, next, http.RequestAborted).ConfigureAwait(false);
            if (!saved.TryGetValue(out var savedSettings))
            {
                return Fail(context, saved.Error!);
            }

            var response = await SiteResponses.SettingsOfAsync(profiles, owner, savedSettings, http.RequestAborted).ConfigureAwait(false);
            return response.TryGetValue(out var settings)
                ? Results.Json(settings, SettingsJsonContext.Default.SiteSettingsResponse)
                : Fail(context, response.Error!);
        }
    }

    /// <summary>
    /// 匿名读一张站点图片
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <param name="id">文件</param>
    /// <param name="files">文件服务</param>
    /// <returns>内容直接写进响应，不是站点图片的一律按不存在</returns>
    private static async Task<IResult> ContentAsync(HttpContext http, Guid id, FileService files)
    {
        var context = ContextOf(http);
        var found = await files.FindAsync(TenantIds.Platform, id, http.RequestAborted).ConfigureAwait(false);
        // 匿名可读，所以只放行站点标签、公开级别且内容类型在清单里的，其余都说不存在
        if (!found.TryGetValue(out var file) || !string.Equals(file.Tags, AssetTag, StringComparison.Ordinal) || file.AccessLevel != FileAccessLevel.Public || !_contentTypes.Contains(file.ContentType, StringComparer.Ordinal))
        {
            return Fail(context, found.IsFailure ? found.Error! : Error.NotFound(FilesErrors.FileNotFound, FilesMessages.FileNotFound, MessageArguments.Of(("id", id))));
        }

        var opened = await files.OpenAsync(file, null, http.RequestAborted).ConfigureAwait(false);
        if (!opened.TryGetValue(out var blob))
        {
            return Fail(context, opened.Error!);
        }

        await using (blob.ConfigureAwait(false))
        {
            // 换图会换文件 ID，同一地址的内容不会变，缓存一年；沙箱 CSP 与禁止猜类型防止被当成页面执行
            var response = http.Response;
            response.ContentType = file.ContentType;
            response.ContentLength = blob.Metadata.Length;
            response.Headers.CacheControl = "public, max-age=31536000, immutable";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            await blob.Content.CopyToAsync(response.Body, http.RequestAborted).ConfigureAwait(false);
        }

        return Results.Empty;
    }

    /// <summary>
    /// 按文件头认图片
    /// </summary>
    /// <remarks>
    /// 只认 PNG、JPEG、WebP 与 ICO（<see cref="FileSignatures"/>），不信扩展名与上传方给的内容类型
    /// </remarks>
    /// <param name="file">上传的文件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>认出的扩展名；都不是为 <see langword="null"/></returns>
    private static async Task<string?> SniffAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var head = new byte[16];
        var stream = file.OpenReadStream();
        await using (stream.ConfigureAwait(false))
        {
            var read = await stream.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, cancellationToken).ConfigureAwait(false);
            return FileSignatures.Identify(head.AsSpan(0, read), _extensions);
        }
    }

    /// <summary>
    /// 图片不合要求的错误
    /// </summary>
    /// <returns>带大小上限的校验错误</returns>
    private static Error Invalid() => Error.Validation(SettingsErrors.SiteAssetInvalid, SettingsMessages.SiteAssetInvalid, MessageArguments.Of(("max", MaxAssetBytes / 1024 / 1024)));

    /// <summary>
    /// 失败：结果交给框架按 Problem Details 写出（响应还没开始写）
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="error">失败原因</param>
    /// <returns>空结果，响应由框架写出</returns>
    private static IResult Fail(InvocationContext context, Error error)
    {
        context.SetOutcome(error);
        return Results.Empty;
    }

    /// <summary>
    /// 端点的调用上下文（端点在框架管道里执行，一定有）
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <returns>调用上下文</returns>
    private static InvocationContext ContextOf(HttpContext http)
        => http.FindXiHanContext().TryGetValue(out var context) ? context : throw new InvalidOperationException("The site endpoints must run inside the XiHan pipeline.");
}
