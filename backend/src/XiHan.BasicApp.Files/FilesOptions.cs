// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.Framework.ObjectStorage.Abstractions.Multipart;

namespace XiHan.BasicApp.Files;

/// <summary>
/// 文件包的配置（<c>BasicApp:Files</c>）
/// </summary>
public sealed class FilesOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string Section = "BasicApp:Files";

    /// <summary>
    /// 本地存储的根目录
    /// </summary>
    /// <remarks>
    /// 相对路径按内容根目录解析。缺省 <c>App_Data/files</c>。各本地存储配置的桶是它下面的子目录
    /// </remarks>
    public string LocalRootPath { get; init; } = "App_Data/files";

    /// <summary>
    /// 单个文件的大小上限（字节），缺省 100 MiB
    /// </summary>
    public long MaxUploadBytes { get; init; } = 100L * 1024 * 1024;

    /// <summary>
    /// 分片上传每片的大小（字节），缺省 8 MiB
    /// </summary>
    /// <remarks>
    /// 不小于存储的最小分片（5 MiB）；文件大到超过一万片时按文件大小放大
    /// </remarks>
    public long UploadPartBytes { get; init; } = 8L * 1024 * 1024;

    /// <summary>
    /// 分片上传从发起到完成的时限，缺省 24 小时
    /// </summary>
    public TimeSpan UploadLifetime { get; init; } = TimeSpan.FromHours(24);

    /// <summary>
    /// 签名下载地址的缺省有效期，缺省 30 分钟
    /// </summary>
    public TimeSpan LinkLifetime { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// 签名下载地址的最长有效期，缺省 7 天
    /// </summary>
    public TimeSpan MaxLinkLifetime { get; init; } = TimeSpan.FromDays(7);

    /// <summary>
    /// 通用的上传白名单（小写含点）
    /// </summary>
    /// <remarks>
    /// <c>BasicApp:Files:Upload:AllowedExtensions</c>，不配即 <see cref="FileTypeRules.DefaultExtensions"/>；文件库与业务表单的文件引用按它核对，业务附件没另设的也按它
    /// </remarks>
    public IReadOnlySet<string> AllowedExtensions { get; init; } = FileTypeRules.DefaultExtensions;

    /// <summary>
    /// 业务附件按来源另设的上传白名单
    /// </summary>
    /// <remarks>
    /// <c>BasicApp:Files:Upload:AttachmentExtensions:&lt;来源&gt;</c>（如 <c>chat</c>）；没设的来源按通用白名单
    /// </remarks>
    public IReadOnlyDictionary<string, IReadOnlySet<string>> AttachmentExtensions { get; init; } = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);

    /// <summary>
    /// 从配置读取文件包选项
    /// </summary>
    /// <remarks>
    /// 本地根目录按宿主的内容根目录解析成绝对路径；上传白名单写得不对或含禁止的类型即抛出（<see cref="FileTypeRules.Normalize"/>）
    /// </remarks>
    /// <param name="configuration">配置</param>
    /// <param name="environment">宿主环境（没有时按当前目录解析）</param>
    /// <returns>选项</returns>
    public static FilesOptions FromConfiguration(IConfiguration configuration, IHostEnvironment? environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(Section);
        var defaults = new FilesOptions();
        var root = section[nameof(LocalRootPath)] is { Length: > 0 } configured ? configured : defaults.LocalRootPath;
        var rules = section.GetSection("Upload");
        // 上传白名单：通用一份，业务附件按来源各一份；没配或配成空的来源不记，用的时候按通用的来
        var allowed = ValuesOf(rules.GetSection(nameof(AllowedExtensions)));
        var attachments = new Dictionary<string, IReadOnlySet<string>>(StringComparer.Ordinal);
        foreach (var source in rules.GetSection(nameof(AttachmentExtensions)).GetChildren())
        {
            var values = ValuesOf(source);
            if (values.Count > 0)
            {
                attachments[source.Key] = FileTypeRules.Normalize($"{Section}:Upload:{nameof(AttachmentExtensions)}:{source.Key}", values);
            }
        }

        // 数字与时长没配或写得不合法就用缺省值，分片大小再低也不低于存储要求的下限
        return new FilesOptions
        {
            LocalRootPath = Path.GetFullPath(root, environment?.ContentRootPath ?? Directory.GetCurrentDirectory()),
            MaxUploadBytes = long.TryParse(section[nameof(MaxUploadBytes)], out var max) && max > 0 ? max : defaults.MaxUploadBytes,
            UploadPartBytes = long.TryParse(section[nameof(UploadPartBytes)], out var part) ? Math.Max(part, BlobMultipart.MinPartBytes) : defaults.UploadPartBytes,
            UploadLifetime = TimeSpan.TryParse(section[nameof(UploadLifetime)], out var upload) && upload > TimeSpan.Zero ? upload : defaults.UploadLifetime,
            LinkLifetime = TimeSpan.TryParse(section[nameof(LinkLifetime)], out var lifetime) && lifetime > TimeSpan.Zero ? lifetime : defaults.LinkLifetime,
            MaxLinkLifetime = TimeSpan.TryParse(section[nameof(MaxLinkLifetime)], out var longest) && longest > TimeSpan.Zero ? longest : defaults.MaxLinkLifetime,
            AllowedExtensions = allowed.Count > 0 ? FileTypeRules.Normalize($"{Section}:Upload:{nameof(AllowedExtensions)}", allowed) : defaults.AllowedExtensions,
            AttachmentExtensions = attachments,
        };
    }

    /// <summary>
    /// 读配置里的一组文本，去掉空的
    /// </summary>
    /// <param name="section">配置节</param>
    /// <returns>各项的值；没配为空列表</returns>
    private static List<string> ValuesOf(IConfigurationSection section)
        => [.. section.GetChildren().Select(static child => child.Value).Where(static value => !string.IsNullOrWhiteSpace(value)).Select(static value => value!)];
}
