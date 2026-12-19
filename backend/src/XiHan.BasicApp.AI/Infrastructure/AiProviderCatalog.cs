// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.AI.Domain.Entities;
using XiHan.BasicApp.AI.Domain.Services;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.BasicApp.Runtime.Security;
using XiHan.Framework.AI.Abstractions.Providers;
using XiHan.Framework.Caching.Abstractions.Caches;
using XiHan.Framework.Caching.Abstractions.Stores;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using FrameworkAIErrors = XiHan.Framework.AI.Abstractions.AIErrors;
using FrameworkAIMessages = XiHan.Framework.AI.Abstractions.AIMessages;

namespace XiHan.BasicApp.AI.Infrastructure;

/// <summary>
/// 落库的 Provider 目录
/// </summary>
/// <remarks>
/// 取代框架按配置建的目录（方案 A1，提供商落库）：启用中的提供商按编码映射成框架的 Provider 配置，聊天、嵌入与知识库都经它解析客户端
/// 框架的目录接口是同步的，所以持一份内存快照：宿主启动时装载，提供商写入的调用提交之后重载（<c>AiProviderCatalogMiddleware</c>）；
/// 配了 Redis 时写入方另写一个戳键，别的实例经共享缓存的变更通知重载，没配是单实例。重载只丢掉配置变了或没了的提供商缓存的客户端
/// 解不开 API 密钥的提供商记 Warning 后不进快照，按未配置处理（fail-closed，不当明文用）
/// </remarks>
public sealed partial class AiProviderCatalog : IAIProviderCatalog, IDisposable
{
    /// <summary>
    /// 跨实例重载用的戳键
    /// </summary>
    public static readonly CacheKey StampKey = new("ai:providers:stamp");

    private readonly IServiceScopeFactory _scopes;
    private readonly ISecretProtector _secrets;
    private readonly ILogger<AiProviderCatalog> _logger;
    private readonly Dictionary<string, IChatClientFactory> _chatFactories = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IEmbeddingGeneratorFactory> _embeddingFactories = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();
    private readonly Dictionary<string, IChatClient> _chatClients = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IEmbeddingGenerator<string, Embedding<float>>> _generators = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _reloading = new(1, 1);
    private readonly IDisposable? _changes;
    private Snapshot _snapshot = Snapshot.Empty;

    /// <summary>
    /// 创建
    /// </summary>
    /// <param name="scopes">作用域工厂</param>
    /// <param name="secrets">密钥保护</param>
    /// <param name="cache">共享缓存（有变更通知时订阅戳键）</param>
    /// <param name="chatFactories">聊天客户端工厂</param>
    /// <param name="embeddingFactories">嵌入生成器工厂</param>
    /// <param name="logger">日志</param>
    public AiProviderCatalog(IServiceScopeFactory scopes, ISecretProtector secrets, ISharedCache cache, IEnumerable<IChatClientFactory> chatFactories, IEnumerable<IEmbeddingGeneratorFactory> embeddingFactories, ILogger<AiProviderCatalog> logger)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(chatFactories);
        ArgumentNullException.ThrowIfNull(embeddingFactories);
        _scopes = scopes ?? throw new ArgumentNullException(nameof(scopes));
        _secrets = secrets ?? throw new ArgumentNullException(nameof(secrets));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        // 工厂按协议种类索引，同一种类后登记的覆盖先登记的
        foreach (var factory in chatFactories)
        {
            _chatFactories[factory.Kind.ToLowerInvariant()] = factory;
        }

        foreach (var factory in embeddingFactories)
        {
            _embeddingFactories[factory.Kind.ToLowerInvariant()] = factory;
        }

        // 共享缓存支持变更通知才订阅：别的实例改了提供商，这里跟着重载
        _changes = cache.Store is ICacheChangeFeed feed ? feed.Subscribe(OnChanged) : null;
    }

    /// <inheritdoc />
    public IReadOnlyCollection<string> Providers => [.. Volatile.Read(ref _snapshot).Options.Keys];

    /// <inheritdoc />
    /// <remarks>
    /// 启用中且标为缺省的那一个；没有为 <see langword="null"/>（不在只有一个时自动取它）
    /// </remarks>
    public string? DefaultProvider => Volatile.Read(ref _snapshot).Default;

    /// <inheritdoc />
    /// <remarks>
    /// 只有一个缺省：与 <see cref="DefaultProvider"/> 是同一个提供商
    /// </remarks>
    public string? DefaultEmbeddingProvider => DefaultProvider;

    /// <summary>
    /// 提供商的聊天参数（最大输出与温度）
    /// </summary>
    /// <remarks>
    /// 框架的 Provider 配置没有缺省聊天参数，由 BasicApp 随每次聊天调用带上（方案 D2）
    /// </remarks>
    /// <param name="name">提供商的编码；为空即缺省提供商</param>
    /// <returns>聊天选项；提供商没配这两项或不在目录里为 <see langword="null"/></returns>
    public ChatOptions? ChatOptionsOf(string? name)
    {
        var snapshot = Volatile.Read(ref _snapshot);
        var resolved = name ?? snapshot.Default;
        return resolved is not null && snapshot.Tuning.TryGetValue(resolved, out var tuning)
            ? new ChatOptions { MaxOutputTokens = tuning.MaxOutputTokens, Temperature = tuning.Temperature }
            : null;
    }

    /// <inheritdoc />
    public Maybe<AIProviderOptions> Find(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return Volatile.Read(ref _snapshot).Options.TryGetValue(name, out var options) ? Maybe.Some(options) : Maybe.None<AIProviderOptions>();
    }

    /// <inheritdoc />
    public Result<IChatClient> ResolveChatClient(string? name = null)
    {
        // 快照也在锁内读：重载换上新快照之后才进锁丢旧客户端，锁外读到的旧配置会在丢完之后又建一个缓存起来
        lock (_lock)
        {
            var snapshot = Volatile.Read(ref _snapshot);
            var resolved = name ?? snapshot.Default;
            if (resolved is null)
            {
                return Error.NotFound(FrameworkAIErrors.ProviderNotFound, FrameworkAIMessages.DefaultProviderMissing);
            }

            if (!snapshot.Options.TryGetValue(resolved, out var options))
            {
                return NotFound(resolved);
            }

            if (_chatClients.TryGetValue(resolved, out var cached))
            {
                return Result.Success(cached);
            }

            if (!_chatFactories.TryGetValue(options.Kind, out var factory))
            {
                return KindUnknown(options);
            }

            // 创建在锁内：同名并发解析只建一个实例
            var created = factory.Create(options);
            if (created.TryGetValue(out var client))
            {
                _chatClients[resolved] = client;
            }

            return created;
        }
    }

    /// <inheritdoc />
    public Result<IEmbeddingGenerator<string, Embedding<float>>> ResolveEmbeddingGenerator(string? name = null)
    {
        // 读快照、取缓存与创建都在锁内：同名并发解析只建一个实例，也不会拿重载前的旧配置去建
        lock (_lock)
        {
            var snapshot = Volatile.Read(ref _snapshot);
            var resolved = name ?? snapshot.Default;
            // 没指名又没有缺省提供商
            if (resolved is null)
            {
                return Error.NotFound(FrameworkAIErrors.ProviderNotFound, FrameworkAIMessages.DefaultEmbeddingProviderMissing);
            }

            if (!snapshot.Options.TryGetValue(resolved, out var options))
            {
                return NotFound(resolved);
            }

            if (_generators.TryGetValue(resolved, out var cached))
            {
                return Result.Success(cached);
            }

            if (!_embeddingFactories.TryGetValue(options.Kind, out var factory))
            {
                return KindUnknown(options);
            }

            var created = factory.Create(options);
            if (created.TryGetValue(out var generator))
            {
                _generators[resolved] = generator;
            }

            return created;
        }
    }

    /// <inheritdoc />
    public void Invalidate(IReadOnlyList<string> names)
    {
        ArgumentNullException.ThrowIfNull(names);
        List<IDisposable> disposables = [];
        lock (_lock)
        {
            // 锁内只摘下来，释放放到锁外做
            foreach (var name in names)
            {
                if (_chatClients.Remove(name, out var client) && client is IDisposable disposableClient)
                {
                    disposables.Add(disposableClient);
                }

                if (_generators.Remove(name, out var generator) && generator is IDisposable disposableGenerator)
                {
                    disposables.Add(disposableGenerator);
                }
            }
        }

        Release(disposables);
    }

    /// <inheritdoc />
    public void InvalidateAll()
    {
        List<IDisposable> disposables = [];
        lock (_lock)
        {
            disposables.AddRange(_chatClients.Values.OfType<IDisposable>());
            disposables.AddRange(_generators.Values.OfType<IDisposable>());
            _chatClients.Clear();
            _generators.Clear();
        }

        Release(disposables);
    }

    /// <summary>
    /// 释放丢掉的客户端
    /// </summary>
    /// <remarks>
    /// 放在锁外：释放可能阻塞或抛出，不拖住别的解析
    /// </remarks>
    /// <param name="disposables">已从缓存里摘下的客户端</param>
    private static void Release(List<IDisposable> disposables)
    {
        foreach (var disposable in disposables)
        {
            disposable.Dispose();
        }
    }

    /// <summary>
    /// 从库里重载快照
    /// </summary>
    /// <remarks>
    /// 只读启用中的提供商；配置变了或没了的提供商丢掉缓存的客户端，下次解析按新配置建
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task ReloadAsync(CancellationToken cancellationToken)
    {
        // 重载逐个来：并发的两次重载不会让先读到的旧数据盖住新的
        await _reloading.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var rows = await StoreScope.ReadAsync(
                _scopes,
                static (services, ct) => services.GetRequiredService<IRepository<SysAiProvider, Guid>>().ListAsync(EntityQuery.All<SysAiProvider>().Where(new Specification<SysAiProvider>(p => p.Status == AiStatus.Active)), ct).AsTask(),
                cancellationToken).ConfigureAwait(false);
            var options = new Dictionary<string, AIProviderOptions>(StringComparer.Ordinal);
            var tunings = new Dictionary<string, ChatTuning>(StringComparer.Ordinal);
            string? fallback = null;
            foreach (var row in rows)
            {
                var built = AiProviderService.OptionsOf(row, _secrets);
                // 密钥解不开的提供商不进快照，当作没配置，不影响别的提供商
                if (!built.TryGetValue(out var item))
                {
                    LogSecretUnreadable(_logger, row.Code);
                    continue;
                }

                options[row.Code] = item;
                if (row.MaxOutputTokens is not null || row.Temperature is not null)
                {
                    tunings[row.Code] = new ChatTuning(row.MaxOutputTokens, row.Temperature);
                }

                if (row.IsDefault)
                {
                    fallback = row.Code;
                }
            }

            // 先整份换上新快照，再丢配置变了或没了的客户端：反过来的话，中间来的解析会按旧配置再建一个
            var previous = Interlocked.Exchange(ref _snapshot, new Snapshot(options, tunings, fallback));
            Invalidate([.. previous.Options.Where(p => !options.TryGetValue(p.Key, out var now) || !Same(p.Value, now)).Select(static p => p.Key)]);
        }
        finally
        {
            _reloading.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _changes?.Dispose();
        InvalidateAll();
        _reloading.Dispose();
    }

    /// <summary>
    /// 共享缓存的变更：戳键变了即别的实例写过提供商
    /// </summary>
    /// <param name="change">变更的键或前缀</param>
    private void OnChanged(CacheChange change)
    {
        if (!change.Keys.Any(static key => string.Equals(key.Value, StampKey.Value, StringComparison.Ordinal))
            && !(change.Prefix is { } prefix && StampKey.Value.StartsWith(prefix, StringComparison.Ordinal)))
        {
            return;
        }

        // 通知在写缓存的线程上同步回调：重载放到线程池，失败只记日志、等下一次写入或重启
        _ = Task.Run(async () =>
        {
            try
            {
                await ReloadAsync(CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogReloadFailed(_logger, exception);
            }
        });
    }

    /// <summary>
    /// 两份配置建出的客户端是否一样
    /// </summary>
    /// <param name="left">一份配置</param>
    /// <param name="right">另一份配置</param>
    /// <returns>全部一样为真，缓存的客户端可以接着用</returns>
    private static bool Same(AIProviderOptions left, AIProviderOptions right)
        => string.Equals(left.Kind, right.Kind, StringComparison.Ordinal)
           && Equals(left.Endpoint, right.Endpoint)
           && string.Equals(left.ApiKey, right.ApiKey, StringComparison.Ordinal)
           && string.Equals(left.ChatModel, right.ChatModel, StringComparison.Ordinal)
           && string.Equals(left.EmbeddingModel, right.EmbeddingModel, StringComparison.Ordinal)
           && left.EmbeddingDimensions == right.EmbeddingDimensions
           && left.Timeout == right.Timeout;

    /// <summary>
    /// 提供商未配置或未启用
    /// </summary>
    /// <param name="name">提供商的编码</param>
    /// <returns><c>AI_NOTFOUND_001</c></returns>
    private static Error NotFound(string name)
        => Error.NotFound(FrameworkAIErrors.ProviderNotFound, FrameworkAIMessages.ProviderNotFound, MessageArguments.Of(("name", name)));

    /// <summary>
    /// 种类没有工厂
    /// </summary>
    /// <param name="options">提供商的配置</param>
    /// <returns><c>AI_NOTFOUND_001</c>，参数里是编码与种类</returns>
    private static Error KindUnknown(AIProviderOptions options)
        => Error.NotFound(FrameworkAIErrors.ProviderNotFound, FrameworkAIMessages.ProviderKindUnknown, MessageArguments.Of(("name", options.Name), ("kind", options.Kind)));

    /// <summary>
    /// 记下密钥解不开的提供商
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">提供商的编码</param>
    [LoggerMessage(EventId = 1, Level = LogLevel.Warning, Message = "The API key of AI provider {Code} cannot be decrypted; the provider is treated as not configured.")]
    private static partial void LogSecretUnreadable(ILogger logger, string code);

    /// <summary>
    /// 记下别的实例改动之后重载失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">重载时的异常</param>
    [LoggerMessage(EventId = 2, Level = LogLevel.Warning, Message = "Reloading the AI providers after a change on another instance failed.")]
    private static partial void LogReloadFailed(ILogger logger, Exception exception);

    /// <summary>
    /// 一份快照：编码 → 配置与聊天参数，与缺省提供商
    /// </summary>
    /// <param name="Options">编码到框架的 Provider 配置</param>
    /// <param name="Tuning">编码到聊天参数，没配参数的不在里面</param>
    /// <param name="Default">缺省提供商的编码，没有为空</param>
    private sealed record Snapshot(IReadOnlyDictionary<string, AIProviderOptions> Options, IReadOnlyDictionary<string, ChatTuning> Tuning, string? Default)
    {
        /// <summary>
        /// 空快照：宿主装载之前用它
        /// </summary>
        public static Snapshot Empty { get; } = new(new Dictionary<string, AIProviderOptions>(StringComparer.Ordinal), new Dictionary<string, ChatTuning>(StringComparer.Ordinal), null);
    }

    /// <summary>
    /// 提供商配的聊天参数
    /// </summary>
    /// <param name="MaxOutputTokens">最大输出令牌数，没配为空</param>
    /// <param name="Temperature">采样温度，没配为空</param>
    private sealed record ChatTuning(int? MaxOutputTokens, float? Temperature);
}
