// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Text.RegularExpressions;

namespace XiHan.BasicApp.Contracts.Notification;

/// <summary>
/// 往机器人消息的 Markdown 正文里填文字
/// </summary>
/// <remarks>
/// 编号、地址、命令这类别人要复制的内容用 <see cref="Code"/>，人名等来路不定的文字用 <see cref="Escape"/>
/// </remarks>
public static partial class BotText
{
    /// <summary>
    /// 等宽字：在 Telegram 里点一下就复制
    /// </summary>
    /// <param name="value">要复制的内容</param>
    /// <returns>反引号包住的内容；空白为空串</returns>
    public static string Code(string? value)
    {
        // 行内代码不能跨行，换行并成空格
        var text = value?.ReplaceLineEndings(" ").Trim();
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        // 内容自己带反引号时，外面用更长的一串，里面垫空格
        var longest = Backticks().Matches(text).Select(static m => m.Length).DefaultIfEmpty().Max();
        var fence = new string('`', longest + 1);
        return longest == 0 ? fence + text + fence : $"{fence} {text} {fence}";
    }

    /// <summary>
    /// 按字面显示的文字：里面的 Markdown 记号不当格式
    /// </summary>
    /// <param name="value">文字</param>
    /// <returns>转义后的文字；没有内容为空串</returns>
    public static string Escape(string? value) => Special().Replace(value ?? string.Empty, @"\$0");

    /// <summary>
    /// 连着的反引号
    /// </summary>
    [GeneratedRegex("`+", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Backticks();

    /// <summary>
    /// 有格式含义的记号
    /// </summary>
    /// <remarks>
    /// 后两段是行首才有含义的：列表与分隔线的横线、加号，有序列表数字后面的点与括号
    /// </remarks>
    [GeneratedRegex(@"[\\`*_\[\]<>|~=$#&]|(?<=^[ \t]*)[-+](?=[-\s]|$)|(?<=^[ \t]*[0-9]{1,9})[.)](?=\s|$)", RegexOptions.CultureInvariant | RegexOptions.Multiline, 1000)]
    private static partial Regex Special();
}
