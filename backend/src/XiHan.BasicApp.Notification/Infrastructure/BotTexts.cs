// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.Framework.Localization.Abstractions.Messages;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 按钮文字与命令说明的翻译
/// </summary>
public static class BotTexts
{
    /// <summary>
    /// 翻译一段可能是消息键的文字
    /// </summary>
    /// <remarks>
    /// 按钮文字与命令说明由各包的代码给出：写消息键即按语言翻译，不是消息键的原样用
    /// </remarks>
    /// <param name="localizer">本地化</param>
    /// <param name="text">消息键或原文</param>
    /// <param name="language">语言</param>
    /// <returns>显示用的文字</returns>
    public static string TextOf(this IMessageLocalizer localizer, string text, string language)
    {
        ArgumentNullException.ThrowIfNull(localizer);
        ArgumentNullException.ThrowIfNull(text);
        return localizer.Resolve(text, language, null).TryGetValue(out var translated) ? translated.Text : text;
    }
}
