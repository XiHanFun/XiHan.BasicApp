// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Frozen;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 插件的前端资源
/// </summary>
/// <remarks>
/// 脚本页面与它引用的资源在解开的包的 <c>web/</c> 下，由宿主的普通端点 <c>GET /api/plugins/&lt;短名&gt;/&lt;版本&gt;/web/…</c> 匿名读出：
/// 动态 <c>import()</c> 带不了认证头，这里只放前端代码与文案、不含数据。只有本节点已加载、带脚本页面（即已获准 <c>ui:script</c>、签名受信任）的插件、当前加载的版本可读
/// </remarks>
public static class PluginWeb
{
    /// <summary>
    /// 端点的路由前缀
    /// </summary>
    public const string RoutePrefix = "/api/plugins/";

    /// <summary>
    /// 可读的文件种类：扩展名 → 内容类型
    /// </summary>
    /// <remarks>
    /// 只有脚本、样式、数据与图片字体；HTML 与 SVG 能带脚本，按地址直接打开会在宿主的源上执行，不提供
    /// </remarks>
    private static readonly FrozenDictionary<string, string> _contentTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [".js"] = "text/javascript; charset=utf-8",
        [".mjs"] = "text/javascript; charset=utf-8",
        [".css"] = "text/css; charset=utf-8",
        [".json"] = "application/json; charset=utf-8",
        [".map"] = "application/json; charset=utf-8",
        [".png"] = "image/png",
        [".jpg"] = "image/jpeg",
        [".jpeg"] = "image/jpeg",
        [".webp"] = "image/webp",
        [".gif"] = "image/gif",
        [".ico"] = "image/x-icon",
        [".woff"] = "font/woff",
        [".woff2"] = "font/woff2",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 脚本页面模块的地址
    /// </summary>
    /// <param name="plugin">已加载的插件</param>
    /// <param name="file">模块在包里的路径（<c>web/</c> 下）</param>
    /// <returns>含前缀的地址，各段按 URL 转义</returns>
    public static string UrlOf(LoadedPlugin plugin, string file)
    {
        ArgumentNullException.ThrowIfNull(plugin);
        ArgumentException.ThrowIfNullOrWhiteSpace(file);
        return RoutePrefix + Uri.EscapeDataString(plugin.Name) + "/" + Uri.EscapeDataString(plugin.Version) + "/" + string.Join('/', file.Split('/').Select(Uri.EscapeDataString));
    }

    /// <summary>
    /// 找一个前端文件
    /// </summary>
    /// <remarks>
    /// 路径只收 <c>web/</c> 之后的相对正斜杠路径：空段、<c>.</c>、<c>..</c>、反斜杠、盘符与不在 <see cref="_contentTypes"/> 里的扩展名都按不存在
    /// </remarks>
    /// <param name="catalog">运行期目录</param>
    /// <param name="name">短名</param>
    /// <param name="version">版本</param>
    /// <param name="path"><c>web/</c> 之后的路径</param>
    /// <returns>文件的完整路径与内容类型；找不到为 <see cref="PluginsErrors.WebFileNotFound"/></returns>
    public static Result<PluginWebFile> Find(PluginRuntimeCatalog catalog, string name, string version, string path)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        // 哪一步不合都回同一个「不存在」
        var missing = Error.NotFound(PluginsErrors.WebFileNotFound, PluginsMessages.WebFileNotFound, MessageArguments.Of(("name", name), ("version", version), ("path", path)));
        var plugin = catalog.Loaded.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.Ordinal));
        // 插件没加载或没有脚本、版本不是当前加载的、路径不安全、扩展名不提供，都按不存在
        if (plugin?.WebRoot is not { } root || !string.Equals(plugin.Version, version, StringComparison.Ordinal) || !IsSafe(path) || !_contentTypes.TryGetValue(Path.GetExtension(path), out var contentType))
        {
            return missing;
        }

        // 规整成完整路径后再核对一次没有越出前端资源目录
        var directory = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var file = Path.GetFullPath(Path.Combine(directory, path));
        return file.StartsWith(directory, StringComparison.Ordinal) && File.Exists(file)
            ? new PluginWebFile(file, contentType)
            : missing;
    }

    /// <summary>
    /// 路径是否只由普通的相对段组成
    /// </summary>
    /// <remarks>
    /// 空段、<c>.</c>、<c>..</c>、反斜杠与盘符都可能让路径越出 <c>web/</c>，一律不收
    /// </remarks>
    /// <param name="path"><c>web/</c> 之后的路径</param>
    /// <returns>可以拿去拼本地路径为真</returns>
    private static bool IsSafe(string path)
        => path.Length > 0
            && !path.Contains('\\', StringComparison.Ordinal)
            && !path.Contains(':', StringComparison.Ordinal)
            && path.Split('/').All(static s => s.Length > 0 && s != "." && s != "..");
}

/// <summary>
/// 找到的前端文件
/// </summary>
/// <param name="Path">本地完整路径</param>
/// <param name="ContentType">内容类型</param>
public sealed record PluginWebFile(string Path, string ContentType);
