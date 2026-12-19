// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.Framework.Kernel.Security;
using XiHan.Framework.Primitives;
using XiHan.Framework.Protocols.Webhooks.Inbound;

namespace XiHan.BasicApp.Notification.Infrastructure.Telegram;

/// <summary>
/// Telegram 的网络设置
/// </summary>
public sealed record TelegramNetwork
{
    /// <summary>
    /// 代理地址
    /// </summary>
    /// <remarks>
    /// 为空即直连；地址里的用户名与密码作代理凭据
    /// </remarks>
    public string? ProxyUrl { get; init; }

    /// <summary>
    /// Bot API 的根地址
    /// </summary>
    /// <remarks>
    /// 为空即官方 <c>https://api.telegram.org</c>；自建 Bot API Server 时改这里，主机要在 <c>XiHan:Security:Outbound:AllowedHosts</c> 放行：令牌在路径里，只有改系统参数权限的人不能把它发到别处
    /// </remarks>
    public string? BaseUrl { get; init; }

    /// <summary>
    /// 请求超时秒数
    /// </summary>
    /// <remarks>
    /// ≤ 0 即 100
    /// </remarks>
    public int TimeoutSeconds { get; init; } = 100;

    /// <summary>
    /// 生效的根地址
    /// </summary>
    public string EffectiveBaseUrl => string.IsNullOrWhiteSpace(BaseUrl) ? "https://api.telegram.org" : BaseUrl.Trim().TrimEnd('/');

    /// <summary>
    /// 生效的超时
    /// </summary>
    public TimeSpan EffectiveTimeout => TimeSpan.FromSeconds(TimeoutSeconds > 0 ? TimeoutSeconds : 100);
}

/// <summary>
/// Telegram 的平台设置
/// </summary>
/// <remarks>
/// 系统参数 <see cref="ConfigKey"/> 的 JSON 值（只认平台的），Webhook 密钥另存加密参数 <see cref="SecretConfigKey"/>
/// 没建参数即缺省值（总开关关）；运行中改参数，下一个刷新周期生效
/// </remarks>
public sealed record TelegramSettings
{
    /// <summary>
    /// 设置的参数键
    /// </summary>
    public const string ConfigKey = "notification.telegram";

    /// <summary>
    /// Webhook 密钥的参数键（应设为加密参数）
    /// </summary>
    public const string SecretConfigKey = "notification.telegram.webhook-secret-token";

    /// <summary>
    /// Webhook 的路由前缀
    /// </summary>
    /// <remarks>
    /// 不可配：宿主按缺省前缀映射入站 Webhook 端点，Telegram 是其中类型为 <see cref="TelegramWebhookReceiver.Kind"/> 的接收方
    /// </remarks>
    public const string RoutePrefix = WebhooksEndpointRouteBuilderExtensions.DefaultPrefix + "/" + TelegramWebhookReceiver.Kind;

    /// <summary>
    /// 缺省设置
    /// </summary>
    public static TelegramSettings Default { get; } = new();

    /// <summary>
    /// 内建参数的元数据
    /// </summary>
    public static ConfigDescriptor Config { get; } = new(
        ConfigKey,
        "Telegram 设置",
        "消息通知",
        ConfigDataType.Json,
        """{"enabled":false,"webhookBaseUrl":null,"managerRefreshSeconds":5,"enableFallbackReply":false,"network":{"proxyUrl":null,"baseUrl":null,"timeoutSeconds":100}}""",
        "enabled 总开关；webhookBaseUrl 为空即长轮询；managerRefreshSeconds 刷新周期秒数（≤ 0 只在启动时加载）；enableFallbackReply 平台兜底回复；network 的代理、Bot API 根地址（主机要在 XiHan:Security:Outbound:AllowedHosts 放行）与超时秒数。只认平台的，写错即报错",
        Order: 400);

    /// <summary>
    /// Webhook 密钥内建参数的元数据
    /// </summary>
    public static ConfigDescriptor SecretConfig { get; } = new(
        SecretConfigKey,
        "Telegram Webhook 密钥",
        "消息通知",
        ConfigDataType.Text,
        null,
        "注册 Webhook 时交给 Telegram、回调时核对的密钥；加密存放，只认平台的",
        IsEncrypted: true,
        Order: 410);

    /// <summary>
    /// 总开关（缺省关）
    /// </summary>
    public bool Enabled { get; init; }

    /// <summary>
    /// Webhook 的对外根地址
    /// </summary>
    /// <remarks>
    /// 如 <c>https://admin.example.com</c>；为空即长轮询
    /// </remarks>
    public string? WebhookBaseUrl { get; init; }

    /// <summary>
    /// 刷新周期秒数（缺省 5）
    /// </summary>
    /// <remarks>
    /// ≤ 0 即只在启动时加载一次
    /// </remarks>
    public int ManagerRefreshSeconds { get; init; } = 5;

    /// <summary>
    /// 平台级兜底回复开关（与机器人自己的开关取「或」）
    /// </summary>
    public bool EnableFallbackReply { get; init; }

    /// <summary>
    /// 网络
    /// </summary>
    public TelegramNetwork Network { get; init; } = new();

    /// <summary>
    /// Webhook 密钥（来自加密参数，不在 JSON 里）
    /// </summary>
    public string? SecretToken { get; init; }

    /// <summary>
    /// 是否走 Webhook
    /// </summary>
    public bool UsesWebhook => !string.IsNullOrWhiteSpace(WebhookBaseUrl);

    /// <summary>
    /// 某个机器人的 Webhook 地址
    /// </summary>
    /// <param name="botName">机器人名称</param>
    /// <returns>地址</returns>
    public string WebhookUrlOf(string botName) => $"{WebhookBaseUrl!.Trim().TrimEnd('/')}{RoutePrefix}/{Uri.EscapeDataString(botName)}";

    /// <summary>
    /// 能否把这台主机当作 Bot API 的根地址
    /// </summary>
    /// <param name="baseUrl">参数里填的根地址</param>
    /// <param name="context">调用上下文</param>
    /// <returns>官方主机或出站放行名单里的主机为真，不是合法地址为假</returns>
    private static bool IsAllowedBase(string baseUrl, InvocationContext context)
    {
        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return false;
        }

        // 令牌会随请求地址发给这台主机，只放行官方的与部署配置里登记过的
        return string.Equals(uri.Host, "api.telegram.org", StringComparison.OrdinalIgnoreCase)
            || (context.Services.GetService<OutboundAddressOptions>() is { } outbound && outbound.AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 在平台调用里读两个参数
    /// </summary>
    /// <remarks>
    /// 没装 Settings 即缺省值
    /// </remarks>
    /// <param name="context">调用上下文（平台）</param>
    /// <returns>设置；JSON 写错即失败</returns>
    public static async ValueTask<Result<TelegramSettings>> LoadAsync(InvocationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Services.GetService<IConfigValueReader>() is not { } reader)
        {
            return Default;
        }

        var configured = await reader.GetAsync(ConfigKey, context).ConfigureAwait(false);
        if (!configured.TryGetValue(out var value))
        {
            return configured.Error!;
        }

        TelegramSettings settings;
        if (!value.TryGetValue(out var json))
        {
            settings = Default;
        }
        else
        {
            try
            {
                settings = JsonSerializer.Deserialize(json, NotificationJsonContext.Default.TelegramSettings) ?? Default;
            }
            catch (JsonException exception)
            {
                return Error.Validation(NotificationErrors.TelegramSettingsInvalid, NotificationMessages.TelegramSettingsInvalid, MessageArguments.Of(("key", ConfigKey), ("detail", exception.Message)));
            }
        }

        if (settings.Network?.BaseUrl is { } baseUrl && !string.IsNullOrWhiteSpace(baseUrl) && !IsAllowedBase(baseUrl, context))
        {
            return Error.Validation(NotificationErrors.TelegramSettingsInvalid, NotificationMessages.TelegramSettingsInvalid, MessageArguments.Of(("key", ConfigKey), ("detail", "Network.BaseUrl is not in XiHan:Security:Outbound:AllowedHosts")));
        }

        var secret = await reader.GetAsync(SecretConfigKey, context).ConfigureAwait(false);
        if (!secret.TryGetValue(out var token))
        {
            return secret.Error!;
        }

        // 源生成的反序列化对没写的嵌套对象给 null，不走属性的初始值
        return settings with
        {
            Network = settings.Network ?? new TelegramNetwork(),
            SecretToken = token.TryGetValue(out var plain) && !string.IsNullOrWhiteSpace(plain) ? plain.Trim() : null,
        };
    }
}

/// <summary>
/// Telegram 机器人的回复文案
/// </summary>
/// <remarks>
/// 配置节 <c>BasicApp:Notification:Telegram:Texts</c>，缺省是中文文案；为空即不发
/// </remarks>
public sealed record TelegramTexts
{
    /// <summary>
    /// <c>/start</c> 的回复（<c>{botUsername}</c> 换成机器人用户名）
    /// </summary>
    public string StartReply { get; init; } = "你好，欢迎使用 {botUsername}！发送 /help 查看可用命令。";

    /// <summary>
    /// <c>/help</c> 的标题
    /// </summary>
    public string HelpTitle { get; init; } = "可用命令：";

    /// <summary>
    /// <c>/myid</c> 的回复
    /// </summary>
    public string MyIdReply { get; init; } = "ChatId：{chatId}\nUserId：{userId}";

    /// <summary>
    /// 命令不在白名单里
    /// </summary>
    public string CommandDisabledReply { get; init; } = "该命令未开启。";

    /// <summary>
    /// 命令只给管理员
    /// </summary>
    public string CommandAdminOnlyReply { get; init; } = "该命令仅管理员可用。";

    /// <summary>
    /// 回调只给管理员
    /// </summary>
    public string CallbackAdminOnlyReply { get; init; } = "该操作仅管理员可用。";

    /// <summary>
    /// 兜底回复
    /// </summary>
    public string FallbackReply { get; init; } = "暂不支持处理该消息，发送 /help 查看可用命令。";

    /// <summary>
    /// 处理出错时的回复
    /// </summary>
    public string InternalErrorReply { get; init; } = "处理消息时出错，请稍后再试。";

    /// <summary>
    /// 发送最终失败时私发给管理员的告警标题
    /// </summary>
    public string SendFailureAdminNotifyTitle { get; init; } = "消息发送失败告警";

    /// <summary>
    /// <c>/start</c> 在命令菜单里的说明
    /// </summary>
    public string StartDescription { get; init; } = "开始使用机器人";

    /// <summary>
    /// <c>/help</c> 在命令菜单里的说明
    /// </summary>
    public string HelpDescription { get; init; } = "查看帮助";

    /// <summary>
    /// <c>/myid</c> 在命令菜单里的说明
    /// </summary>
    public string MyIdDescription { get; init; } = "查看我的 Telegram Id";

    /// <summary>
    /// <c>/bind</c> 在命令菜单里的说明
    /// </summary>
    public string BindDescription { get; init; } = "用绑定码绑定本群";

    /// <summary>
    /// <c>/bind</c> 没带绑定码
    /// </summary>
    public string BindUsageReply { get; init; } = "请发送 /bind 绑定码（绑定码在管理后台的「Telegram 群绑定」页生成）。";

    /// <summary>
    /// <c>/bind</c> 不是在群里发的
    /// </summary>
    public string BindGroupOnlyReply { get; init; } = "请在要绑定的群里发送 /bind。";

    /// <summary>
    /// <c>/bind</c> 已记下、等管理员确认
    /// </summary>
    public string BindRequestedReply { get; init; } = "已收到绑定请求，管理员在后台确认后生效。";

    /// <summary>
    /// 绑定码不对、用过或过期
    /// </summary>
    public string BindCodeInvalidReply { get; init; } = "绑定码无效或已过期，请在管理后台重新生成。";

    /// <summary>
    /// 本群已有待确认或已生效的绑定
    /// </summary>
    public string BindChatTakenReply { get; init; } = "本群已经绑定（或正在等待确认），先在管理后台解绑再重新绑定。";
}

/// <summary>
/// Telegram 出站的重试
/// </summary>
/// <remarks>
/// 配置节 <c>BasicApp:Notification:Telegram:Retry</c>
/// </remarks>
public sealed record TelegramRetryOptions
{
    /// <summary>
    /// 失败后最多再试的次数（缺省 3，即最多 4 次）
    /// </summary>
    public int MaxRetries { get; init; } = 3;

    /// <summary>
    /// 退避的基础毫秒数（第 n 次等 min(上限, 基础 × 2^(n-1))）
    /// </summary>
    public int BaseDelayMs { get; init; } = 500;

    /// <summary>
    /// 退避上限毫秒数
    /// </summary>
    public int MaxDelayMs { get; init; } = 10_000;

    /// <summary>
    /// 429 的 <c>retry_after</c> 最多等多少秒
    /// </summary>
    /// <remarks>
    /// 超过即按失败处理，免得占住分发
    /// </remarks>
    public int MaxRetryAfterSeconds { get; init; } = 60;

    /// <summary>
    /// 最终失败时是否私发管理员告警
    /// </summary>
    public bool NotifyAdminOnFinalFailure { get; init; } = true;
}

/// <summary>
/// Telegram 的进程内选项
/// </summary>
/// <remarks>
/// 读 appsettings 的 <c>BasicApp:Notification:Telegram</c>
/// </remarks>
public sealed record TelegramOptions
{
    /// <summary>
    /// 配置节
    /// </summary>
    public const string Section = "BasicApp:Notification:Telegram";

    /// <summary>
    /// 回复文案
    /// </summary>
    public TelegramTexts Texts { get; init; } = new();

    /// <summary>
    /// 重试
    /// </summary>
    public TelegramRetryOptions Retry { get; init; } = new();

    /// <summary>
    /// 全部机器人共用的同时处理上限
    /// </summary>
    public int MaxDispatchConcurrency { get; init; } = 16;

    /// <summary>
    /// 去重标记的保留时长
    /// </summary>
    public TimeSpan DedupLifetime { get; init; } = TimeSpan.FromMinutes(30);

    /// <summary>
    /// 长轮询每次等待的秒数
    /// </summary>
    public int PollingTimeoutSeconds { get; init; } = 50;

    /// <summary>
    /// 长轮询领导租约的存活时长
    /// </summary>
    /// <remarks>
    /// 多实例只有持有租约的那个轮询，每三分之一个时长续一次；持有者挂了，别的实例最迟一个时长后接手
    /// </remarks>
    public TimeSpan PollingLeaseTimeToLive { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 从配置读取（没写的项用缺省值）
    /// </summary>
    /// <param name="configuration">配置</param>
    /// <returns>选项</returns>
    public static TelegramOptions FromConfiguration(IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        var section = configuration.GetSection(Section);
        var defaults = new TelegramOptions();
        var texts = section.GetSection(nameof(Texts));
        var retry = section.GetSection(nameof(Retry));
        // 取一句文案：没配用缺省的，配成空串即不发
        string Text(string name, string fallback) => texts[name] ?? fallback;
        // 取一个整数：没配、不是整数或小于下限都用缺省的
        int Number(IConfigurationSection s, string name, int fallback, int min) => int.TryParse(s[name], out var n) && n >= min ? n : fallback;
        return new TelegramOptions
        {
            Texts = new TelegramTexts
            {
                StartReply = Text(nameof(TelegramTexts.StartReply), defaults.Texts.StartReply),
                HelpTitle = Text(nameof(TelegramTexts.HelpTitle), defaults.Texts.HelpTitle),
                MyIdReply = Text(nameof(TelegramTexts.MyIdReply), defaults.Texts.MyIdReply),
                CommandDisabledReply = Text(nameof(TelegramTexts.CommandDisabledReply), defaults.Texts.CommandDisabledReply),
                CommandAdminOnlyReply = Text(nameof(TelegramTexts.CommandAdminOnlyReply), defaults.Texts.CommandAdminOnlyReply),
                CallbackAdminOnlyReply = Text(nameof(TelegramTexts.CallbackAdminOnlyReply), defaults.Texts.CallbackAdminOnlyReply),
                FallbackReply = Text(nameof(TelegramTexts.FallbackReply), defaults.Texts.FallbackReply),
                InternalErrorReply = Text(nameof(TelegramTexts.InternalErrorReply), defaults.Texts.InternalErrorReply),
                SendFailureAdminNotifyTitle = Text(nameof(TelegramTexts.SendFailureAdminNotifyTitle), defaults.Texts.SendFailureAdminNotifyTitle),
                StartDescription = Text(nameof(TelegramTexts.StartDescription), defaults.Texts.StartDescription),
                HelpDescription = Text(nameof(TelegramTexts.HelpDescription), defaults.Texts.HelpDescription),
                MyIdDescription = Text(nameof(TelegramTexts.MyIdDescription), defaults.Texts.MyIdDescription),
                BindDescription = Text(nameof(TelegramTexts.BindDescription), defaults.Texts.BindDescription),
                BindUsageReply = Text(nameof(TelegramTexts.BindUsageReply), defaults.Texts.BindUsageReply),
                BindGroupOnlyReply = Text(nameof(TelegramTexts.BindGroupOnlyReply), defaults.Texts.BindGroupOnlyReply),
                BindRequestedReply = Text(nameof(TelegramTexts.BindRequestedReply), defaults.Texts.BindRequestedReply),
                BindCodeInvalidReply = Text(nameof(TelegramTexts.BindCodeInvalidReply), defaults.Texts.BindCodeInvalidReply),
                BindChatTakenReply = Text(nameof(TelegramTexts.BindChatTakenReply), defaults.Texts.BindChatTakenReply),
            },
            Retry = new TelegramRetryOptions
            {
                MaxRetries = Number(retry, nameof(TelegramRetryOptions.MaxRetries), defaults.Retry.MaxRetries, 0),
                BaseDelayMs = Number(retry, nameof(TelegramRetryOptions.BaseDelayMs), defaults.Retry.BaseDelayMs, 0),
                MaxDelayMs = Number(retry, nameof(TelegramRetryOptions.MaxDelayMs), defaults.Retry.MaxDelayMs, 0),
                MaxRetryAfterSeconds = Number(retry, nameof(TelegramRetryOptions.MaxRetryAfterSeconds), defaults.Retry.MaxRetryAfterSeconds, 0),
                // 缺省告警，明确写 false 才关
                NotifyAdminOnFinalFailure = !bool.TryParse(retry[nameof(TelegramRetryOptions.NotifyAdminOnFinalFailure)], out var notify) || notify,
            },
            MaxDispatchConcurrency = Number(section, nameof(MaxDispatchConcurrency), defaults.MaxDispatchConcurrency, 1),
            DedupLifetime = TimeSpan.TryParse(section[nameof(DedupLifetime)], out var dedup) && dedup > TimeSpan.Zero ? dedup : defaults.DedupLifetime,
            PollingTimeoutSeconds = Number(section, nameof(PollingTimeoutSeconds), defaults.PollingTimeoutSeconds, 0),
            // 续约间隔是存活时长的三分之一，短于 3 秒来不及续，按缺省算
            PollingLeaseTimeToLive = TimeSpan.TryParse(section[nameof(PollingLeaseTimeToLive)], CultureInfo.InvariantCulture, out var lease) && lease >= TimeSpan.FromSeconds(3) ? lease : defaults.PollingLeaseTimeToLive,
        };
    }
}
