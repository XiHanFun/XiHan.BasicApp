// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using XiHan.BasicApp.Contracts.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 机器人消息的正文
/// </summary>
/// <remarks>
/// 钉钉、飞书、企业微信与 Telegram 共用一份模板，各通道用自己平台的 Markdown 消息发出，所以 HTML 的模板先转成 Markdown
/// </remarks>
public static partial class BotMarkdown
{
    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.IgnoreCase;

    /// <summary>
    /// 按模板渲染正文
    /// </summary>
    /// <param name="template">模板源文</param>
    /// <param name="format">模板的正文格式</param>
    /// <param name="parameters">参数；空串与没给一样算没有值</param>
    /// <returns>Markdown；渲染失败即 <c>NOTIFICATION_VALIDATION_007</c></returns>
    public static Result<string> Render(string template, NotificationContentFormat format, IEnumerable<KeyValuePair<string, string?>> parameters)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        // 模板语言里空串为真，换成空值才能用「if 变量」判断有没有；尖括号后垫一个零宽空格，值里带的标签只当文字显示
        var values = parameters
            .Select(static p => new KeyValuePair<string, string?>(p.Key, string.IsNullOrEmpty(p.Value) ? null : p.Value.Replace("<", "<\u200b", StringComparison.Ordinal)))
            .ToList();
        var html = format == NotificationContentFormat.Html;
        if (!TemplateRenderer.TryRender(template, values, html, out var text, out var error))
        {
            return Error.Validation(NotificationErrors.TemplateInvalid, NotificationMessages.TemplateInvalid, MessageArguments.Of(("detail", error ?? string.Empty)));
        }

        // 机器人只认 Markdown：HTML 的渲染完再转，参数值里编码过的尖括号随之还原
        return html ? Of(text, format) ?? string.Empty : text.Trim();
    }

    /// <summary>
    /// 按模板渲染正文，变量的值按字面显示
    /// </summary>
    /// <remarks>
    /// 格式只由模板决定：值写在反引号里就是等宽字，写在链接的地址里就是地址，写在别处的转义，里面的 Markdown 记号都不生效
    /// </remarks>
    /// <param name="template">模板源文</param>
    /// <param name="format">模板的正文格式</param>
    /// <param name="values">变量，取值见 <see cref="BotTemplates.RenderAsync"/>；空串与没给一样算没有值</param>
    /// <returns>Markdown；渲染失败即 <c>NOTIFICATION_VALIDATION_007</c></returns>
    public static Result<string> RenderLiteral(string template, NotificationContentFormat format, IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var html = format == NotificationContentFormat.Html;
        if (!TemplateRenderer.TryRenderMarked(template, values, html, out var marked, out var error))
        {
            return Error.Validation(NotificationErrors.TemplateInvalid, NotificationMessages.TemplateInvalid, MessageArguments.Of(("detail", error ?? string.Empty)));
        }

        return Fill(html ? Of(marked, format) ?? string.Empty : marked).Trim();
    }

    /// <summary>
    /// 把带记号的正文里的变量值写成 Markdown
    /// </summary>
    /// <param name="marked">渲染结果，变量的值两头带记号</param>
    /// <returns>没有记号的 Markdown</returns>
    private static string Fill(string marked)
    {
        var result = new StringBuilder(marked.Length + 32);
        // 正在几个反引号围起来的代码里，不在为 0；是不是在链接的地址里
        var fence = 0;
        var address = false;
        for (var i = 0; i < marked.Length;)
        {
            var current = marked[i];
            if (current == TemplateRenderer.ValueStart && marked.IndexOf(TemplateRenderer.ValueEnd, i) is var end and > 0)
            {
                var value = marked[(i + 1)..end];
                result.Append(fence > 0 ? InCode(value, fence) : address ? InAddress(value) : BotText.Escape(value));
                i = end + 1;
                continue;
            }

            if (current == '`')
            {
                // 一样长的一串反引号才算收尾；后面没有收尾的那一串只是普通字符
                var run = Run(marked, i);
                fence = fence == run ? 0 : fence == 0 && Closes(marked, i + run, run) ? run : fence;
                result.Append(marked, i, run);
                i += run;
                continue;
            }

            // 模板里转义过的字符不开头也不收尾
            if (fence == 0 && current == '\\' && i + 1 < marked.Length && marked[i + 1] != TemplateRenderer.ValueStart)
            {
                result.Append(marked, i, 2);
                i += 2;
                continue;
            }

            if (fence == 0)
            {
                address = address ? current is not (')' or '\n') : current == '(' && i > 0 && marked[i - 1] == ']';
            }

            result.Append(current);
            i++;
        }

        return result.ToString();
    }

    /// <summary>
    /// 从这里起连着几个反引号
    /// </summary>
    /// <param name="text">正文</param>
    /// <param name="start">第一个反引号的位置</param>
    /// <returns>个数</returns>
    private static int Run(string text, int start)
    {
        var end = start;
        while (end < text.Length && text[end] == '`')
        {
            end++;
        }

        return end - start;
    }

    /// <summary>
    /// 后面有没有一样长的一串反引号来收尾
    /// </summary>
    /// <param name="text">正文</param>
    /// <param name="start">从哪里找起</param>
    /// <param name="length">开头那串的长度</param>
    /// <returns>有为真；变量的值里的不算</returns>
    private static bool Closes(string text, int start, int length)
    {
        for (var i = start; i < text.Length;)
        {
            if (text[i] == TemplateRenderer.ValueStart && text.IndexOf(TemplateRenderer.ValueEnd, i) is var end and > 0)
            {
                i = end + 1;
                continue;
            }

            if (text[i] != '`')
            {
                i++;
                continue;
            }

            var run = Run(text, i);
            if (run == length)
            {
                return true;
            }

            i += run;
        }

        return false;
    }

    /// <summary>
    /// 写在代码里的值
    /// </summary>
    /// <param name="value">值</param>
    /// <param name="fence">围住它的反引号个数；不到 3 个是行内代码，不能跨行</param>
    /// <returns>去掉反引号的值，行内的换行并成空格</returns>
    private static string InCode(string value, int fence)
    {
        var text = value.Replace("`", string.Empty, StringComparison.Ordinal);
        return fence < 3 ? text.ReplaceLineEndings(" ") : text;
    }

    /// <summary>
    /// 写在链接地址里的值
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>会截断地址的字符换成百分号编码</returns>
    private static string InAddress(string value) => AddressBreaks().Replace(value, static m => Uri.HexEscape(m.Value[0]));

    /// <summary>
    /// 把通知正文转成 Markdown
    /// </summary>
    /// <remarks>
    /// 富文本留下分段、列表与链接，其余标记去掉；图片只留替代文字，各平台多半不能直接显示外部图片
    /// </remarks>
    /// <param name="content">正文</param>
    /// <param name="format">正文格式</param>
    /// <returns>Markdown；没有内容为空</returns>
    public static string? Of(string? content, NotificationContentFormat format)
    {
        var text = content ?? string.Empty;
        if (format == NotificationContentFormat.Html)
        {
            // 源码里的换行没有意义，先并成空格，再由标签决定在哪里换行；标签去完再还原实体，正文里写的 &lt; 不会被当成标签
            text = Spaces().Replace(Hidden().Replace(text, string.Empty), " ");
            text = HtmlLink().Replace(text, static m => $"[{AnyTag().Replace(m.Groups["text"].Value, string.Empty).Trim()}]({m.Groups["url"].Value})");
            text = ListItem().Replace(text, "\n- ");
            // 段落与列表之后空一行，否则下一段会接在列表的最后一项里
            text = BlockEnd().Replace(LineEnd().Replace(text, "\n"), "\n\n");
            text = WebUtility.HtmlDecode(AnyTag().Replace(text, string.Empty)).Replace('\u00a0', ' ');
            text = BlankLines().Replace(text, "\n\n");
        }

        text = Image().Replace(text, "${text}").Trim();
        return text.Length == 0 ? null : text;
    }

    /// <summary>
    /// 让单个换行也换行
    /// </summary>
    /// <remarks>
    /// 标准 Markdown 把单个换行当空格，行尾加两个空格才换行
    /// </remarks>
    /// <param name="markdown">正文</param>
    /// <returns>行尾带两个空格的正文</returns>
    public static string HardBreaks(string markdown)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return markdown.ReplaceLineEndings("  \n");
    }

    /// <summary>
    /// 脚本、样式与注释
    /// </summary>
    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1\s*>|<!--.*?-->", Options | RegexOptions.Singleline, 1000)]
    private static partial Regex Hidden();

    /// <summary>
    /// 连着的空白
    /// </summary>
    [GeneratedRegex(@"\s+", Options, 1000)]
    private static partial Regex Spaces();

    /// <summary>
    /// 带地址的链接
    /// </summary>
    [GeneratedRegex("""<a\b[^>]*?\bhref\s*=\s*["'](?<url>[^"']+)["'][^>]*>(?<text>.*?)</a\s*>""", Options, 1000)]
    private static partial Regex HtmlLink();

    /// <summary>
    /// 列表项的开头
    /// </summary>
    [GeneratedRegex(@"\s*<li\b[^>]*>\s*", Options, 1000)]
    private static partial Regex ListItem();

    /// <summary>
    /// 换到下一行的标签，连同两边的空白
    /// </summary>
    [GeneratedRegex(@"\s*(?:<br\b[^>]*>|</(?:div|tr)\s*>)\s*", Options, 1000)]
    private static partial Regex LineEnd();

    /// <summary>
    /// 一段结束的标签，连同两边的空白
    /// </summary>
    [GeneratedRegex(@"\s*(?:<hr\b[^>]*>|</(?:p|h[1-6]|ul|ol|blockquote|pre|table)\s*>)\s*", Options, 1000)]
    private static partial Regex BlockEnd();

    /// <summary>
    /// 其余标签
    /// </summary>
    [GeneratedRegex(@"</?[a-z][^>]*>", Options, 1000)]
    private static partial Regex AnyTag();

    /// <summary>
    /// 连着的空行
    /// </summary>
    [GeneratedRegex(@"\n{3,}", Options, 1000)]
    private static partial Regex BlankLines();

    /// <summary>
    /// 会截断链接地址的字符
    /// </summary>
    [GeneratedRegex(@"[ \t\r\n()<>\\]", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex AddressBreaks();

    /// <summary>
    /// Markdown 的图片
    /// </summary>
    [GeneratedRegex(@"!\[(?<text>[^\]\n]{0,500})\]\([^)\n]{0,2000}\)", Options, 1000)]
    private static partial Regex Image();
}
