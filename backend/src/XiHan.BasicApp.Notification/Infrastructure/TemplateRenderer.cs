// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Collections;
using System.Net;
using Scriban;
using Scriban.Parsing;
using Scriban.Runtime;
using Scriban.Syntax;
using XiHan.BasicApp.Runtime.Templates;

namespace XiHan.BasicApp.Notification.Infrastructure;

/// <summary>
/// 消息模板的渲染（Scriban）
/// </summary>
/// <remarks>
/// 变量写成双花括号包住的变量名
/// 不给模板加载器（不能引入别的文件），循环与递归设上限，语法树限深（<see cref="TemplateLimits"/>），一次渲染最多 5 秒；HTML 模板里的参数值先做 HTML 编码，参数里的尖括号不会变成标签
/// </remarks>
public static class TemplateRenderer
{
    /// <summary>
    /// 变量的值从这里开始（Unicode 私有区的字符，正文里用不到）
    /// </summary>
    internal const char ValueStart = '\uE000';

    /// <summary>
    /// 变量的值到这里结束
    /// </summary>
    internal const char ValueEnd = '\uE001';

    private const int LoopLimit = 1000;
    private const int RecursiveLimit = 20;
    private const string TooDeep = "The template is nested too deeply.";
    private static readonly TimeSpan _renderTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _regexTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>
    /// 检查模板语法
    /// </summary>
    /// <param name="source">模板源文</param>
    /// <returns>语法有错返回全部错误的文字，嵌套太深返回那一条，没错返回空</returns>
    public static string? SyntaxError(string? source)
    {
        var template = Template.Parse(source ?? string.Empty);
        if (template.HasErrors)
        {
            return string.Join("; ", template.Messages.Select(static m => m.ToString()));
        }

        // 语法没错还要看嵌套深度：太深的渲染时会撑爆线程栈
        return TemplateLimits.IsTooDeep(template) ? TooDeep : null;
    }

    /// <summary>
    /// 渲染
    /// </summary>
    /// <param name="source">模板源文</param>
    /// <param name="parameters">参数</param>
    /// <param name="html">是否 HTML 模板（参数值先编码）</param>
    /// <param name="output">渲染结果</param>
    /// <param name="error">失败原因</param>
    /// <returns>是否成功</returns>
    public static bool TryRender(string? source, IReadOnlyList<KeyValuePair<string, string?>> parameters, bool html, out string output, out string? error)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        // HTML 模板的值先编码，参数里带的标签不会生效
        var model = new ScriptObject();
        foreach (var (name, value) in parameters)
        {
            model.SetValue(name, html && value is not null ? WebUtility.HtmlEncode(value) : value, readOnly: false);
        }

        return TryRender(source, new TemplateContext(), model, out output, out error);
    }

    /// <summary>
    /// 渲染，变量的值两头加上记号
    /// </summary>
    /// <remarks>
    /// 记号让后面分得清哪些字来自变量、哪些是模板自己写的（<see cref="BotMarkdown.RenderLiteral"/>）；条件与循环看到的仍是原值
    /// </remarks>
    /// <param name="source">模板源文</param>
    /// <param name="values">变量；空串与没给一样算没有值</param>
    /// <param name="html">是否 HTML 模板（变量的值先编码）</param>
    /// <param name="output">渲染结果，变量的值在 <see cref="ValueStart"/> 与 <see cref="ValueEnd"/> 之间</param>
    /// <param name="error">失败原因</param>
    /// <returns>是否成功</returns>
    internal static bool TryRenderMarked(string? source, IReadOnlyDictionary<string, object?> values, bool html, out string output, out string? error)
        => TryRender(source, new MarkingContext(html), ModelOf(values), out output, out error);

    /// <summary>
    /// 把变量转成模板语言的对象
    /// </summary>
    /// <param name="values">变量</param>
    /// <returns>模板语言的对象</returns>
    private static ScriptObject ModelOf(IReadOnlyDictionary<string, object?> values)
    {
        var model = new ScriptObject();
        foreach (var (name, value) in values)
        {
            model.SetValue(name, ValueOf(value), readOnly: false);
        }

        return model;
    }

    /// <summary>
    /// 把一个值转成模板语言认的样子
    /// </summary>
    /// <param name="value">值</param>
    /// <returns>空串换成空值，用「if 变量」就能判断有没有；文字里混进来的记号去掉；列表逐项转换</returns>
    private static object? ValueOf(object? value) => value switch
    {
        string text => text.Replace(ValueStart.ToString(), string.Empty, StringComparison.Ordinal).Replace(ValueEnd.ToString(), string.Empty, StringComparison.Ordinal) is { Length: > 0 } kept ? kept : null,
        BotMarkup markup => markup.Text.Length > 0 ? markup : null,
        IReadOnlyDictionary<string, object?> item => ModelOf(item),
        IEnumerable items => new ScriptArray(items.Cast<object?>().Select(ValueOf)),
        _ => value,
    };

    /// <summary>
    /// 解析并渲染
    /// </summary>
    /// <param name="source">模板源文</param>
    /// <param name="context">渲染上下文，方法里补上各项上限</param>
    /// <param name="model">变量</param>
    /// <param name="output">渲染结果</param>
    /// <param name="error">失败原因</param>
    /// <returns>是否成功</returns>
    private static bool TryRender(string? source, TemplateContext context, ScriptObject model, out string output, out string? error)
    {
        output = string.Empty;
        var template = Template.Parse(source ?? string.Empty);
        // 语法有错或嵌套太深的不渲染，把原因交回去
        if (template.HasErrors)
        {
            error = string.Join("; ", template.Messages.Select(static m => m.ToString()));
            return false;
        }

        if (TemplateLimits.IsTooDeep(template))
        {
            error = TooDeep;
            return false;
        }

        // 总时长、循环、递归与正则都设上限，写坏的模板拖不住发送；模板里用了没给的变量按空处理
        using var timeout = new CancellationTokenSource(_renderTimeout);
        context.LoopLimit = LoopLimit;
        context.RecursiveLimit = RecursiveLimit;
        context.StrictVariables = false;
        context.RegexTimeOut = _regexTimeout;
        context.CancellationToken = timeout.Token;
        context.PushGlobal(model);
        try
        {
            output = template.Render(context);
            error = null;
            return true;
        }
        catch (ScriptRuntimeException exception)
        {
            error = exception.Message;
            return false;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            error = "The template took too long to render.";
            return false;
        }
    }

    /// <summary>
    /// 输出变量时两头加记号的渲染上下文
    /// </summary>
    /// <param name="html">是否 HTML 模板（变量的值先编码）</param>
    private sealed class MarkingContext(bool html) : TemplateContext
    {
        /// <inheritdoc />
        public override TemplateContext Write(SourceSpan span, object? textAsObject)
        {
            var text = textAsObject is null ? string.Empty : ObjectToString(textAsObject) ?? string.Empty;
            if (text.Length == 0)
            {
                return this;
            }

            // 已经是 Markdown 的不加记号；用 capture 攒出来的一段，里面的变量各自加过了，也不再加
            var ready = textAsObject is BotMarkup || text.Contains(ValueStart);
            var encoded = html && !text.Contains(ValueStart) ? WebUtility.HtmlEncode(text) : text;
            return Write(ready ? encoded : $"{ValueStart}{encoded}{ValueEnd}");
        }
    }
}
