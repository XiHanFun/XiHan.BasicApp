// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Runtime.Queries;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证各包共用的小工具
/// </summary>
/// <remarks>
/// 文本整理、生效区间、平台侧判断与筛选值解析：各包不再各写一份，边界由这里守住
/// </remarks>
public sealed class SharedHelpersTests
{
    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData(" \t ", null)]
    [InlineData(" 说明 文字 ", "说明 文字")]
    public void Trimmed_TurnsBlankIntoNull(string? value, string? expected) => Assert.Equal(expected, Texts.Trimmed(value));

    [Fact]
    public void Trimmed_ThenClips_AfterTheWhitespaceIsGone()
    {
        Assert.Equal("abc", Texts.Trimmed("  abcdef ", 3));
        Assert.Null(Texts.Trimmed("     ", 3));
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", "")]
    [InlineData("abc", "abc")]
    [InlineData("abcd", "abc")]
    public void Clip_OnlyCutsWhatIsTooLong(string? value, string? expected) => Assert.Equal(expected, Texts.Clip(value, 3));

    [Fact]
    public void EffectivePeriod_IncludesTheStart_AndExcludesTheEnd()
    {
        var start = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var end = start.AddDays(1);

        Assert.True(EffectivePeriod.Covers(start, end, start));
        Assert.True(EffectivePeriod.Covers(start, end, end.AddTicks(-1)));
        Assert.False(EffectivePeriod.Covers(start, end, end));
        Assert.False(EffectivePeriod.Covers(start, end, start.AddTicks(-1)));
        Assert.True(EffectivePeriod.Covers(null, null, start));
        Assert.True(EffectivePeriod.Covers(null, end, start));
        Assert.True(EffectivePeriod.Covers(start, null, end));
    }

    [Fact]
    public void IsPlatform_OnlyMatchesThePlatformOwner()
    {
        Assert.True(TenantIds.IsPlatform(TenantIds.Platform));
        Assert.False(TenantIds.IsPlatform("acme"));
        Assert.False(TenantIds.IsPlatform(null));
    }

    [Fact]
    public void FilterTimes_ReadsUtcByDefault_AndRejectsOtherText()
    {
        var expected = new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero);

        Assert.Equal(expected, FilterTimes.Of("2026-03-01T08:00:00"));
        Assert.Equal(expected, FilterTimes.Of("2026-03-01T16:00:00+08:00"));
        Assert.Null(FilterTimes.Of("昨天"));
        Assert.Null(FilterTimes.Of(null));
    }

    [Theory]
    [InlineData("Monday", DayOfWeek.Monday)]
    [InlineData("monday", DayOfWeek.Monday)]
    [InlineData("Monday,Friday", null)]
    [InlineData("1", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void FilterEnums_One_TakesExactlyOneName(string? value, DayOfWeek? expected) => Assert.Equal(expected, FilterEnums.One<DayOfWeek>(value));
}
