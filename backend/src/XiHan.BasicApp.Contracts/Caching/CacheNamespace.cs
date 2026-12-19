// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;

namespace XiHan.BasicApp.Contracts.Caching;

/// <summary>
/// 一个能力包登记的缓存键命名空间
/// </summary>
/// <remarks>
/// 缓存管理（Maintenance）只开放登记过的前缀下的键，框架自己的键（如分布式锁）不出现
/// 鉴权相关的命名空间（授权、开放平台签名、套餐门控）登记为只读，删除仍可（删了只是让缓存按需重建）
/// 身份的缓存里是登录与找回流程的票据、验证码与节流计数，看到值就可能冒用，登记为不回显：只列键与过期，不给值
/// </remarks>
/// <param name="Package">包名（小写）</param>
/// <param name="Prefix">键前缀，以 <c>:</c> 结尾，如 <c>access:</c></param>
/// <param name="Values">缓存管理里能对值做什么</param>
public sealed record CacheNamespace(string Package, string Prefix, CacheValueAccess Values)
{
    /// <summary>
    /// 能否在缓存管理里改写值
    /// </summary>
    public bool Editable => Values == CacheValueAccess.Editable;

    /// <summary>
    /// 缓存管理里是否不给值
    /// </summary>
    public bool Hidden => Values == CacheValueAccess.Hidden;
}

/// <summary>
/// 缓存管理里对值的权限
/// </summary>
public enum CacheValueAccess
{
    /// <summary>
    /// 能看、能改写
    /// </summary>
    Editable = 0,

    /// <summary>
    /// 能看、不能改写
    /// </summary>
    ReadOnly = 1,

    /// <summary>
    /// 不回显
    /// </summary>
    Hidden = 2,
}

/// <summary>
/// 缓存键命名空间的登记
/// </summary>
public static class CacheNamespaceServiceCollectionExtensions
{
    /// <summary>
    /// 登记一个包的缓存键命名空间
    /// </summary>
    /// <remarks>
    /// 前缀是包名加 <c>:</c>
    /// </remarks>
    /// <param name="services">服务集合</param>
    /// <param name="package">包名（小写）</param>
    /// <param name="values">缓存管理里能对值做什么</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddCacheNamespace(this IServiceCollection services, string package, CacheValueAccess values)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(package);
        return services.AddSingleton(new CacheNamespace(package, package + ":", values));
    }
}
