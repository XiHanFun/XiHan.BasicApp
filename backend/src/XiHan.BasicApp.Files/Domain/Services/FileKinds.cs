// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net.Http.Headers;
using Microsoft.AspNetCore.StaticFiles;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.Framework.ObjectStorage.Abstractions.Blobs;

namespace XiHan.BasicApp.Files.Domain.Services;

/// <summary>
/// 判定文件大类与内容类型
/// </summary>
/// <remarks>
/// 先看内容类型，再看扩展名；上传方没给内容类型时按扩展名推，推不出为 <c>application/octet-stream</c>
/// 核对过类型的上传（<see cref="FileTypeRules"/>）反过来以扩展名为准，见 <see cref="CheckedContentTypeOf"/>
/// </remarks>
public static class FileKinds
{
    private static readonly FileExtensionContentTypeProvider _contentTypes = new();

    private static readonly HashSet<string> _inlineTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png", "image/jpeg", "image/gif", "image/webp", "image/bmp", "image/avif", "application/pdf", "text/plain",
    };

    private static readonly HashSet<string> _documents = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".txt", ".md", ".csv", ".rtf", ".odt", ".ods", ".odp", ".json", ".xml", ".html", ".htm",
    };

    private static readonly HashSet<string> _archives = new(StringComparer.OrdinalIgnoreCase)
    {
        ".zip", ".rar", ".7z", ".tar", ".gz", ".tgz", ".bz2", ".xz",
    };

    /// <summary>
    /// 规范化的扩展名（小写含点，超过 20 个字符或没有为空）
    /// </summary>
    /// <param name="fileName">文件名</param>
    /// <returns>扩展名</returns>
    public static string? ExtensionOf(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        return string.IsNullOrEmpty(extension) || extension.Length > 20 || extension.Any(static c => !char.IsAsciiLetterOrDigit(c) && c != '.')
            ? null
            : extension.ToLowerInvariant();
    }

    /// <summary>
    /// 内容类型：上传方给了就用它的规范写法，没有或不合法按扩展名推
    /// </summary>
    /// <param name="declared">上传方给的内容类型</param>
    /// <param name="fileName">文件名</param>
    /// <returns>内容类型</returns>
    public static string ContentTypeOf(string? declared, string fileName)
    {
        // 声明成通用的二进制等于没说，也按扩展名推
        if (CanonicalOf(declared) is { } canonical && !string.Equals(canonical, "application/octet-stream", StringComparison.OrdinalIgnoreCase))
        {
            return canonical;
        }

        return _contentTypes.TryGetContentType(fileName, out var guessed) ? guessed : "application/octet-stream";
    }

    /// <summary>
    /// 核对过类型的上传的内容类型：扩展名认得的按扩展名定，认不得的才用上传方给的
    /// </summary>
    /// <remarks>
    /// 内容已按文件头核对过与扩展名相符，上传方给的内容类型不再可信（PDF 声明成 <c>image/png</c> 仍记 PDF）；
    /// 只有同一容器的音频写法保留上传方给的（录音的 <c>audio/webm</c> 之于按扩展名推出的 <c>video/webm</c>）
    /// </remarks>
    /// <param name="declared">上传方给的内容类型</param>
    /// <param name="fileName">文件名</param>
    /// <returns>内容类型</returns>
    public static string CheckedContentTypeOf(string? declared, string fileName)
    {
        // 扩展名推不出类型，只能用上传方给的
        if (!_contentTypes.TryGetContentType(fileName, out var guessed))
        {
            return ContentTypeOf(declared, fileName);
        }

        // 同一容器的录音与录像扩展名相同，按扩展名只推得出视频；上传方说是音频就照音频记
        if (CanonicalOf(declared) is { } canonical && MediaTypeHeaderValue.TryParse(canonical, out var parsed) && parsed.MediaType is { } media
            && media.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) && guessed.StartsWith("video/", StringComparison.OrdinalIgnoreCase)
            && string.Equals(media["audio/".Length..], guessed["video/".Length..], StringComparison.OrdinalIgnoreCase))
        {
            return canonical;
        }

        return guessed;
    }

    /// <summary>
    /// 内容类型的规范写法
    /// </summary>
    /// <remarks>
    /// 按 HTTP 媒体类型解析后重写：参数之间一律是 <c>; </c>，去掉多余的空白。S3 兼容存储只收 SDK 写得出原值的写法，<c>text/plain;charset=utf-8</c> 这类会被拒收
    /// 解析不了、重写后不合 <see cref="BlobPutOptions.IsValidContentType"/>（参数里有非 ASCII 字符等）或超过 100 个字符（内容类型列的长度）时为 <see langword="null"/>
    /// </remarks>
    /// <param name="contentType">内容类型</param>
    /// <returns>规范写法</returns>
    public static string? CanonicalOf(string? contentType)
        => !string.IsNullOrWhiteSpace(contentType) && MediaTypeHeaderValue.TryParse(contentType.Trim(), out var parsed) && parsed.ToString() is { Length: <= 100 } text && BlobPutOptions.IsValidContentType(text)
            ? text
            : null;

    /// <summary>
    /// 这个内容类型能不能在浏览器里内联打开
    /// </summary>
    /// <remarks>
    /// 只放行跑不了脚本的类型。内容类型是上传方给的，HTML、SVG 内联打开时脚本运行在应用的源上，能读走本地存的令牌，要以附件下载
    /// </remarks>
    /// <param name="contentType">内容类型</param>
    /// <returns>能内联时为 <see langword="true"/></returns>
    public static bool IsInlineSafe(string contentType)
    {
        ArgumentNullException.ThrowIfNull(contentType);
        // 认不出是什么类型，按不安全处理
        if (!MediaTypeHeaderValue.TryParse(contentType, out var parsed) || parsed.MediaType is not { } mediaType)
        {
            return false;
        }

        // 名单里的图片、PDF、纯文本，以及所有音视频都跑不了脚本
        return _inlineTypes.Contains(mediaType)
            || mediaType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase)
            || mediaType.StartsWith("video/", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 文件大类
    /// </summary>
    /// <param name="contentType">内容类型</param>
    /// <param name="extension">扩展名</param>
    /// <returns>大类</returns>
    public static FileKind KindOf(string contentType, string? extension)
    {
        // 图片、视频、音频按内容类型分；压缩包按扩展名认；文本类型或办公文档的扩展名归文档，其余算其他
        if (contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return FileKind.Image;
        }

        if (contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
        {
            return FileKind.Video;
        }

        if (contentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
        {
            return FileKind.Audio;
        }

        if (extension is not null && _archives.Contains(extension))
        {
            return FileKind.Archive;
        }

        if (contentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) || (extension is not null && _documents.Contains(extension)))
        {
            return FileKind.Document;
        }

        return FileKind.Other;
    }
}
