// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.Json;
using XiHan.BasicApp.Contracts.Security;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.Framework.Primitives.Manifests;
using PluginPermissions = XiHan.Framework.Kernel.Plugins.PluginPermissions;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 一个启用的插件应当以什么样子加载
/// </summary>
/// <remarks>
/// 对齐服务从库里读出：当前版本、它的两份清单原文与批准的授予；同一插件的版本或授予变了即要重新加载
/// </remarks>
/// <param name="PluginId">插件 ID</param>
/// <param name="ManifestId">清单 ID</param>
/// <param name="Name">短名</param>
/// <param name="Isolation">隔离级别</param>
/// <param name="VersionId">当前版本 ID</param>
/// <param name="Version">当前版本号</param>
/// <param name="FileId">包文件 ID</param>
/// <param name="Sha256">包的 SHA-256</param>
/// <param name="Signer">上传核对时的签名结论</param>
/// <param name="DescriptorJson">旁挂清单原文</param>
/// <param name="Grants">批准的授予（排序后）</param>
/// <param name="LastErrorCode">库里记的最近一次加载失败的错误码</param>
public sealed record PluginRelease(
    Guid PluginId,
    string ManifestId,
    string Name,
    PluginIsolation Isolation,
    Guid VersionId,
    string Version,
    Guid FileId,
    string Sha256,
    PluginSigner Signer,
    string DescriptorJson,
    IReadOnlyList<string> Grants,
    string? LastErrorCode)
{
    /// <summary>
    /// 交给框架插件宿主的授予
    /// </summary>
    /// <remarks>
    /// 去掉 BasicApp 自己解释的四类：<c>callback:</c>（插件主体持有的宿主权限码）、<c>event:</c>（订阅的公开事件）、<c>data-scope:</c>（插件主体的数据范围）与 <c>ui:script</c>（前端的脚本）
    /// </remarks>
    public PluginPermissions HostGrant => new(Grants.Where(static g => !g.StartsWith(PluginInspector.CallbackPrefix, StringComparison.Ordinal) && !g.StartsWith(PluginInspector.EventPrefix, StringComparison.Ordinal) && !string.Equals(g, PluginInspector.DataScopeAll, StringComparison.Ordinal) && !string.Equals(g, PluginInspector.ScriptGrant, StringComparison.Ordinal)));

    /// <summary>
    /// 批准订阅的公开事件
    /// </summary>
    public IReadOnlySet<string> ApprovedEvents => Grants.Where(static g => g.StartsWith(PluginInspector.EventPrefix, StringComparison.Ordinal)).Select(static g => g[PluginInspector.EventPrefix.Length..]).ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// 与另一份是否同一个版本、同一组授予
    /// </summary>
    /// <param name="other">另一份</param>
    public bool SameAs(PluginRelease other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return VersionId == other.VersionId && Grants.SequenceEqual(other.Grants, StringComparer.Ordinal);
    }

    /// <summary>
    /// 旁挂清单
    /// </summary>
    public PluginDescriptor ReadDescriptor()
        => JsonSerializer.Deserialize(DescriptorJson, PluginsJsonContext.Default.PluginDescriptor)
            ?? throw new InvalidOperationException($"The descriptor of plugin '{ManifestId}' version '{Version}' is empty.");

    /// <summary>
    /// 加载成功后交给宿主的运行期贡献
    /// </summary>
    /// <remarks>
    /// 权限码的作用侧与审计取旁挂清单，显示名与说明取插件消息目录里 en-US 的 <c>permissions.&lt;码&gt;.name</c> / <c>.description</c>，没有显示名就用权限码本身
    /// </remarks>
    /// <param name="files">读入的文件原文：声明式页面的描述、10 种区域的文案、打印数据源的定义与审批业务的缺省定义，按包里的路径</param>
    /// <param name="text">按消息键取 en-US 模板，没有为空</param>
    /// <param name="directory">解开的包所在的本地目录</param>
    /// <returns>运行期贡献</returns>
    public LoadedPlugin ToLoaded(IReadOnlyDictionary<string, string> files, Func<string, string?> text, string directory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(text);
        var descriptor = ReadDescriptor();
        // 旁挂清单说有哪些贡献，读入的文件给出内容，批准的授予给出回调权限码与数据范围，带脚本的才有前端资源目录
        return new LoadedPlugin(
            ManifestId,
            Name,
            Version,
            descriptor.PluginApi,
            [.. descriptor.Permissions.Select(p => new PermissionDescriptor(p.Code, text(PermissionKey(p.Code, "name")) ?? p.Code, p.Scope, p.Audited, text(PermissionKey(p.Code, "description"))))],
            [.. descriptor.Pages.Select(p => new LoadedPluginPage(p.Code, p.Route, p.TitleKey, p.Icon, p.Order, p.Permission, p.View.Kind, p.View.IsSchema ? files[p.View.File] : null, p.View.IsScript ? p.View.File : null))],
            PluginExtensionPoints.WidgetsOf(descriptor),
            [.. PluginExtensionPoints.PrintsOf(descriptor).Select(p => PluginExtensionPoints.ToDefinition(p.Code, PluginExtensionPoints.ReadPrintFile(files[p.File])))],
            [.. PluginExtensionPoints.BusinessesOf(descriptor).Select(b => new LoadedPluginBusiness(b, PluginExtensionPoints.FormComponentOf(Name, b.Code), b.Definition is { } definition ? files[definition] : null))],
            PluginInspector.Locales.ToDictionary(static locale => locale, locale => TextsOf(files[PluginTexts.EntryOf(locale)], locale), StringComparer.Ordinal),
            [.. Grants.Where(static g => g.StartsWith(PluginInspector.CallbackPrefix, StringComparison.Ordinal)).Select(static g => g[PluginInspector.CallbackPrefix.Length..])],
            Grants.Contains(PluginInspector.DataScopeAll, StringComparer.Ordinal),
            PluginInspector.HasScripts(descriptor) ? Path.Combine(directory, PluginInspector.WebDirectory.TrimEnd('/')) : null);
    }

    /// <summary>
    /// 读一个区域的前端文案
    /// </summary>
    /// <remarks>
    /// 安装时核对过，读不出说明缓存目录被改过
    /// </remarks>
    /// <param name="json">文案原文</param>
    /// <param name="locale">区域</param>
    /// <returns>摊平后的键与文本</returns>
    private IReadOnlyDictionary<string, string> TextsOf(string json, string locale)
        => PluginTexts.TryRead(json, Name, out var texts, out var key)
            ? texts
            : throw new InvalidOperationException($"The front-end texts of plugin '{ManifestId}' version '{Version}' in locale '{locale}' are invalid at '{key}'.");

    /// <summary>
    /// 权限码显示名或说明的消息键
    /// </summary>
    /// <param name="code">权限码</param>
    /// <param name="part">取哪一项：<c>name</c> 或 <c>description</c></param>
    /// <returns>消息键，权限码里的连字符换成下划线</returns>
    private static string PermissionKey(string code, string part) => "permissions." + code.Replace('-', '_') + "." + part;
}
