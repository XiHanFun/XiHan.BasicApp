// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Notification;
using XiHan.BasicApp.Notification.Domain.Entities;
using XiHan.BasicApp.Notification.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证机器人正文的渲染与通知正文转 Markdown
/// </summary>
/// <remarks>
/// 不起宿主；各平台的载荷在 <see cref="BotTests"/> 与 <see cref="TelegramTests"/>
/// </remarks>
public sealed class BotMarkdownTests
{
    [Fact]
    public void AnEmptyValue_CountsAsNoValue_InConditions()
    {
        const string template = "**{{title}}**{{ if link }} [open]({{link}}){{ else }} -{{ end }}\n";
        Assert.Equal("**A** [open](https://example.com)", BotMarkdown.Render(template, NotificationContentFormat.Markdown, [new("title", "A"), new("link", "https://example.com")]).ValueOrThrow());
        Assert.Equal("**A** -", BotMarkdown.Render(template, NotificationContentFormat.Markdown, [new("title", "A"), new("link", "")]).ValueOrThrow());
    }

    [Fact]
    public void TagsInValues_StayText_ButTagsInTheTemplateWork()
        => Assert.Equal("<u>1 <\u200b 2 <\u200bb></u>", BotMarkdown.Render("<u>{{text}}</u>", NotificationContentFormat.Markdown, [new("text", "1 < 2 <b>")]).ValueOrThrow());

    [Fact]
    public void AnHtmlTemplate_BecomesMarkdown_AndTagsInValuesStayText()
        => Assert.Equal("Order 1 <\u200bb>\n\n[open](https://example.com)", BotMarkdown.Render("<p>Order {{no}}</p><p><a href=\"{{link}}\">open</a></p>", NotificationContentFormat.Html, [new("no", "1 <b>"), new("link", "https://example.com")]).ValueOrThrow());

    [Fact]
    public void ABrokenTemplate_IsAnError()
        => Assert.Equal(NotificationErrors.TemplateInvalid, BotMarkdown.Render("{{ if }}", NotificationContentFormat.Markdown, []).Error!.Code);

    [Theory]
    [InlineData(NotificationContentFormat.Text, " a < b\nc ", "a < b\nc")]
    [InlineData(NotificationContentFormat.Markdown, "# Title\n\n![logo](/x.png) **bold**", "# Title\n\nlogo **bold**")]
    [InlineData(NotificationContentFormat.Html, "<p>Hello <strong>all</strong>,</p>\n<ul><li>one</li><li>two</li></ul><p>1 &lt; 2 <a href=\"https://example.com\">more</a><br>end</p><script>x()</script>", "Hello all,\n\n- one\n- two\n\n1 < 2 [more](https://example.com)\nend")]
    [InlineData(NotificationContentFormat.Html, "<p><img src=\"/x.png\"></p>", null)]
    [InlineData(NotificationContentFormat.Text, "  ", null)]
    public void NotificationContent_BecomesMarkdown(NotificationContentFormat format, string content, string? expected)
        => Assert.Equal(expected, BotMarkdown.Of(content, format));
}
