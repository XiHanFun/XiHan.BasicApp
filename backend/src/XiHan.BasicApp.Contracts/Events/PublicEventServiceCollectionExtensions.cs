// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;

namespace XiHan.BasicApp.Contracts.Events;

/// <summary>
/// 公开事件的登记
/// </summary>
public static class PublicEventServiceCollectionExtensions
{
    /// <summary>
    /// 登记本包发出的公开事件
    /// </summary>
    /// <remarks>
    /// 发出它的包在 <c>Configure</c> 里登记，登记的是 <see cref="PublicEvents"/> 里的那一项，以 <see cref="PublicEvent"/> 进容器
    /// Webhook 订阅选事件只列出登记过的：可选模块关掉时它的事件不登记，也就不列出、不取名字；插件申请与事件契约仍按 <see cref="PublicEvents.All"/>
    /// 主题不是公开事件抛出 <see cref="ArgumentException"/>；同一主题登记两次只算一次
    /// </remarks>
    /// <param name="services">服务集合</param>
    /// <param name="topic">主题，取 <see cref="Topics"/> 的常量</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddPublicEvent(this IServiceCollection services, string topic)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentException.ThrowIfNullOrWhiteSpace(topic);
        // 不在公开事件清单里的主题直接抛出，写错了启动时就发现
        var item = PublicEvents.Find(topic) ?? throw new ArgumentException($"'{topic}' is not a public event; add it to {nameof(PublicEvents)} first.", nameof(topic));
        // 同一主题已登记过就不再加
        if (!services.Any(d => d.ServiceType == typeof(PublicEvent) && !d.IsKeyedService && ReferenceEquals(d.ImplementationInstance, item)))
        {
            services.AddSingleton(item);
        }

        return services;
    }
}
