// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Buffers.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Identity.Operations.Auth;
using XiHan.BasicApp.Identity.Operations.MyTrustedDevices;
using XiHan.Framework.Kernel.Operations;

namespace XiHan.BasicApp.Identity.Infrastructure;

/// <summary>
/// 本次请求带来的与要写回的设备 Cookie（请求作用域）
/// </summary>
/// <remarks>
/// 设备 Cookie 是服务端签发的随机值，认出一台浏览器：登录时按它判断新设备与可信设备（<see cref="UserDevices"/>）
/// 操作不碰 HTTP，由宿主在 <c>UseXiHan()</c> 之前装上 <see cref="DeviceCookieBridge"/>，只对 <see cref="Operations"/> 这几个操作把 Cookie 读进来、在响应开始前写回
/// HttpOnly、<c>SameSite=Strict</c>、HTTPS 下 <c>Secure</c>，脚本读不到；Path 取 <c>/api/</c>：Cookie 的路径按「/」分段匹配，<c>/api/auth</c> 匹配不上 <c>/api/auth:login</c>
/// 前后端须同源（Vite 代理与前端镜像的 nginx 都是），不经 HTTP 的调用没有设备 Cookie，一律当作新设备
/// </remarks>
public sealed class DeviceCookie
{
    /// <summary>
    /// Cookie 名
    /// </summary>
    public const string Name = "xh_device";

    /// <summary>
    /// Cookie 的路径
    /// </summary>
    public const string Path = "/api/";

    /// <summary>
    /// 读写设备 Cookie 的操作
    /// </summary>
    public static IReadOnlySet<string> Operations { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        Login.Id, LoginByCode.Id, ExternalLogin.Id, LoginByPasskey.Id, VerifyTwoFactor.Id, ListMyTrustedDevices.Id,
    };

    /// <summary>
    /// Cookie 的有效期
    /// </summary>
    /// <remarks>
    /// 浏览器最多认 400 天；每次登录都写回，常用的设备一直不过期
    /// </remarks>
    public static TimeSpan Lifetime { get; } = TimeSpan.FromDays(400);

    /// <summary>
    /// 请求带来的设备 Cookie
    /// </summary>
    /// <remarks>
    /// 没带或格式不对为 <see langword="null"/>
    /// </remarks>
    public string? Incoming { get; internal set; }

    /// <summary>
    /// 要写回的设备 Cookie
    /// </summary>
    public string? Outgoing { get; private set; }

    /// <summary>
    /// 记下要写回的设备 Cookie
    /// </summary>
    /// <param name="token">设备 Cookie 的值</param>
    public void Issue(string token)
    {
        ArgumentException.ThrowIfNullOrEmpty(token);
        Outgoing = token;
    }

    /// <summary>
    /// 是不是签发出去的格式：32 字节随机数的 base64url（43 个字符）
    /// </summary>
    /// <param name="value">请求带来的 Cookie 值</param>
    /// <returns>格式对得上为真</returns>
    internal static bool IsWellFormed(string? value)
        => value is { Length: 43 } && Base64Url.IsValid(value, out var length) && length == 32;
}

/// <summary>
/// 设备 Cookie 与操作之间的桥
/// </summary>
/// <remarks>
/// 宿主在 <c>UseXiHan()</c> 之前装上：调用 <see cref="DeviceCookie.Operations"/> 时把请求的 Cookie 读进 <see cref="DeviceCookie"/>，操作记下要写回的，响应开始前写出
/// </remarks>
public static class DeviceCookieBridge
{
    /// <summary>
    /// 装上设备 Cookie 的桥
    /// </summary>
    /// <param name="app">应用</param>
    /// <returns>应用</returns>
    public static IApplicationBuilder UseDeviceCookie(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Use(async (httpContext, next) =>
        {
            // 只管用得着设备 Cookie 的几个操作，其余请求原样放过
            if (httpContext.GetEndpoint()?.Metadata.GetMetadata<OperationDescriptor>() is { } operation && DeviceCookie.Operations.Contains(operation.Id))
            {
                var cookie = httpContext.RequestServices.GetRequiredService<DeviceCookie>();
                // 格式不对的当作没带，不拿它去认设备
                var raw = httpContext.Request.Cookies[DeviceCookie.Name];
                cookie.Incoming = DeviceCookie.IsWellFormed(raw) ? raw : null;
                // 响应开始发送后就加不了头，所以挂在发送之前写回；操作没给新值就不写
                httpContext.Response.OnStarting(() =>
                {
                    if (cookie.Outgoing is { } token)
                    {
                        httpContext.Response.Cookies.Append(DeviceCookie.Name, token, new CookieOptions
                        {
                            HttpOnly = true,
                            Secure = httpContext.Request.IsHttps,
                            SameSite = SameSiteMode.Strict,
                            Path = DeviceCookie.Path,
                            MaxAge = DeviceCookie.Lifetime,
                            IsEssential = true,
                        });
                    }

                    return Task.CompletedTask;
                });
            }

            await next(httpContext).ConfigureAwait(false);
        });
    }
}
