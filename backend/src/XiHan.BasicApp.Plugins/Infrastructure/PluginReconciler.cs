// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using XiHan.BasicApp.Contracts.Pages;
using XiHan.BasicApp.Plugins.Domain.Entities;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.BasicApp.Runtime.Persistence;
using XiHan.Framework.Domain.Specifications;
using XiHan.Framework.Kernel.Operations;
using XiHan.Framework.Kernel.Plugins;
using XiHan.Framework.Localization.Abstractions.Messages;
using XiHan.Framework.Persistence.Abstractions.Queries;
using XiHan.Framework.Persistence.Abstractions.Repositories;
using XiHan.Framework.Primitives;
using XiHan.Framework.Primitives.Manifests;

namespace XiHan.BasicApp.Plugins.Infrastructure;

/// <summary>
/// 把本节点加载的插件对齐到库里启用的插件（单例）
/// </summary>
/// <remarks>
/// 方案 5.4：启动时与管理操作提交后各对齐一次。加载前按版本的签名结论与当时的受信任发布者再判一次信任（<see cref="PluginTrust.Recheck"/>），不过即记为失败、不起插件。已安装插件的页面变了先把菜单对齐过去（<see cref="PluginPages"/>）；再卸掉不再启用的，逐个加载启用的：版本或授予变了先卸后载；加载成功即把运行期贡献放进 <see cref="PluginRuntimeCatalog"/>
/// 加载失败只让这个插件失败：错误码记进 <c>sys_plugin.last_error_code</c>，节点的健康项降级；换版本失败时重载旧版本，旧版本也起不来就留着失败
/// 宿主加载成功后再核对插件的消息目录（随握手进本地化器）：接口文档的分组名与说明、每个资源标签的显示名要有 en-US，缺了即卸掉、记为失败
/// 插件宿主按隔离级别取键控服务 <see cref="IPluginHost"/>，没装的隔离级别 <c>PLUGINS_UNAVAILABLE_101</c>
/// 一次对齐有总时限（<see cref="PluginsOptions.ReconcileTimeoutSeconds"/>），超时的插件记为失败，下一次对齐再试；对齐之间串行
/// 定时对齐（<see cref="WatchAsync"/>）只在库里要加载的样子变了时才对齐，补上漏掉的广播；加载失败或超时没轮到的插件不在定时里重试，等管理员再启用或下一次变更
/// </remarks>
/// <param name="scopes">作用域工厂</param>
/// <param name="services">根容器（取键控的插件宿主）</param>
/// <param name="cache">本机解包目录</param>
/// <param name="catalog">已加载插件的运行期贡献</param>
/// <param name="pages">已安装插件的页面</param>
/// <param name="trust">信任判定</param>
/// <param name="options">插件模块选项</param>
/// <param name="logger">日志</param>
public sealed partial class PluginReconciler(IServiceScopeFactory scopes, IServiceProvider services, PluginCache cache, PluginRuntimeCatalog catalog, PluginPages pages, PluginTrust trust, PluginsOptions options, ILogger<PluginReconciler> logger) : IDisposable
{
    /// <summary>
    /// 插件消息目录必有的源语言
    /// </summary>
    private const string SourceLocale = "en-US";

    /// <summary>
    /// 竞争订阅在协议里的写法
    /// </summary>
    private const string CompetingMode = "competing";

    // 上一次菜单对齐失败了：页面没变，下一次也要再对齐一遍
    private bool _menusStale;
    // 上一次按库里的哪一份对齐的（指纹），定时对齐拿它判断库里变没变
    private string? _aligned;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private ImmutableDictionary<string, PluginRelease> _loaded = ImmutableDictionary.Create<string, PluginRelease>(StringComparer.Ordinal);
    private ImmutableDictionary<Guid, PluginFailure> _failures = ImmutableDictionary<Guid, PluginFailure>.Empty;

    /// <summary>
    /// 本节点当前加载的版本，按清单 ID
    /// </summary>
    public IReadOnlyDictionary<string, PluginRelease> Loaded => Volatile.Read(ref _loaded);

    /// <summary>
    /// 本节点上加载失败的插件，按插件 ID
    /// </summary>
    public IReadOnlyDictionary<Guid, PluginFailure> Failures => Volatile.Read(ref _failures);

    /// <summary>
    /// 插件宿主报告的状态
    /// </summary>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="isolation">隔离级别</param>
    /// <returns>状态；没装这个隔离级别的宿主或宿主里没有它为空</returns>
    public PluginStatus? HostStatusOf(string manifestId, PluginIsolation isolation)
        => services.GetKeyedService<IPluginHost>(isolation)?.Plugins.FirstOrDefault(p => string.Equals(p.Manifest.Id, manifestId, StringComparison.Ordinal));

    /// <summary>
    /// 对齐一次
    /// </summary>
    /// <remarks>
    /// 超过总时限即停下，没轮到的插件留到下一次；外部取消照常抛出
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task ReconcileAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(options.ReconcileTimeoutSeconds));
        try
        {
            // 对齐之间串行，等前一次的时间也算在总时限里
            await _gate.WaitAsync(timeout.Token).ConfigureAwait(false);
            try
            {
                await AlignAsync(timeout.Token).ConfigureAwait(false);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            // 到的是自己的时限，不是外部取消：记日志停下，没轮到的插件留到下一次
            LogTimedOut(logger, options.ReconcileTimeoutSeconds);
        }
    }

    /// <summary>
    /// 库里要加载的样子变了才对齐一次
    /// </summary>
    /// <remarks>
    /// 与上一次对齐完成时读到的比：启用与否、当前版本与批准的授予
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        // 读一次主库，与上一次对齐时读到的一样就什么都不做
        var snapshot = await StoreScope.ReadPrimaryAsync(scopes, SnapshotAsync, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(snapshot.Fingerprint, Volatile.Read(ref _aligned), StringComparison.Ordinal))
        {
            await ReconcileAsync(cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 每隔 <see cref="PluginsOptions.ReconcileIntervalSeconds"/> 定时对齐一次，直到停止
    /// </summary>
    /// <remarks>
    /// 一轮出了意外只记日志，下一轮照常；容器已经释放（宿主没停就被释放）时结束
    /// </remarks>
    /// <param name="stopping">停止信号</param>
    /// <returns>停止后结束的任务</returns>
    public async Task WatchAsync(CancellationToken stopping)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(options.ReconcileIntervalSeconds));
        try
        {
            while (await timer.WaitForNextTickAsync(stopping).ConfigureAwait(false))
            {
                try
                {
                    await RefreshAsync(stopping).ConfigureAwait(false);
                }
#pragma warning disable CA1031 // 定时对齐不能因为一轮的意外停下：记下原因，下一轮再来
                catch (Exception exception) when (exception is not OperationCanceledException and not ObjectDisposedException)
#pragma warning restore CA1031
                {
                    LogRefreshFailed(logger, exception);
                }
            }
        }
        catch (OperationCanceledException) when (stopping.IsCancellationRequested)
        {
            // 停止
        }
        catch (ObjectDisposedException)
        {
            // 容器已经释放
        }
    }

    /// <inheritdoc />
    public void Dispose() => _gate.Dispose();

    /// <summary>
    /// 按库里此刻的样子对齐一遍
    /// </summary>
    /// <remarks>
    /// 先菜单，再卸掉不再启用的，最后逐个加载启用的；一个插件失败不影响别的
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task AlignAsync(CancellationToken cancellationToken)
    {
        var snapshot = await StoreScope.ReadPrimaryAsync(scopes, SnapshotAsync, cancellationToken).ConfigureAwait(false);
        // 先记下按哪一份对齐：这一份里没对齐成的（失败、超时）不由定时对齐重试
        Volatile.Write(ref _aligned, snapshot.Fingerprint);
        // 菜单按已安装的插件对齐，与本节点加载得成不成功无关
        await AlignMenusAsync(snapshot.Pages, cancellationToken).ConfigureAwait(false);
        // 加载着的里面不再启用的（停用或卸载了）先卸掉
        var desired = snapshot.Releases.ToDictionary(static r => r.ManifestId, StringComparer.Ordinal);
        foreach (var loaded in Loaded.Values.Where(l => !desired.ContainsKey(l.ManifestId)).ToList())
        {
            await UnloadAsync(loaded, cancellationToken).ConfigureAwait(false);
        }

        // 不再启用的插件（含从没加载成功的）不算失败
        var enabled = desired.Values.Select(static r => r.PluginId).ToHashSet();
        ImmutableInterlocked.Update(ref _failures, static (failures, keep) => failures.RemoveRange(failures.Keys.Where(id => !keep.Contains(id))), enabled);

        // 逐个加载启用的：版本与授予都没变的不动，变了的先卸掉旧的再加载
        foreach (var release in desired.Values.OrderBy(static r => r.Name, StringComparer.Ordinal))
        {
            var previous = Loaded.GetValueOrDefault(release.ManifestId);
            if (previous is not null && previous.SameAs(release))
            {
                continue;
            }

            if (previous is not null)
            {
                await UnloadAsync(previous, cancellationToken).ConfigureAwait(false);
            }

            var loaded = await LoadAsync(release, cancellationToken).ConfigureAwait(false);
            // 结论写回库给列表与详情看；成功了就清掉本节点上记的失败
            await RecordAsync(release, loaded.IsFailure ? loaded.Error : null, cancellationToken).ConfigureAwait(false);
            if (loaded.IsSuccess)
            {
                Forget(release.PluginId);
            }
            else if (previous is not null && previous.VersionId != release.VersionId)
            {
                // 换版本失败：退回旧版本，新版本的失败留着给管理员看，直到它加载成功
                var restored = await LoadAsync(previous, cancellationToken).ConfigureAwait(false);
                if (restored.IsFailure)
                {
                    LogRestoreFailed(logger, previous.ManifestId, previous.Version, restored.Error!.Code);
                    // 旧版本的失败盖掉了新版本的，换回来：要处理的是换版本为什么不成
                    Remember(release, loaded.Error!);
                }
            }
        }
    }

    /// <summary>
    /// 库里的插件：启用的应当加载成什么样，已安装的有哪些页面
    /// </summary>
    /// <param name="provider">这次读取的服务</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>启用的插件、已安装插件的页面与比较用的指纹</returns>
    private static async Task<PluginSnapshot> SnapshotAsync(IServiceProvider provider, CancellationToken cancellationToken)
    {
        var plugins = await provider.GetRequiredService<IRepository<SysPlugin, Guid>>().ListAsync(EntityQuery.All<SysPlugin>(), cancellationToken).ConfigureAwait(false);
        // 一个插件都没装
        if (plugins.Count == 0)
        {
            return new PluginSnapshot([], [], string.Empty);
        }

        var versions = (await provider.GetRequiredService<IRepository<SysPluginVersion, Guid>>().FindManyAsync([.. plugins.Select(static p => p.CurrentVersionId)], cancellationToken).ConfigureAwait(false)).ToDictionary(static v => v.Id);
        // 页面按全部已安装的列，停用的也在：菜单节点与运营的展示调整要留着
        var pages = plugins
            .OrderBy(static p => p.Name, StringComparer.Ordinal)
            .Select(p => new PageCatalogSection(p.Name, PluginPages.PagesOf(versions[p.CurrentVersionId].DescriptorJson)))
            .Where(static s => s.Pages.Count > 0)
            .ToList();
        var enabled = plugins.Where(static p => p.IsEnabled).ToList();
        // 指纹的前半段：每个插件的当前版本与启用与否
        var installed = string.Join('\n', plugins.OrderBy(static p => p.Id).Select(static p => $"{p.Id:N}|{p.CurrentVersionId:N}|{p.IsEnabled}"));
        // 全停用了，没有要加载的，授予也不用读
        if (enabled.Count == 0)
        {
            return new PluginSnapshot([], pages, installed);
        }

        var ids = enabled.Select(static p => p.Id).ToList();
        var grants = (await provider.GetRequiredService<IRepository<SysPluginGrant, Guid>>().ListAsync(EntityQuery.All<SysPluginGrant>().Where(new Specification<SysPluginGrant>(g => ids.Contains(g.PluginId))), cancellationToken).ConfigureAwait(false))
            .ToLookup(static g => g.PluginId, static g => g.GrantValue);
        // 启用的插件拼成要加载的样子：当前版本的包与清单，加上批准的授予
        var releases = enabled.Select(p =>
        {
            var version = versions[p.CurrentVersionId];
            return new PluginRelease(p.Id, p.ManifestId, p.Name, p.Isolation, version.Id, version.Version, version.FileId, version.Sha256, new PluginSigner(version.SignatureStatus, version.SignerKey), version.DescriptorJson, [.. grants[p.Id].Order(StringComparer.Ordinal)], p.LastErrorCode);
        }).ToList();
        // 指纹的后半段：启用的插件批准了哪些授予，只改授予也要重新加载
        var granted = string.Join('\n', releases.OrderBy(static r => r.PluginId).Select(static r => $"{r.PluginId:N}|{string.Join(',', r.Grants)}"));
        return new PluginSnapshot(releases, pages, installed + "\n" + granted);
    }

    /// <summary>
    /// 已安装插件的页面变了：换上新的一份，再把菜单对齐过去
    /// </summary>
    /// <remarks>
    /// 对齐失败（如菜单表一时写不进）记日志，下一次对齐再试
    /// </remarks>
    /// <param name="installed">已安装插件的页面片段</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task AlignMenusAsync(IReadOnlyList<PageCatalogSection> installed, CancellationToken cancellationToken)
    {
        // 页面没变，上一次也没失败，菜单就是对的
        if (!pages.Replace(installed) && !_menusStale)
        {
            return;
        }

        // 菜单在独立的工作单元里写；失败只记下来等下一次，插件照常加载
        var aligned = await StoreScope.WriteAsync(scopes, static (provider, ct) => provider.GetRequiredService<IPageMenuAligner>().AlignAsync(ct), cancellationToken).ConfigureAwait(false);
        _menusStale = aligned.IsFailure;
        if (aligned.IsFailure)
        {
            LogMenusFailed(logger, aligned.Error!.Code);
        }
    }

    /// <summary>
    /// 一次读库的结果
    /// </summary>
    /// <param name="Releases">启用的插件应当加载的样子</param>
    /// <param name="Pages">已安装插件的页面</param>
    /// <param name="Fingerprint">比较用的指纹：每个插件的当前版本与启用与否、启用的插件批准的授予</param>
    private sealed record PluginSnapshot(IReadOnlyList<PluginRelease> Releases, IReadOnlyList<PageCatalogSection> Pages, string Fingerprint);

    /// <summary>
    /// 加载一个版本
    /// </summary>
    /// <remarks>
    /// 宿主里留着同一清单 ID 的残留（上次加载半途取消、握手失败后宿主还在重试）先卸掉；加载失败时宿主若把它留作失败也卸掉，免得宿主自己反复重试
    /// </remarks>
    /// <param name="release">要加载的版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>加载失败的原因；返回之前已经记进本节点的失败</returns>
    private async Task<Result> LoadAsync(PluginRelease release, CancellationToken cancellationToken)
    {
        var descriptor = release.ReadDescriptor();
        // 上传之后受信任的发布者可能改过，按此刻的配置再判一次
        var trusted = trust.Recheck(descriptor.Publisher, release.Signer);
        if (trusted.IsFailure)
        {
            return Fail(release, trusted.Error!);
        }

        // 放行没有签名的包时复核也会过：脚本页面与审批单据组件仍要求此刻受信任
        if (PluginInspector.HasScripts(descriptor) && !trust.IsTrusted(descriptor.Publisher, release.Signer))
        {
            return Fail(release, Error.Denied(PluginsErrors.ScriptUntrusted, PluginsMessages.ScriptUntrusted));
        }

        // 没装这个隔离级别的宿主就没有地方加载
        if (services.GetKeyedService<IPluginHost>(release.Isolation) is not { } host)
        {
            return Fail(release, Error.Unavailable(PluginsErrors.IsolationUnavailable, PluginsMessages.IsolationUnavailable, MessageArguments.Of(("isolation", PluginsOptions.NameOf(release.Isolation)))));
        }

        // 包解到本机目录，并读出运行期要的文件
        var directory = await cache.EnsureAsync(release, cancellationToken).ConfigureAwait(false);
        if (!directory.TryGetValue(out var path))
        {
            return Fail(release, directory.Error!);
        }

        var frontend = await ReadFrontendAsync(release, path, cancellationToken).ConfigureAwait(false);
        if (!frontend.TryGetValue(out var files))
        {
            return Fail(release, frontend.Error!);
        }

        // 清掉宿主里同一清单 ID 的残留，再启动插件、完成握手
        await RemoveFromHostAsync(host, release.ManifestId, cancellationToken).ConfigureAwait(false);
        var loaded = await host.LoadAsync(new PluginSource(path, release.HostGrant), cancellationToken).ConfigureAwait(false);
        if (!loaded.TryGetValue(out var status))
        {
            await RemoveFromHostAsync(host, release.ManifestId, cancellationToken).ConfigureAwait(false);
            return Fail(release, loaded.Error!);
        }

        // 下面几项要握手之后才看得到，哪一项不过都卸掉并记为失败。先看接口文档与小组件的文案齐不齐
        var localizer = services.GetRequiredService<IMessageLocalizer>();
        if (MissingKey(release, localizer) is { } missing)
        {
            await RemoveFromHostAsync(host, release.ManifestId, cancellationToken).ConfigureAwait(false);
            return Fail(release, Error.Validation(PluginsErrors.CatalogIncomplete, PluginsMessages.CatalogIncomplete, MessageArguments.Of(("name", release.Name), ("key", missing))));
        }

        // 公开事件要平台批准：握手里订阅了没批准的主题，或者不是竞争方式（每条事件只交给一个实例的插件），卸掉
        if (UnapprovedSubscription(release, status) is { } subscription)
        {
            await RemoveFromHostAsync(host, release.ManifestId, cancellationToken).ConfigureAwait(false);
            return Fail(release, Error.Validation(PluginsErrors.SubscriptionNotApproved, PluginsMessages.SubscriptionNotApproved, MessageArguments.Of(("name", release.Name), ("topic", subscription.Topic), ("mode", subscription.Mode))));
        }

        // 审批业务的回调以调用方的凭据嵌套调用：对外发布了或要了权限码，调用方就能自己伪造结论，或者审批人缺码时详情取不到单据
        if (PublishedApprovalOperation(release) is { } published)
        {
            await RemoveFromHostAsync(host, release.ManifestId, cancellationToken).ConfigureAwait(false);
            return Fail(release, Error.Validation(PluginsErrors.ApprovalOperationPublished, PluginsMessages.ApprovalOperationPublished, MessageArguments.Of(("name", release.Name), ("operation", published))));
        }

        // 先放贡献、再记成已加载：看到已加载的一方查得到它的权限码与页面（卸载反过来，先撤贡献）
        catalog.Put(release.ToLoaded(files, key => localizer.Find(key, SourceLocale).TryGetValue(out var template) ? template : null, path));
        Volatile.Write(ref _loaded, _loaded.SetItem(release.ManifestId, release));
        LogLoaded(logger, release.ManifestId, release.Version, status.State);
        return Result.Success();
    }

    /// <summary>
    /// 读入运行期要的文件：声明式页面的视图描述、10 种区域的文案与打印数据源的定义
    /// </summary>
    /// <remarks>
    /// 安装时核对过文件在包里，这里读不出同样当包不可用
    /// </remarks>
    /// <param name="release">要加载的版本</param>
    /// <param name="directory">解包目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按包里的路径索引的文件原文；有一个读不出即 <c>PLUGINS_UNAVAILABLE_102</c></returns>
    private async Task<Result<IReadOnlyDictionary<string, string>>> ReadFrontendAsync(PluginRelease release, string directory, CancellationToken cancellationToken)
    {
        var files = new Dictionary<string, string>(StringComparer.Ordinal);
        var descriptor = release.ReadDescriptor();
        // 声明式页面的视图描述、扩展引用的文件、全部区域的文案，重复的路径只读一次
        var paths = descriptor.Pages.Where(static p => p.View.IsSchema).Select(static p => p.View.File).Concat(PluginExtensionPoints.FilesOf(descriptor)).Concat(PluginInspector.Locales.Select(PluginTexts.EntryOf)).Distinct(StringComparer.Ordinal);
        foreach (var file in paths)
        {
            try
            {
                files[file] = await File.ReadAllTextAsync(Path.Combine(directory, file), cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // 缺了内容的插件不加载，读不出的原因只写日志
                LogFrontendUnreadable(logger, exception, release.ManifestId, file);
                return Error.Unavailable(PluginsErrors.PackageUnavailable, PluginsMessages.PackageUnavailable, MessageArguments.Of(("name", release.Name), ("version", release.Version)));
            }
        }

        return files;
    }

    /// <summary>
    /// 插件的消息目录缺的第一个接口文档用键
    /// </summary>
    /// <remarks>
    /// 分组名与说明（组名即短名）、插件每个资源的标签显示名，都按 en-US 找；资源取宿主里归属这个插件的操作。键里的连字符换成下划线，与接口文档生成器的找法一致
    /// 工作台小组件的标题与说明也在这里找
    /// </remarks>
    /// <param name="release">加载好的版本</param>
    /// <param name="localizer">消息目录，插件的文案已随握手并进来</param>
    /// <returns>缺的键，都有为空</returns>
    private string? MissingKey(PluginRelease release, IMessageLocalizer localizer)
    {
        var group = release.Name.Replace('-', '_');
        var resources = services.GetRequiredService<OperationRegistry>().All()
            .Where(d => string.Equals(d.OwnerId, release.ManifestId, StringComparison.Ordinal))
            .Select(static d => d.Contract.Resource.Replace('-', '_'))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);
        var widgets = PluginExtensionPoints.WidgetsOf(release.ReadDescriptor());
        return new[] { $"openapi.groups.{group}.name", $"openapi.groups.{group}.description" }
            .Concat(resources.Select(static r => $"openapi.tags.{r}.name"))
            .Concat(widgets.Select(static w => w.TitleKey))
            .Concat(widgets.Select(static w => w.DescriptionKey).OfType<string>())
            .FirstOrDefault(key => !localizer.Find(key, SourceLocale).HasValue);
    }

    /// <summary>
    /// 握手里第一个没批准的订阅
    /// </summary>
    /// <remarks>
    /// 宿主为全部公开事件预先以竞争方式订阅（<see cref="PluginsFeature"/>）：批准了的主题照常投递，别的不让插件带着加载
    /// </remarks>
    /// <param name="release">要加载的版本，带批准的授予</param>
    /// <param name="status">握手之后宿主报告的状态</param>
    /// <returns>没批准的主题或不是竞争方式的订阅，没有为空</returns>
    private static PluginEventSubscription? UnapprovedSubscription(PluginRelease release, PluginStatus status)
    {
        var approved = release.ApprovedEvents;
        return status.Subscriptions.FirstOrDefault(s => !approved.Contains(s.Topic) || !string.Equals(s.Mode, CompetingMode, StringComparison.Ordinal));
    }

    /// <summary>
    /// 审批业务里第一个对外发布了或要了权限码的回调操作
    /// </summary>
    /// <remarks>
    /// 操作的发布与授权要求来自握手，安装时看不到，加载之后按登记表核对
    /// </remarks>
    /// <param name="release">加载好的版本</param>
    /// <returns>操作 ID，都合规为空</returns>
    private string? PublishedApprovalOperation(PluginRelease release)
    {
        var registry = services.GetRequiredService<OperationRegistry>();
        return PluginExtensionPoints.BusinessesOf(release.ReadDescriptor())
            .SelectMany(static b => b.Operations.All)
            // 没登记上的、发布到任何协议的、要权限码或策略的，都算不合规
            .FirstOrDefault(id => !registry.Find(id).TryGetValue(out var descriptor)
                || descriptor.Contract.Expose != Expose.None
                || descriptor.Contract.Permission is not null
                || descriptor.Contract.Policy is not null);
    }

    /// <summary>
    /// 卸载一个版本：先撤回运行期贡献，再让宿主停掉插件
    /// </summary>
    /// <param name="release">加载着的版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task UnloadAsync(PluginRelease release, CancellationToken cancellationToken)
    {
        // 与加载相反：先撤贡献，再从已加载里拿掉，最后才停插件
        catalog.Remove(release.ManifestId);
        Volatile.Write(ref _loaded, _loaded.Remove(release.ManifestId));
        if (services.GetKeyedService<IPluginHost>(release.Isolation) is { } host)
        {
            await RemoveFromHostAsync(host, release.ManifestId, cancellationToken).ConfigureAwait(false);
        }

        LogUnloaded(logger, release.ManifestId, release.Version);
    }

    /// <summary>
    /// 宿主里有这个清单 ID 就卸掉
    /// </summary>
    /// <param name="host">插件宿主</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task RemoveFromHostAsync(IPluginHost host, string manifestId, CancellationToken cancellationToken)
    {
        if (host.Plugins.Any(p => string.Equals(p.Manifest.Id, manifestId, StringComparison.Ordinal)))
        {
            // 卸载与查列表之间被别处卸掉了即 NOTFOUND，结果一样
            _ = await host.UnloadAsync(manifestId, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// 记下本节点上的失败
    /// </summary>
    /// <param name="release">加载失败的版本</param>
    /// <param name="error">失败原因</param>
    /// <returns>带着这个原因的失败结果，供调用处直接返回</returns>
    private Result Fail(PluginRelease release, Error error)
    {
        Remember(release, error);
        LogLoadFailed(logger, release.ManifestId, release.Version, error.Code);
        return error;
    }

    /// <summary>
    /// 把失败登记给健康项看，一个插件只留一条
    /// </summary>
    /// <param name="release">加载失败的版本</param>
    /// <param name="error">失败原因</param>
    private void Remember(PluginRelease release, Error error)
        => ImmutableInterlocked.Update(ref _failures, static (failures, failure) => failures.SetItem(failure.PluginId, failure), new PluginFailure(release.PluginId, release.ManifestId, release.Version, error));

    /// <summary>
    /// 清掉本节点上记的失败
    /// </summary>
    /// <param name="pluginId">插件 ID</param>
    private void Forget(Guid pluginId) => ImmutableInterlocked.Update(ref _failures, static (failures, id) => failures.Remove(id), pluginId);

    /// <summary>
    /// 把加载结论写回库：错误码变了才写
    /// </summary>
    /// <param name="release">刚加载过的版本，带着库里原来的错误码</param>
    /// <param name="error">失败原因，加载成功为空</param>
    /// <param name="cancellationToken">取消令牌</param>
    private async Task RecordAsync(PluginRelease release, Error? error, CancellationToken cancellationToken)
    {
        var code = error?.Code;
        // 与库里记的一样就不写，免得每次对齐都改一遍插件的行
        if (string.Equals(code, release.LastErrorCode, StringComparison.Ordinal))
        {
            return;
        }

        var written = await StoreScope.WriteAsync(scopes, async (provider, ct) =>
        {
            var plugins = provider.GetRequiredService<IRepository<SysPlugin, Guid>>();
            // 加载期间插件被卸载了，没有可写的行
            if (!(await plugins.FindAsync(release.PluginId, ct).ConfigureAwait(false)).TryGetValue(out var plugin))
            {
                return Result.Success();
            }

            plugin.LastErrorCode = code;
            return await plugins.UpdateAsync(plugin, ct).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
        // 写不回去只记日志，不影响已经加载的插件
        if (written.IsFailure)
        {
            LogRecordFailed(logger, release.ManifestId, written.Error!.Code);
        }
    }

    /// <summary>
    /// 记下插件加载上了
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="version">版本号</param>
    /// <param name="state">宿主报告的状态</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Plugin {ManifestId} {Version} loaded ({State}).")]
    private static partial void LogLoaded(ILogger logger, string manifestId, string version, LifecycleState state);

    /// <summary>
    /// 记下读不出的前端文件
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">读取时的异常</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="file">包里的路径</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "The front-end file '{File}' of plugin {ManifestId} could not be read from its package directory.")]
    private static partial void LogFrontendUnreadable(ILogger logger, Exception exception, string manifestId, string file);

    /// <summary>
    /// 记下插件卸下了
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="version">版本号</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "Plugin {ManifestId} {Version} unloaded.")]
    private static partial void LogUnloaded(ILogger logger, string manifestId, string version);

    /// <summary>
    /// 记下插件加载失败
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="version">版本号</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Plugin {ManifestId} {Version} failed to load: {Code}.")]
    private static partial void LogLoadFailed(ILogger logger, string manifestId, string version, string code);

    /// <summary>
    /// 记下换版本失败之后旧版本也没起来
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="version">旧版本号</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Plugin {ManifestId} could not be restored to version {Version} after a failed version change: {Code}.")]
    private static partial void LogRestoreFailed(ILogger logger, string manifestId, string version, string code);

    /// <summary>
    /// 记下加载结论没写回库
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="manifestId">清单 ID</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The load result of plugin {ManifestId} could not be recorded: {Code}.")]
    private static partial void LogRecordFailed(ILogger logger, string manifestId, string code);

    /// <summary>
    /// 记下菜单没对齐到插件的页面
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="code">错误码</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Menus could not be aligned to the installed plugin pages: {Code}; retried on the next reconciliation.")]
    private static partial void LogMenusFailed(ILogger logger, string code);

    /// <summary>
    /// 记下一轮定时对齐出了意外
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="exception">这一轮抛出的异常</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A scheduled plugin reconciliation failed; it runs again on the next round.")]
    private static partial void LogRefreshFailed(ILogger logger, Exception exception);

    /// <summary>
    /// 记下一次对齐超过了总时限
    /// </summary>
    /// <param name="logger">日志</param>
    /// <param name="seconds">总时限（秒）</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "Plugin reconciliation did not finish within {Seconds} s; the remaining plugins are retried on the next reconciliation.")]
    private static partial void LogTimedOut(ILogger logger, int seconds);
}
