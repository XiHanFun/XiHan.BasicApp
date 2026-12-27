// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 模板文件里的一份模板
/// </summary>
/// <param name="Subject">主题；没写为空</param>
/// <param name="Content">正文</param>
public sealed record TemplateText(string? Subject, string Content);

/// <summary>
/// 读随程序发布的模板文件
/// </summary>
/// <remarks>
/// 一份文件写多份模板，每份以独占一行的 <c>&lt;!-- 模板编码 --&gt;</c> 开头；邮件的主题写在编码的下一行，<c>&lt;title&gt;主题&lt;/title&gt;</c>
/// </remarks>
public static class TemplateFiles
{
    private const string MarkerStart = "<!-- ";
    private const string MarkerEnd = " -->";
    private const string SubjectStart = "<title>";
    private const string SubjectEnd = "</title>";

    /// <summary>
    /// 读一份嵌入的模板文件
    /// </summary>
    /// <param name="anchor">文件所在程序集里的任意类型</param>
    /// <param name="resource">嵌入资源名，如 <c>MessageTemplates/email.html</c></param>
    /// <returns>编码到模板</returns>
    /// <exception cref="InvalidOperationException">没有这份文件，或内容写得不对</exception>
    public static IReadOnlyDictionary<string, TemplateText> Read(Type anchor, string resource)
    {
        ArgumentNullException.ThrowIfNull(anchor);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        using var stream = anchor.Assembly.GetManifestResourceStream(resource) ?? throw new InvalidOperationException($"Template file '{resource}' is not embedded in '{anchor.Assembly.GetName().Name}'.");
        using var reader = new StreamReader(stream);
        return Parse(resource, reader.ReadToEnd()).ToDictionary(static s => s.Key, static s => TextOf(s.Value), StringComparer.Ordinal);
    }

    /// <summary>
    /// 把一份模板文件拆成各段
    /// </summary>
    /// <param name="name">文件名，只用在错误信息里</param>
    /// <param name="file">文件内容</param>
    /// <returns>编码到这一段的文字，去掉首尾的空行</returns>
    /// <exception cref="InvalidOperationException">第一个编码前有文字，或某一段是空的、语法写错、写重了</exception>
    internal static Dictionary<string, string> Parse(string name, string file)
    {
        var sections = new Dictionary<string, string>(StringComparer.Ordinal);
        string? code = null;
        var lines = new List<string>();
        foreach (var line in file.ReplaceLineEndings("\n").Split('\n'))
        {
            // 独占一行的编码：收下前一段，开始新的一段
            if (line.StartsWith(MarkerStart, StringComparison.Ordinal) && line.TrimEnd().EndsWith(MarkerEnd, StringComparison.Ordinal))
            {
                Close();
                code = line.TrimEnd()[MarkerStart.Length..^MarkerEnd.Length].Trim();
                continue;
            }

            lines.Add(line);
        }

        Close();
        return sections;

        // 收下刚读完的一段：第一段之前不能有文字，一段不能为空、语法不能错、不能写重
        void Close()
        {
            var content = string.Join('\n', lines).Trim('\n');
            lines.Clear();
            if (code is null)
            {
                if (!string.IsNullOrWhiteSpace(content))
                {
                    throw new InvalidOperationException($"Template file '{name}' has text before the first code.");
                }

                return;
            }

            var error = string.IsNullOrWhiteSpace(content) ? "it is empty" : TemplateRenderer.SyntaxError(content);
            if (error is not null || !sections.TryAdd(code, content))
            {
                throw new InvalidOperationException($"Template '{code}' in '{name}' is invalid: {error ?? "it is written twice"}.");
            }
        }
    }

    /// <summary>
    /// 把一段分成主题与正文
    /// </summary>
    /// <param name="section">一段的文字</param>
    /// <returns>模板；第一行不是主题的，整段都是正文</returns>
    private static TemplateText TextOf(string section)
    {
        var end = section.IndexOf('\n', StringComparison.Ordinal);
        var first = (end < 0 ? section : section[..end]).TrimEnd();
        return end > 0 && first.StartsWith(SubjectStart, StringComparison.Ordinal) && first.EndsWith(SubjectEnd, StringComparison.Ordinal)
            ? new TemplateText(first[SubjectStart.Length..^SubjectEnd.Length], section[end..].Trim('\n'))
            : new TemplateText(null, section);
    }
}
