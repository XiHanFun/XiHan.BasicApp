// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Plugins.Infrastructure;

namespace XiHan.BasicApp.Host.Endpoints;

/// <summary>
/// 插件模块的普通端点
/// </summary>
/// <remarks>
/// 插件的前端资源：脚本页面经动态 <c>import()</c> 加载，带不了认证头，所以匿名可读（见 <see cref="PluginWeb"/>）；内容按版本不变，长期缓存
/// </remarks>
internal static class PluginEndpoints
{
    /// <summary>
    /// 映射插件模块的普通端点
    /// </summary>
    /// <param name="endpoints">端点路由</param>
    /// <returns>同一构建器</returns>
    public static IEndpointRouteBuilder MapPluginEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        endpoints.MapGet(PluginWeb.RoutePrefix + "{name}/{version}/web/{**path}", Web)
            .Produces(StatusCodes.Status200OK, contentType: "text/javascript")
            .WithName("plugins.web")
            .WithSummary("Read a front-end file of a loaded plugin with script pages anonymously, so the browser can import the page module.")
            .WithTags("plugins")
            .AddEndpointFilter(new AuditedEndpointFilter("plugins.web", audited: false));
        return endpoints;
    }

    /// <summary>
    /// 读插件的一个前端文件
    /// </summary>
    /// <param name="http">请求上下文</param>
    /// <param name="name">插件短名</param>
    /// <param name="version">插件版本</param>
    /// <param name="path">包里 <c>web/</c> 之后的路径</param>
    /// <param name="catalog">插件的运行期目录</param>
    /// <returns>文件内容，没加载、版本不对或没有这个文件时是对应的错误</returns>
    private static IResult Web(HttpContext http, string name, string version, string path, PluginRuntimeCatalog catalog)
    {
        var found = PluginWeb.Find(catalog, name, version, path);
        if (!found.TryGetValue(out var file))
        {
            return FileEndpoints.Fail(FileEndpoints.ContextOf(http), found.Error!);
        }

        // 地址里带着版本，同一地址的内容不会变，缓存一年；不让浏览器猜内容类型
        http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        return Results.File(file.Path, file.ContentType);
    }
}
