// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.IO.Compression;
using System.Runtime.InteropServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Files.Domain.Services;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 插件包在本机的解包目录（单例）
/// </summary>
/// <remarks>
/// 每个版本解到 <c>&lt;缓存目录&gt;/&lt;清单 ID&gt;/&lt;版本 ID&gt;/</c>：版本的内容不会变，目录在就直接用；不在时从 Files 取包、按安装时的 SHA-256 核对、解到临时目录再整体改名，半途失败不留半个目录
/// 当前平台的 <c>runtimes/&lt;运行时标识&gt;/</c> 铺到目录的根上，与框架清单放在一起：框架宿主按清单的 <c>entry</c> 相对插件目录找入口，插件按自己所在的目录读清单；别的平台的运行时目录不解
/// 非 Windows 上给铺过来的运行时文件加执行位（zip 带的权限不可靠）
/// 存储读不出（对象或它的元数据坏了）同样算包不可用；包没问题、本机目录写不进去的另报一个错误码。两种异常都写进日志
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="options">插件模块选项</param>
/// <param name="logger">日志</param>
public sealed partial class PluginCache(IServiceScopeFactory scopes, PluginsOptions options, ILogger<PluginCache> logger)
{
    /// <summary>
    /// 复制包内容的缓冲区大小
    /// </summary>
    private const int BufferSize = 81920;

    /// <summary>
    /// 一个版本的解包目录
    /// </summary>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="versionId">版本 ID</param>
    public string DirectoryOf(string manifestId, Guid versionId) => Path.Combine(options.CacheDirectory, manifestId, versionId.ToString("N"));

    /// <summary>
    /// 确保版本已解包
    /// </summary>
    /// <param name="release">要加载的版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>解包目录；包文件不在或散列不符 <c>PLUGINS_UNAVAILABLE_102</c>，解包目录写不进去 <c>PLUGINS_UNAVAILABLE_107</c></returns>
    public async Task<Result<string>> EnsureAsync(PluginRelease release, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(release);
        var target = DirectoryOf(release.ManifestId, release.VersionId);
        // 版本的内容不会变，目录在就是解好的
        if (Directory.Exists(target))
        {
            return target;
        }

        // 先解到临时目录，成功了才整体改名
        var staging = $"{target}.staging-{Guid.NewGuid():N}";
        try
        {
            try
            {
                // 先把目录建出来：写不进去就不用再去存储取包
                Directory.CreateDirectory(staging);
            }
            catch (Exception exception) when (IsUnwritable(exception))
            {
                return Unwritable(release, exception);
            }

            Result extracted;
            try
            {
                extracted = await StoreScope.ReadAsync(scopes, (services, ct) => ExtractAsync(services.GetRequiredService<FileService>(), release, staging, ct), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // 存储里的对象坏了也算包不可用，原因只写日志
                LogUnreadable(logger, exception, release.ManifestId, release.Version);
                return Unavailable(release);
            }

            if (extracted.IsFailure)
            {
                return extracted.Error!;
            }

            try
            {
                Directory.Move(staging, target);
            }
            catch (IOException) when (Directory.Exists(target))
            {
                // 另一次对齐同时解好了同一版本：内容相同，用它的
            }
            catch (Exception exception) when (IsUnwritable(exception))
            {
                return Unwritable(release, exception);
            }

            return target;
        }
        finally
        {
            // 没改成名的临时目录清掉，不留半成品
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }
        }
    }

    /// <summary>
    /// 包不可用的错误
    /// </summary>
    /// <param name="release">要加载的版本</param>
    /// <returns><c>PLUGINS_UNAVAILABLE_102</c>，参数里是短名与版本号</returns>
    private static Error Unavailable(PluginRelease release)
        => Error.Unavailable(PluginsErrors.PackageUnavailable, PluginsMessages.PackageUnavailable, MessageArguments.Of(("name", release.Name), ("version", release.Version)));

    /// <summary>
    /// 是不是写不进本机目录的异常
    /// </summary>
    /// <param name="exception">建目录、写文件或改名时的异常</param>
    /// <returns>没有权限、目录建不出或磁盘满了这类为真</returns>
    private static bool IsUnwritable(Exception exception) => exception is IOException or UnauthorizedAccessException;

    /// <summary>
    /// 解包目录写不进去的错误，原因写进日志
    /// </summary>
    /// <param name="release">要加载的版本</param>
    /// <param name="exception">写目录时的异常</param>
    /// <returns><c>PLUGINS_UNAVAILABLE_107</c>，参数里是短名、版本号与配置的解包目录</returns>
    private Error Unwritable(PluginRelease release, Exception exception)
    {
        LogUnwritable(logger, exception, release.ManifestId, release.Version, options.CacheDirectory);
        return Error.Unavailable(PluginsErrors.CacheUnwritable, PluginsMessages.CacheUnwritable, MessageArguments.Of(("name", release.Name), ("version", release.Version), ("directory", options.CacheDirectory)));
    }

    /// <summary>
    /// 取包、核对散列并解到临时目录
    /// </summary>
    /// <param name="files">文件服务</param>
    /// <param name="release">要加载的版本</param>
    /// <param name="staging">解到哪个临时目录，之后由调用方改名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>取不到包、散列不符或条目不合规都是 <c>PLUGINS_UNAVAILABLE_102</c>；写不进临时目录 <c>PLUGINS_UNAVAILABLE_107</c></returns>
    private async Task<Result> ExtractAsync(FileService files, PluginRelease release, string staging, CancellationToken cancellationToken)
    {
        var found = await files.FindAsync(TenantIds.Platform, release.FileId, cancellationToken).ConfigureAwait(false);
        if (!found.TryGetValue(out var file))
        {
            return Unavailable(release);
        }

        var opened = await files.OpenAsync(file, null, cancellationToken).ConfigureAwait(false);
        if (!opened.TryGetValue(out var content))
        {
            return Unavailable(release);
        }

        // zip 要能定位：先落到关闭即删的临时文件上
        var temporary = new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, BufferSize, FileOptions.DeleteOnClose | FileOptions.Asynchronous);
        await using (temporary.ConfigureAwait(false))
        {
            await using (content.ConfigureAwait(false))
            {
                await content.Content.CopyToAsync(temporary, BufferSize, cancellationToken).ConfigureAwait(false);
            }

            // 安装时核对过的包：这里只认散列，条目的安全规则由读包时一并再查一遍
            var read = await PluginPackage.ReadAsync(temporary, options.MaxPackageBytes, cancellationToken).ConfigureAwait(false);
            if (!read.TryGetValue(out var package) || !string.Equals(package.Sha256, release.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                return Unavailable(release);
            }

            // 散列对上了，回到开头逐个条目解出来
            temporary.Position = 0;
            using var archive = new ZipArchive(temporary, ZipArchiveMode.Read, leaveOpen: true);
            var root = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
            var executables = $"runtimes/{RuntimeInformation.RuntimeIdentifier}/";
            foreach (var entry in archive.Entries.Where(static e => !e.FullName.EndsWith('/')))
            {
                // 当前平台的运行时文件去掉前缀铺到根上，别的平台的不解
                var runtime = entry.FullName.StartsWith(executables, StringComparison.Ordinal);
                if (!runtime && entry.FullName.StartsWith("runtimes/", StringComparison.Ordinal))
                {
                    continue;
                }

                var destination = Path.GetFullPath(Path.Combine(staging, runtime ? entry.FullName[executables.Length..] : entry.FullName));
                // 路径越出临时目录的条目不写，整个包当作不可用；运行时文件与根上的同名在安装时已经拦下，这里撞上同样处理
                if (!destination.StartsWith(root, StringComparison.Ordinal) || File.Exists(destination))
                {
                    return Unavailable(release);
                }

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                    await entry.ExtractToFileAsync(destination, overwrite: false, cancellationToken).ConfigureAwait(false);
                    // zip 带的权限不可靠，自己给运行时文件补上执行位
                    if (!OperatingSystem.IsWindows() && runtime)
                    {
                        File.SetUnixFileMode(destination, File.GetUnixFileMode(destination) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
                    }
                }
                catch (Exception exception) when (IsUnwritable(exception))
                {
                    // 包已经核对过，写到一半失败是目录的问题（磁盘满了、权限变了）
                    return Unwritable(release, exception);
                }
            }
        }

        return Result.Success();
    }

    /// <summary>
    /// 记下从存储里读不出的包
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">读取时的异常</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="version">版本号</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The package of plugin {ManifestId} {Version} could not be read from file storage.")]
    private static partial void LogUnreadable(ILogger logger, Exception exception, string manifestId, string version);

    /// <summary>
    /// 记下写不进解包目录的包
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">写目录时的异常</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="version">版本号</param>
    /// <param name="directory">配置的解包目录</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The package of plugin {ManifestId} {Version} could not be unpacked into {Directory}; check that the directory is writable and the disk has free space.")]
    private static partial void LogUnwritable(ILogger logger, Exception exception, string manifestId, string version, string directory);
}
