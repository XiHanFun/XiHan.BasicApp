// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Caching.Redis;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Messaging.RabbitMQ;
using XiHan.Framework.Messaging.Redis;
using XiHan.Framework.Security.WebAuthn;

namespace XiHan.BasicApp.Host;

/// <summary>
/// 按配置装配的 Provider
/// </summary>
/// <remarks>
/// 方案 5.13：配了连接才装 Redis（连同两级缓存）与消息代理，没配即 Full Profile 的内存实现，单机零外部依赖；配了依赖方 ID 才装 WebAuthn（通行密钥）
/// 连接的来源与框架 Provider 读取时同一套：显式的 <c>XiHan:Caching:Redis:Configuration</c> / <c>XiHan:Messaging:RabbitMQ:Configuration</c> / <c>XiHan:Messaging:Redis:Configuration</c>，
/// 或绑定 <c>cache</c> / <c>queue</c>（<c>XiHan:Bindings</c> 与 <c>SERVICE_BINDING_ROOT</c> 目录）；值为空白即没配
/// 消息代理只装一个：绑定 <c>queue</c> 的类型是 <c>cache:distributed</c> 或配了 <c>XiHan:Messaging:Redis:Configuration</c> 即 Redis Streams，其余配了的是 RabbitMQ；两个都配了启动即报错
/// 配了而连不上时由 Provider 在启动时报错中断，不退回内存实现
/// </remarks>
public sealed record HostProviders
{
    /// <summary>
    /// 是否装配 Redis 共享缓存与两级缓存
    /// </summary>
    public bool Redis { get; init; }

    /// <summary>
    /// 是否装配 RabbitMQ 消息代理
    /// </summary>
    public bool RabbitMQ { get; init; }

    /// <summary>
    /// 是否装配 Redis Streams 消息代理
    /// </summary>
    /// <remarks>
    /// 与 <see cref="RabbitMQ"/> 互斥：发件箱派发、CloudEvents 的发布模式与各包的消息处理方经 Redis 的流与消费组竞争消费
    /// </remarks>
    public bool RedisMessaging { get; init; }

    /// <summary>
    /// 是否装配 WebAuthn（通行密钥）
    /// </summary>
    /// <remarks>
    /// <c>XiHan:Security:WebAuthn:RelyingPartyId</c> 不是空白即算配了；配了而来源等写错时由框架在启动时报错
    /// </remarks>
    public bool WebAuthn { get; init; }

    /// <summary>
    /// 从配置与绑定判定要装配哪些分布式 Provider
    /// </summary>
    /// <param name="configuration">宿主配置（调用方改完配置之后）</param>
    /// <returns>各 Provider 装不装</returns>
    public static HostProviders FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        // 与 AddXiHan 解析绑定用同一个解析器：配置节与 Service Binding 目录都算
        var bindings = BindingResolver.Resolve(configuration);
        var queue = bindings.TryGetValue(RabbitMQMessagingFeature.ConnectionBinding, out var bound) && !string.IsNullOrWhiteSpace(bound.Value) ? bound : null;
        // queue 绑定按类型分：cache:distributed 是 Redis Streams，其余是 RabbitMQ；显式的配置节各认各的
        var redisQueue = queue is not null && string.Equals(queue.Type, RedisQueueBindingType, StringComparison.Ordinal);
        var redisMessaging = redisQueue || !string.IsNullOrWhiteSpace(configuration[$"{RedisMessagingOptions.ConfigurationSection}:Configuration"]);
        var rabbitMQ = (queue is not null && !redisQueue) || !string.IsNullOrWhiteSpace(configuration[$"{RabbitMQMessagingOptions.ConfigurationSection}:Configuration"]);
        // 消息代理只能有一个，两个都配了不替部署方挑
        if (redisMessaging && rabbitMQ)
        {
            throw new ArgumentException($"Only one message broker can be configured, but both RabbitMQ and Redis Streams are: a 'queue' binding of type '{RedisQueueBindingType}' or {RedisMessagingOptions.ConfigurationSection}:Configuration selects Redis, any other 'queue' binding or {RabbitMQMessagingOptions.ConfigurationSection}:Configuration selects RabbitMQ.");
        }

        return new HostProviders
        {
            Redis = Configured(configuration, RedisCachingOptions.ConfigurationSection, bindings, RedisCachingFeature.ConnectionBinding),
            RabbitMQ = rabbitMQ,
            RedisMessaging = redisMessaging,
            WebAuthn = !string.IsNullOrWhiteSpace(configuration[$"{WebAuthnOptions.ConfigurationSection}:RelyingPartyId"]),
        };
    }

    /// <summary>
    /// 选中 Redis Streams 的 <c>queue</c> 绑定类型
    /// </summary>
    /// <remarks>
    /// 与框架 <see cref="RedisMessagingFeature"/> 清单里登记的绑定类型一致；RabbitMQ 的是 <c>queue</c>
    /// </remarks>
    public const string RedisQueueBindingType = "cache:distributed";

    /// <summary>
    /// 判断某个 Provider 的连接是否配了
    /// </summary>
    /// <remarks>
    /// 显式配置节的 <c>Configuration</c> 或同名绑定的值，任一不是空白即算配了
    /// </remarks>
    /// <param name="configuration">宿主配置</param>
    /// <param name="section">Provider 的配置节</param>
    /// <param name="bindings">平台给的绑定，按绑定名索引</param>
    /// <param name="binding">绑定名</param>
    /// <returns>配了为真</returns>
    private static bool Configured(IConfiguration configuration, string section, IReadOnlyDictionary<string, BindingValue> bindings, string binding)
        => !string.IsNullOrWhiteSpace(configuration[$"{section}:Configuration"])
           || (bindings.TryGetValue(binding, out var value) && !string.IsNullOrWhiteSpace(value.Value));
}
