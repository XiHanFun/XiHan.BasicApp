// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Services;
using XiHan.BasicApp.Notification.Infrastructure;

namespace XiHan.BasicApp.Notification;

/// <summary>
/// 自带的机器人模板
/// </summary>
/// <remarks>
/// 系统通知、登录封禁告警，以及自带命令与群绑定的回复
/// 正文在 <c>Localization/BotTemplates/&lt;语言&gt;.md</c>；按钮、弹窗、命令菜单的说明与出错提示不是模板，在消息目录里
/// </remarks>
public static class NotificationBotTemplates
{
    /// <summary>
    /// <c>/start</c> 的回复
    /// </summary>
    public const string Start = "telegram-start";

    /// <summary>
    /// <c>/help</c> 的回复
    /// </summary>
    public const string Help = "telegram-help";

    /// <summary>
    /// <c>/myid</c> 的回复
    /// </summary>
    public const string MyId = "telegram-my-id";

    /// <summary>
    /// 命令不在机器人的命令白名单里
    /// </summary>
    public const string CommandDisabled = "telegram-command-disabled";

    /// <summary>
    /// 命令只给机器人的管理员
    /// </summary>
    public const string CommandAdminOnly = "telegram-command-admin-only";

    /// <summary>
    /// 没有处理器接手时的兜底回复
    /// </summary>
    public const string Fallback = "telegram-fallback";

    /// <summary>
    /// <c>/bind</c> 没带绑定码
    /// </summary>
    public const string BindUsage = "telegram-bind-usage";

    /// <summary>
    /// <c>/bind</c> 不是在群里发的
    /// </summary>
    public const string BindGroupOnly = "telegram-bind-group-only";

    /// <summary>
    /// <c>/bind</c> 已记下、等管理员确认
    /// </summary>
    public const string BindRequested = "telegram-bind-requested";

    /// <summary>
    /// 绑定码不对、用过或过期
    /// </summary>
    public const string BindCodeInvalid = "telegram-bind-code-invalid";

    /// <summary>
    /// 本群已有待确认或已生效的绑定
    /// </summary>
    public const string BindChatTaken = "telegram-bind-chat-taken";

    /// <summary>
    /// 管理员确认了绑定
    /// </summary>
    public const string BindConfirmed = "telegram-bind-confirmed";

    /// <summary>
    /// 管理员解除了已生效的绑定
    /// </summary>
    public const string BindRemoved = "telegram-bind-removed";

    /// <summary>
    /// 管理员没有确认、直接取消了绑定请求
    /// </summary>
    public const string BindCancelled = "telegram-bind-cancelled";

    /// <summary>
    /// 不带参数的 <c>/language</c> 的回复
    /// </summary>
    public const string LanguageCurrent = "telegram-language-current";

    /// <summary>
    /// 会话的语言换好了
    /// </summary>
    public const string LanguageChanged = "telegram-language-changed";

    /// <summary>
    /// <c>/language</c> 带的语言认不出
    /// </summary>
    public const string LanguageUnknown = "telegram-language-unknown";

    /// <summary>
    /// 消息按钮的动作做完了
    /// </summary>
    public const string ButtonDone = "telegram-button-done";

    private static readonly Lazy<BotTemplateCatalog> _catalog = new(static () => BotTemplateCatalog.FromEmbeddedResources(
        100,
        typeof(NotificationBotTemplates),
        new BotTemplateDefinition(NotificationService.BotTemplate, "系统通知机器人消息", new BotTemplateVariable("title", "通知标题"), new BotTemplateVariable("content", "通知内容，没有为空"), new BotTemplateVariable("link", "链接，没有为空"), new BotTemplateVariable("brand", "品牌名")),
        new BotTemplateDefinition(MessageTemplateCodes.BotLoginBan, "登录封禁告警", new BotTemplateVariable("ip", "被封的地址"), new BotTemplateVariable("window", "统计窗口（分钟）"), new BotTemplateVariable("failures", "失败次数上限"), new BotTemplateVariable("minutes", "封禁分钟数"), new BotTemplateVariable("brand", "品牌名")),
        new BotTemplateDefinition(Start, "/start 欢迎语", new BotTemplateVariable("bot", "机器人的用户名")),
        new BotTemplateDefinition(Help, "/help 命令列表", new BotTemplateVariable("commands", "能用的命令", [new("name", "命令"), new("description", "说明，没有为空")])),
        new BotTemplateDefinition(MyId, "/myid 会话与用户 ID", new BotTemplateVariable("chat_id", "会话 ID"), new BotTemplateVariable("user_id", "用户 ID")),
        new BotTemplateDefinition(CommandDisabled, "命令未开启"),
        new BotTemplateDefinition(CommandAdminOnly, "命令仅管理员可用"),
        new BotTemplateDefinition(Fallback, "认不出消息时的回复"),
        new BotTemplateDefinition(BindUsage, "/bind 的用法"),
        new BotTemplateDefinition(BindGroupOnly, "/bind 只能在群里发"),
        new BotTemplateDefinition(BindRequested, "/bind 已收到，等待确认"),
        new BotTemplateDefinition(BindCodeInvalid, "/bind 绑定码无效"),
        new BotTemplateDefinition(BindChatTaken, "/bind 本群已经绑定"),
        new BotTemplateDefinition(BindConfirmed, "群绑定已确认"),
        new BotTemplateDefinition(BindRemoved, "群绑定已解除"),
        new BotTemplateDefinition(BindCancelled, "绑定请求已取消"),
        new BotTemplateDefinition(LanguageCurrent, "/language 当前语言", new BotTemplateVariable("language", "语言名称")),
        new BotTemplateDefinition(LanguageChanged, "/language 已换语言", new BotTemplateVariable("language", "语言名称")),
        new BotTemplateDefinition(LanguageUnknown, "/language 不认识的语言", new BotTemplateVariable("language", "发来的写法")),
        new BotTemplateDefinition(ButtonDone, "消息按钮的处理结果", new BotTemplateVariable("result", "动作的结果"), new BotTemplateVariable("user_name", "处理人的名字，没有为空"), new BotTemplateVariable("user_id", "处理人的用户 ID"))));

    /// <summary>
    /// 本包的机器人模板
    /// </summary>
    public static BotTemplateCatalog Catalog => _catalog.Value;
}
