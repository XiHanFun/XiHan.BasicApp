// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Diagnostics.CodeAnalysis;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Contracts.Notification;

/// <summary>
/// 按钮的样子
/// </summary>
public enum BotButtonStyle
{
    /// <summary>
    /// 缺省
    /// </summary>
    Default = 0,

    /// <summary>
    /// 主要
    /// </summary>
    Primary = 1,

    /// <summary>
    /// 肯定（绿色）
    /// </summary>
    Success = 2,

    /// <summary>
    /// 危险（红色）
    /// </summary>
    Danger = 3,
}

/// <summary>
/// 机器人消息下面的一个按钮
/// </summary>
/// <remarks>
/// 两种：<see cref="Link"/> 打开网页，<see cref="Run"/> 在群里点一下就执行一个动作。文字写消息键即按群的语言翻译，写别的原样显示
/// 只有 Telegram 有按钮；钉钉、飞书与企业微信把链接接在正文后面，动作不显示
/// </remarks>
/// <param name="Label">文字（消息键或原文）</param>
/// <param name="Url">打开的网址（链接按钮）</param>
/// <param name="Action">动作编码（动作按钮，见 <see cref="IBotAction.Code"/>）</param>
/// <param name="Argument">交给动作的参数</param>
/// <param name="Style">样子</param>
public sealed record BotButton(string Label, string? Url = null, string? Action = null, string? Argument = null, BotButtonStyle Style = BotButtonStyle.Default)
{
    /// <summary>
    /// 打开网页的按钮
    /// </summary>
    /// <param name="label">文字（消息键或原文）</param>
    /// <param name="url">http 或 https 的完整网址</param>
    /// <returns>按钮</returns>
    /// <exception cref="ArgumentException">不是 http 或 https 的完整网址</exception>
    public static BotButton Link(string label, Uri url)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(url);
        return url.IsAbsoluteUri && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps)
            ? new BotButton(label, Url: url.AbsoluteUri)
            : throw new ArgumentException("A link button needs an absolute http or https URL.", nameof(url));
    }

    /// <summary>
    /// 点一下执行动作的按钮
    /// </summary>
    /// <param name="label">文字（消息键或原文）</param>
    /// <param name="action">动作编码</param>
    /// <param name="argument">交给动作的参数</param>
    /// <param name="style">样子</param>
    /// <returns>按钮</returns>
    public static BotButton Run(string label, string action, string argument, BotButtonStyle style = BotButtonStyle.Default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentException.ThrowIfNullOrWhiteSpace(action);
        ArgumentNullException.ThrowIfNull(argument);
        return new BotButton(label, Action: action, Argument: argument, Style: style);
    }
}

/// <summary>
/// 要发到群里的一条机器人消息
/// </summary>
/// <param name="TemplateCode">机器人渠道的模板编码</param>
/// <param name="Parameters">模板参数</param>
/// <param name="Buttons">按钮</param>
/// <param name="BusinessType">关联的业务类型</param>
/// <param name="BusinessId">关联的业务 ID</param>
public sealed record BotMessage(string TemplateCode, IReadOnlyList<KeyValuePair<string, string?>> Parameters, IReadOnlyList<BotButton>? Buttons = null, string? BusinessType = null, string? BusinessId = null);

/// <summary>
/// 往群机器人发消息（由 Notification 实现）
/// </summary>
/// <remarks>
/// 发到当前一侧每个服务商的缺省机器人，平台一侧另发到每个 Telegram 机器人的每个广播群；各按机器人或会话的语言挑模板
/// 没装 Notification 即没有这个服务，发送方按可选依赖拿它
/// </remarks>
public interface IBotMessenger
{
    /// <summary>
    /// 当前一侧能不能发：有可用的机器人，也有启用的模板
    /// </summary>
    /// <param name="context">调用上下文</param>
    /// <param name="templateCode">机器人渠道的模板编码</param>
    /// <returns>能不能</returns>
    ValueTask<bool> CanSendAsync(InvocationContext context, string templateCode);

    /// <summary>
    /// 排队发出一条
    /// </summary>
    /// <remarks>
    /// 写在当前工作单元里，随业务一起提交，之后由后台循环发出
    /// </remarks>
    /// <param name="context">调用上下文</param>
    /// <param name="message">消息</param>
    /// <returns>排队的条数；没有模板或渲染不出来即失败</returns>
    ValueTask<Result<int>> EnqueueAsync(InvocationContext context, BotMessage message);
}

/// <summary>
/// 一次点击
/// </summary>
/// <param name="Argument">按钮带的参数</param>
/// <param name="Language">群现在的语言，结果用它写</param>
/// <param name="Operator">点的人（群里显示的名字与 Telegram 用户 ID）</param>
public sealed record BotActionRequest(string Argument, string Language, string Operator);

/// <summary>
/// 群里点按钮执行的动作
/// </summary>
/// <remarks>
/// 业务包在 Feature 里用 <see cref="BotActionServiceCollectionExtensions.AddBotAction{TAction}"/> 登记（作用域服务）
/// 只有机器人管理员点得动；每条消息只受理一次，动作返回失败即整次回滚、可以再点
/// </remarks>
public interface IBotAction
{
    /// <summary>
    /// 动作编码
    /// </summary>
    /// <remarks>
    /// 习惯写成「包.资源.动词」，重复登记启动即失败
    /// </remarks>
    string Code { get; }

    /// <summary>
    /// 执行
    /// </summary>
    /// <param name="request">这次点击</param>
    /// <param name="context">平台一侧的一次独立调用</param>
    /// <returns>回到群里的一句结果，用 <see cref="BotActionRequest.Language"/> 写，按 Markdown 显示（填进去的内容见 <see cref="BotText"/>）；失败的原因弹给点的人看</returns>
    ValueTask<Result<string>> RunAsync(BotActionRequest request, InvocationContext context);
}

/// <summary>
/// 登记按钮动作
/// </summary>
public static class BotActionServiceCollectionExtensions
{
    /// <summary>
    /// 登记一个按钮动作
    /// </summary>
    /// <typeparam name="TAction">动作实现</typeparam>
    /// <param name="services">服务集合</param>
    /// <returns>服务集合</returns>
    public static IServiceCollection AddBotAction<[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] TAction>(this IServiceCollection services)
        where TAction : class, IBotAction
    {
        ArgumentNullException.ThrowIfNull(services);
        services.TryAddEnumerable(ServiceDescriptor.Scoped<IBotAction, TAction>());
        return services;
    }
}
