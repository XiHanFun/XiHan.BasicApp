// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts.Notification;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证往机器人消息里填的文字
/// </summary>
public sealed class BotTextTests
{
    [Theory]
    [InlineData("-5582494211", "`-5582494211`")]
    [InlineData(" a\nb ", "`a b`")]
    [InlineData("a`b", "`` a`b ``")]
    [InlineData("``x``", "``` ``x`` ```")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Code_WrapsTheValue_InEnoughBackticks(string? value, string expected) => Assert.Equal(expected, BotText.Code(value));

    [Theory]
    [InlineData("Ann Lee", "Ann Lee")]
    [InlineData("a_b*c", "a\\_b\\*c")]
    [InlineData("<b>[x](y)", "\\<b\\>\\[x\\](y)")]
    [InlineData(null, "")]
    public void Escape_KeepsMarkdownMarks_AsPlainText(string? value, string expected) => Assert.Equal(expected, BotText.Escape(value));
}
