// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using XiHan.BasicApp.Plugins.Domain.Packages;
using XiHan.Framework.Primitives.Manifests;

namespace XiHan.BasicApp.Plugins;

/// <summary>
/// 插件模块的配置（<c>BasicApp:Plugins</c>）
/// </summary>
/// <remarks>
/// 写错的值启动即失败，不悄悄退回缺省
/// </remarks>
public sealed class PluginsOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string Section = "BasicApp:Plugins";

    /// <summary>
    /// 允许安装的隔离级别
    /// </summary>
    /// <remarks>
    /// 配置写 <c>out-of-process</c> / <c>wasm</c>；缺省只有进程外，Wasm 仍是实验阶段，要显式打开
    /// </remarks>
    public IReadOnlySet<PluginIsolation> Isolations { get; init; } = new HashSet<PluginIsolation> { PluginIsolation.OutOfProcess };

    /// <summary>
    /// 插件包的大小上限（MB），缺省 100，与文件上传的缺省上限一致
    /// </summary>
    public int MaxPackageSizeMegabytes { get; init; } = 100;

    /// <summary>
    /// 插件包的大小上限（字节）
    /// </summary>
    public long MaxPackageBytes => MaxPackageSizeMegabytes * 1024L * 1024L;

    /// <summary>
    /// 本机解包的目录（绝对路径）
    /// </summary>
    /// <remarks>
    /// 配置写相对路径时相对内容根目录，缺省 <c>App_Data/plugins</c>；每个版本解到 <c>&lt;清单 ID&gt;/&lt;版本 ID&gt;/</c>，插件进程从这里启动
    /// </remarks>
    public string CacheDirectory { get; init; } = Path.GetFullPath("App_Data/plugins");

    /// <summary>
    /// 一次对齐的时限（秒），缺省 60
    /// </summary>
    /// <remarks>
    /// 启动时对齐完成之前节点不就绪，超时的插件记为加载失败，节点照常就绪
    /// </remarks>
    public int ReconcileTimeoutSeconds { get; init; } = 60;

    /// <summary>
    /// 定时对齐的间隔（秒），缺省 60
    /// </summary>
    /// <remarks>
    /// 管理操作提交后靠广播让各实例对齐，广播是尽力而为；每过这么久各实例再读一次库，库里要加载的样子变了才对齐，漏掉的变更由它补上
    /// </remarks>
    public int ReconcileIntervalSeconds { get; init; } = 60;

    /// <summary>
    /// 是否允许没有签名或签名不受信任的插件包
    /// </summary>
    /// <remarks>
    /// 不写时 Development 为 true、其余环境为 false。只管信任：签名与包内容对不上的包一律拒绝；关掉之后已装的这类版本不再加载
    /// </remarks>
    public bool AllowUnsigned { get; init; }

    /// <summary>
    /// 受信任的发布者
    /// </summary>
    /// <remarks>
    /// 配置写 <c>[{ "Name": "contoso", "PublicKey": "&lt;公钥&gt;" }]</c>：发布者名与旁挂清单的 <c>publisher</c> 一致，公钥是 P-256 公钥 SubjectPublicKeyInfo DER 的 Base64（<c>plugins keygen</c> 生成）；同一发布者可以写多把，换钥时新旧并存
    /// </remarks>
    public IReadOnlyList<TrustedPublisher> TrustedPublishers { get; init; } = [];

    /// <summary>
    /// 从配置读取
    /// </summary>
    /// <param name="configuration">配置</param>
    /// <param name="environment">宿主环境（没有时按当前目录解析相对路径）</param>
    /// <returns>选项</returns>
    /// <exception cref="ArgumentException">隔离级别不认得或为空，大小上限或时限不是正整数，开关不是布尔值，受信任的发布者缺名字或公钥读不出</exception>
    public static PluginsOptions FromConfiguration(IConfiguration configuration, IHostEnvironment? environment)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(Section);
        var defaults = new PluginsOptions();
        // 没写的键都取缺省；隔离级别写了就整组替换缺省的
        var isolations = section.GetSection(nameof(Isolations)).GetChildren().Select(static c => c.Value).ToList();
        var cache = section[nameof(CacheDirectory)];
        var allowUnsigned = section[nameof(AllowUnsigned)];
        return new PluginsOptions
        {
            Isolations = isolations.Count == 0 ? defaults.Isolations : isolations.Select(IsolationOf).ToHashSet(),
            MaxPackageSizeMegabytes = PositiveOf(section, nameof(MaxPackageSizeMegabytes), defaults.MaxPackageSizeMegabytes),
            CacheDirectory = Path.GetFullPath(string.IsNullOrWhiteSpace(cache) ? "App_Data/plugins" : cache, environment?.ContentRootPath ?? Directory.GetCurrentDirectory()),
            ReconcileTimeoutSeconds = PositiveOf(section, nameof(ReconcileTimeoutSeconds), defaults.ReconcileTimeoutSeconds),
            ReconcileIntervalSeconds = PositiveOf(section, nameof(ReconcileIntervalSeconds), defaults.ReconcileIntervalSeconds),
            // 没写时只有 Development 放行没有签名的包
            AllowUnsigned = string.IsNullOrEmpty(allowUnsigned)
                ? environment?.IsDevelopment() == true
                : bool.TryParse(allowUnsigned, out var allowed) ? allowed : throw new ArgumentException($"'{Section}:{nameof(AllowUnsigned)}' must be true or false, but was '{allowUnsigned}'."),
            TrustedPublishers = [.. section.GetSection(nameof(TrustedPublishers)).GetChildren().Select(TrustedPublisherOf)],
        };
    }

    /// <summary>
    /// 配置里的隔离级别名
    /// </summary>
    /// <param name="isolation">隔离级别</param>
    public static string NameOf(PluginIsolation isolation) => isolation switch
    {
        PluginIsolation.OutOfProcess => "out-of-process",
        PluginIsolation.Wasm => "wasm",
        _ => "in-process",
    };

    /// <summary>
    /// 读一个正整数键，没写取缺省
    /// </summary>
    /// <param name="section">插件模块的配置节</param>
    /// <param name="key">键</param>
    /// <param name="fallback">没写时的取值</param>
    /// <returns>读到的正整数，写错时抛出、让启动失败</returns>
    private static int PositiveOf(IConfigurationSection section, string key, int fallback)
    {
        var value = section[key];
        return string.IsNullOrEmpty(value)
            ? fallback
            : int.TryParse(value, out var parsed) && parsed > 0 ? parsed : throw new ArgumentException($"'{Section}:{key}' must be a positive integer, but was '{value}'.");
    }

    /// <summary>
    /// 解析配置里的一个受信任的发布者
    /// </summary>
    /// <param name="entry">这一项的配置节</param>
    /// <returns>发布者名、公钥与它的指纹；缺名字或公钥读不出时抛出、让启动失败</returns>
    private static TrustedPublisher TrustedPublisherOf(IConfigurationSection entry)
    {
        var name = entry[nameof(TrustedPublisher.Name)];
        var path = $"{Section}:{nameof(TrustedPublishers)}:{entry.Key}";
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"'{path}:{nameof(TrustedPublisher.Name)}' is required.");
        }

        // 不是 Base64 的与不是 P-256 公钥的归成同一个错，都在下面报
        byte[] publicKey;
        try
        {
            publicKey = Convert.FromBase64String(entry[nameof(TrustedPublisher.PublicKey)] ?? string.Empty);
        }
        catch (FormatException)
        {
            publicKey = [];
        }

        using var key = PluginSignature.ImportPublicKey(publicKey);
        return key is null
            ? throw new ArgumentException($"'{path}:{nameof(TrustedPublisher.PublicKey)}' must be the Base64 of a P-256 SubjectPublicKeyInfo, as printed by 'plugins keygen'.")
            : new TrustedPublisher(name, PluginSignature.KeyIdOf(publicKey), publicKey);
    }

    /// <summary>
    /// 解析配置里的一个隔离级别
    /// </summary>
    /// <param name="value">配置里写的名字</param>
    /// <returns>隔离级别，不认得或为空时抛出、让启动失败</returns>
    private static PluginIsolation IsolationOf(string? value) => value switch
    {
        "out-of-process" => PluginIsolation.OutOfProcess,
        "wasm" => PluginIsolation.Wasm,
        _ => throw new ArgumentException($"'{Section}:{nameof(Isolations)}' accepts 'out-of-process' and 'wasm', but got '{value}'."),
    };
}

/// <summary>
/// 受信任的发布者的一把公钥
/// </summary>
/// <param name="Name">发布者名：与旁挂清单的 <c>publisher</c> 一致</param>
/// <param name="KeyId">公钥指纹</param>
/// <param name="PublicKey">公钥的 SubjectPublicKeyInfo DER</param>
public sealed record TrustedPublisher(string Name, string KeyId, ReadOnlyMemory<byte> PublicKey);
