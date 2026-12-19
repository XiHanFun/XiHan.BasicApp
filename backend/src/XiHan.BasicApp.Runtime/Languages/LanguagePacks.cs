// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.Framework.Localization.Abstractions;
using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Runtime.Languages;

/// <summary>
/// 附加语言包
/// </summary>
/// <remarks>
/// 内置的 10 种语言之外，二开把别的语言放进自己仓库里的资源工程：每个消息目录一个文件夹，文件是 <c>Localization/&lt;目录名&gt;/&lt;区域&gt;.json</c>（目录名如 <c>basicapp.files</c>，见各包 <c>&lt;包&gt;Messages.CatalogName</c>），
/// 嵌入资源的逻辑名照文件夹写（<c>LogicalName="Localization/%(RecursiveDir)%(Filename)%(Extension)"</c>）。登记后与同名目录合并，只翻了一部分的键沿框架的回退链落到默认区域（en-US）；
/// 语言包不能改内置语言已有的文案（同键同区域不同即启动失败）。这种语言还要写进配置 <c>XiHan:Localization:Locales</c> 才会被协商到
/// </remarks>
public static class LanguagePacks
{
    /// <summary>
    /// 语言包资源的逻辑名前缀
    /// </summary>
    public const string ResourcePrefix = "Localization/";

    /// <summary>
    /// 登记一个语言包
    /// </summary>
    /// <remarks>
    /// 按文件夹分组，每个文件夹登记成一份同名消息目录；程序集里一个语言包资源都没有时抛出
    /// </remarks>
    /// <param name="services">服务集合</param>
    /// <param name="anchor">语言包程序集里的任意类型</param>
    /// <returns>同一服务集合</returns>
    public static IServiceCollection AddLanguagePack(this IServiceCollection services, Type anchor)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(anchor);
        // 资源名形如「Localization/目录名/区域.json」：取到最后一个分隔符为止即文件夹，同一文件夹的各个区域归成一份目录
        var folders = anchor.Assembly.GetManifestResourceNames()
            .Where(static name => name.StartsWith(ResourcePrefix, StringComparison.Ordinal) && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            .Select(static name => name[..(name.LastIndexOfAny(['/', '\\']) + 1)])
            .Where(static folder => folder.Length > ResourcePrefix.Length)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        // 一个都没有多半是没嵌入或逻辑名写错，启动时就报出来
        if (folders.Count == 0)
        {
            throw new InvalidOperationException($"Assembly '{anchor.Assembly.GetName().Name}' has no embedded '{ResourcePrefix}<catalog>/<locale>.json' resources.");
        }

        foreach (var folder in folders)
        {
            // 去掉前缀与末尾的分隔符即目录名，与内置的同名目录合并
            services.AddMessageCatalog(MessageCatalog.FromEmbeddedResources(folder[ResourcePrefix.Length..^1], anchor, folder));
        }

        return services;
    }
}
