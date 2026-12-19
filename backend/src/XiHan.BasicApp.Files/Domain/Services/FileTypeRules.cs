// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Files.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Files.Domain.Services;

/// <summary>
/// 一次上传按哪些扩展名核对
/// </summary>
/// <param name="Extensions">允许的扩展名（小写含点）；为空即系统自己写的文件，不核对</param>
/// <param name="PlatformOnly">是否只在平台一侧收</param>
public sealed record FileTypeRule(IReadOnlySet<string>? Extensions, bool PlatformOnly = false)
{
    /// <summary>
    /// 系统自己写的文件，不过白名单
    /// </summary>
    /// <remarks>
    /// 导出结果、导入结果、代码生成的产物包等，内容由应用生成
    /// </remarks>
    public static FileTypeRule Trusted { get; } = new((IReadOnlySet<string>?)null);

    /// <summary>
    /// 只收给定的扩展名
    /// </summary>
    /// <param name="extensions">扩展名（小写含点）</param>
    /// <returns>规则</returns>
    public static FileTypeRule Only(params string[] extensions) => new(extensions.ToFrozenSet(StringComparer.Ordinal));
}

/// <summary>
/// 上传的类型规则：按用途取白名单，核对扩展名与内容
/// </summary>
/// <remarks>
/// 白名单之外还有代码里写死的禁止名单（<see cref="Forbidden"/>），配置加不进去：可执行文件、服务端与客户端脚本、HTML、SVG 这类内联打开就能跑脚本的类型
/// 先看扩展名（没有扩展名的不收），再按 <see cref="FileSignatures"/> 核对内容的开头；被拒的记警告日志（侧、用户、扩展名、错误码），不记内容
/// </remarks>
/// <param name="options">文件包配置</param>
/// <param name="logger">日志</param>
public sealed partial class FileTypeRules(FilesOptions options, ILogger<FileTypeRules> logger)
{
    /// <summary>
    /// 缺省的通用白名单
    /// </summary>
    /// <remarks>
    /// 图片、文档、压缩包与音视频；SVG、HTML 与带宏的 Office 文档不在里面
    /// </remarks>
    public static readonly FrozenSet<string> DefaultExtensions = new[]
    {
        ".jpg", ".jpeg", ".png", ".gif", ".webp", ".bmp", ".avif", ".ico",
        ".pdf", ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx", ".odt", ".ods", ".odp", ".rtf", ".txt", ".md", ".csv", ".json", ".xml",
        ".zip", ".rar", ".7z", ".gz", ".tgz", ".tar",
        ".mp3", ".wav", ".ogg", ".m4a", ".aac", ".flac", ".mp4", ".mov", ".webm", ".mkv", ".avi",
    }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>
    /// 不论怎么配都不收的扩展名
    /// </summary>
    public static readonly FrozenSet<string> Forbidden = new[]
    {
        ".exe", ".dll", ".com", ".bat", ".cmd", ".msi", ".msp", ".scr", ".pif", ".cpl", ".sys", ".drv", ".ocx", ".so", ".dylib",
        ".vbs", ".vbe", ".js", ".jse", ".mjs", ".cjs", ".wsf", ".wsh", ".ps1", ".psm1", ".psd1", ".sh", ".bash", ".zsh", ".ksh", ".csh",
        ".py", ".pyc", ".pl", ".cgi", ".rb", ".php", ".php3", ".php4", ".php5", ".php7", ".phtml", ".pht", ".phar",
        ".asp", ".aspx", ".ascx", ".ashx", ".asmx", ".axd", ".cshtml", ".vbhtml", ".razor", ".jsp", ".jspx", ".jspf", ".jar", ".war", ".class",
        ".html", ".htm", ".xhtml", ".xht", ".shtml", ".svg", ".svgz", ".hta", ".htaccess", ".htpasswd", ".lnk", ".reg", ".inf", ".scf", ".url",
    }.ToFrozenSet(StringComparer.Ordinal);

    private static readonly FileTypeRule _plugin = new(new[] { ".xhplugin", ".zip" }.ToFrozenSet(StringComparer.Ordinal), PlatformOnly: true);

    private static readonly FileTypeRule _import = FileTypeRule.Only(".csv", ".xlsx");

    private readonly FileTypeRule _general = new(options.AllowedExtensions);

    /// <summary>
    /// 通用：文件库与业务表单里的文件引用
    /// </summary>
    public FileTypeRule General => _general;

    /// <summary>
    /// 导入的源文件：CSV 与 XLSX
    /// </summary>
    public static FileTypeRule Import => _import;

    /// <summary>
    /// 按用途取规则
    /// </summary>
    /// <param name="purpose">用途</param>
    /// <returns>规则</returns>
    public FileTypeRule Of(FileUploadPurpose purpose) => purpose == FileUploadPurpose.Plugin ? _plugin : _general;

    /// <summary>
    /// 业务附件的规则：按来源另设了白名单的用它，没设的同通用
    /// </summary>
    /// <param name="source">业务附件的来源（如 <c>chat</c>）</param>
    /// <returns>规则</returns>
    public FileTypeRule AttachmentOf(string source)
        => options.AttachmentExtensions.TryGetValue(source, out var extensions) ? new FileTypeRule(extensions) : _general;

    /// <summary>
    /// 核对文件名：扩展名要在白名单里，只在平台一侧收的规则要是平台一侧
    /// </summary>
    /// <param name="context">调用上下文（日志记上调用人）</param>
    /// <param name="rule">规则</param>
    /// <param name="side">存到哪一侧</param>
    /// <param name="name">规范过的原始文件名</param>
    /// <returns>收为成功</returns>
    public Result CheckName(InvocationContext context, FileTypeRule rule, string side, string name)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(name);
        // 系统自己写的文件不核对
        if (rule.Extensions is not { } allowed)
        {
            return Result.Success();
        }

        // 没有扩展名就没法按签名核对内容，不收
        var extension = FileKinds.ExtensionOf(name);
        if (extension is null)
        {
            return Reject(context, side, name, Error.Validation(FilesErrors.FileTypeNotAllowed, FilesMessages.FileExtensionMissing, MessageArguments.Of(("name", name))));
        }

        // 禁止名单优先，白名单里有也不收；其余要在这次用途的白名单里，只给平台用的还要在平台一侧
        if (Forbidden.Contains(extension) || !allowed.Contains(extension) || (rule.PlatformOnly && !string.Equals(side, TenantIds.Platform, StringComparison.Ordinal)))
        {
            return Reject(context, side, name, Error.Validation(FilesErrors.FileTypeNotAllowed, FilesMessages.FileTypeNotAllowed, MessageArguments.Of(("extension", extension))));
        }

        return Result.Success();
    }

    /// <summary>
    /// 核对内容：开头要合扩展名的签名
    /// </summary>
    /// <remarks>
    /// 只在 <see cref="CheckName"/> 通过之后调用
    /// </remarks>
    /// <param name="context">调用上下文（日志记上调用人）</param>
    /// <param name="rule">规则</param>
    /// <param name="side">存到哪一侧</param>
    /// <param name="name">规范过的原始文件名</param>
    /// <param name="head">内容的开头（前 <see cref="FileSignatures.HeadLength"/> 字节）</param>
    /// <returns>相符为成功</returns>
    public Result CheckContent(InvocationContext context, FileTypeRule rule, string side, string name, ReadOnlySpan<byte> head)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(rule);
        ArgumentNullException.ThrowIfNull(name);
        // 系统自己写的文件不核对
        if (rule.Extensions is null)
        {
            return Result.Success();
        }

        // 开头与扩展名对不上，说明是别的内容改了扩展名，拒绝
        var extension = FileKinds.ExtensionOf(name) ?? string.Empty;
        return FileSignatures.Matches(extension, head)
            ? Result.Success()
            : Reject(context, side, name, Error.Validation(FilesErrors.FileContentMismatch, FilesMessages.FileContentMismatch, MessageArguments.Of(("name", name), ("extension", extension))));
    }

    /// <summary>
    /// 规范并核对配置里的一组扩展名
    /// </summary>
    /// <remarks>
    /// 每项要是点加 1 到 19 个字母或数字，转成小写；含禁止的类型或写得不对即抛出，宿主启动失败
    /// </remarks>
    /// <param name="key">配置键（报错用）</param>
    /// <param name="values">配置的值</param>
    /// <returns>扩展名</returns>
    /// <exception cref="InvalidOperationException">有一项写得不对或是禁止的类型</exception>
    public static FrozenSet<string> Normalize(string key, IEnumerable<string> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var normalized = new HashSet<string>(StringComparer.Ordinal);
        // 配置有一项写错就让宿主启动失败，不带着不完整的白名单运行
        foreach (var value in values)
        {
            var extension = value.Trim().ToLowerInvariant();
            if (extension.Length is < 2 or > 20 || extension[0] != '.' || !extension[1..].All(char.IsAsciiLetterOrDigit))
            {
                throw new InvalidOperationException($"{key}: '{value}' is not a file extension such as '.pdf'.");
            }

            // 禁止的类型不能靠配置放开
            if (Forbidden.Contains(extension))
            {
                throw new InvalidOperationException($"{key}: '{extension}' can never be uploaded (executables, scripts, HTML and SVG are refused).");
            }

            normalized.Add(extension);
        }

        return normalized.ToFrozenSet(StringComparer.Ordinal);
    }

    /// <summary>
    /// 拒绝这次上传并记警告日志
    /// </summary>
    /// <param name="context">调用上下文（取上传的用户）</param>
    /// <param name="side">存到哪一侧</param>
    /// <param name="name">规范过的原始文件名</param>
    /// <param name="error">拒绝的原因</param>
    /// <returns>带着这个原因的失败</returns>
    private Result Reject(InvocationContext context, string side, string name, Error error)
    {
        LogRejected(logger, side, ExportTaskService.RequesterOf(context), FileKinds.ExtensionOf(name) ?? "(none)", error.Code);
        return error;
    }

    /// <summary>
    /// 记警告：一次上传被拒
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="side">存到哪一侧</param>
    /// <param name="userId">上传的用户；没有登录用户为空</param>
    /// <param name="extension">扩展名</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "An upload on side {Side} by user {UserId} was refused: extension {Extension} ({Code}).")]
    private static partial void LogRejected(ILogger logger, string side, Guid? userId, string extension, string code);
}
