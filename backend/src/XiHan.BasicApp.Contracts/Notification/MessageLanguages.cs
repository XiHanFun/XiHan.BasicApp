// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Locales;

namespace XiHan.BasicApp.Contracts.Notification;

/// <summary>
/// 发消息能用的语言
/// </summary>
/// <remarks>
/// 与界面同一份 10 种区域。邮件、短信与机器人的模板按语言各写一份；用户资料、机器人与会话各记一种，
/// <c>/language</c> 的按钮显示的是这里的本地名称
/// </remarks>
public static class MessageLanguages
{
    /// <summary>
    /// 没有另外指定时用的语言
    /// </summary>
    public const string Default = SupportedLocales.ChineseSimplified;

    /// <summary>
    /// 请求里语言的写法：10 种区域之一
    /// </summary>
    public const string Pattern = "^(?:en-US|zh-CN|zh-TW|ja-JP|ko-KR|de-DE|es-ES|fr-FR|pt-BR|ru-RU)$";

    /// <summary>
    /// 列宽
    /// </summary>
    public const int MaxLength = 16;

    /// <summary>
    /// 全部语言与它们的本地名称，次序即按钮的次序
    /// </summary>
    public static IReadOnlyList<(string Code, string Name)> All { get; } =
    [
        (SupportedLocales.ChineseSimplified, "简体中文"),
        (SupportedLocales.ChineseTraditional, "正體中文"),
        (SupportedLocales.EnglishUnitedStates, "English"),
        (SupportedLocales.Japanese, "日本語"),
        (SupportedLocales.Korean, "한국어"),
        (SupportedLocales.German, "Deutsch"),
        (SupportedLocales.Spanish, "Español"),
        (SupportedLocales.French, "Français"),
        (SupportedLocales.PortugueseBrazil, "Português (Brasil)"),
        (SupportedLocales.Russian, "Русский"),
    ];

    /// <summary>
    /// 一种语言的本地名称
    /// </summary>
    /// <param name="language">语言代码</param>
    /// <returns>本地名称；清单里没有即原样返回代码</returns>
    public static string NameOf(string language) => All.FirstOrDefault(l => string.Equals(l.Code, language, StringComparison.OrdinalIgnoreCase)).Name ?? language;

    /// <summary>
    /// 认一段用户写的语言
    /// </summary>
    /// <remarks>
    /// 忽略大小写，下划线当连字符；整段对不上再按主语言找（<c>en</c> 即 <c>en-US</c>、<c>zh</c> 即 <c>zh-CN</c>）
    /// </remarks>
    /// <param name="input">用户写的语言</param>
    /// <returns>语言代码；认不出为 <see langword="null"/></returns>
    public static string? Parse(string? input)
    {
        var wanted = input?.Trim().Replace('_', '-');
        if (string.IsNullOrEmpty(wanted))
        {
            return null;
        }

        var primary = wanted.Split('-', 2)[0];
        return All.FirstOrDefault(l => string.Equals(l.Code, wanted, StringComparison.OrdinalIgnoreCase)).Code
            ?? All.FirstOrDefault(l => string.Equals(l.Code.Split('-', 2)[0], primary, StringComparison.OrdinalIgnoreCase)).Code;
    }
}
