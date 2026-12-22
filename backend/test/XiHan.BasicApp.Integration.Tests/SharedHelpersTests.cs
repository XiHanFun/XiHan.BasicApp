// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Runtime.MultiTenancy;
using XiHan.BasicApp.Runtime.Queries;
using XiHan.Framework.Kernel.Hosting;
using XiHan.Framework.Primitives;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证各包共用的小工具
/// </summary>
/// <remarks>
/// 文本整理、生效区间、平台侧判断、筛选值解析、保留天数与「先租户后平台」的取法：各包不再各写一份，边界由这里守住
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

    [Theory]
    [InlineData(null, 30)]
    [InlineData("1", 1)]
    [InlineData("3650", 3650)]
    [InlineData("0", null)]
    [InlineData("3651", null)]
    [InlineData("-7", null)]
    [InlineData("7.5", null)]
    [InlineData("三十", null)]
    public async Task RetentionDays_FallsBackWhenNotSet_AndRejectsWhatIsOutOfRange(string? value, int? expected)
    {
        var read = await ReadRetentionAsync(new FixedConfig(value is null ? Maybe.None<string>() : Maybe.Some(value)));

        if (expected is { } days)
        {
            Assert.True(read.TryGetValue(out var got));
            Assert.Equal(days, got);
        }
        else
        {
            Assert.Equal(("TEST_VALIDATION_001", value), (read.Error?.Code, read.Error?.Details?["value"]));
        }
    }

    [Fact]
    public async Task RetentionDays_UsesTheFallbackWithoutSettings_AndPassesReadFailuresOn()
    {
        Assert.True((await ReadRetentionAsync(null)).TryGetValue(out var days) && days == 30);
        // 密文解不开这类读取失败不当成没填：照缺省天数删掉的补不回来
        Assert.Equal("TEST_UNAVAILABLE_001", (await ReadRetentionAsync(new FixedConfig(Error.Unavailable("TEST_UNAVAILABLE_001", "test.unreadable")))).Error?.Code);
    }

    /// <summary>
    /// 两侧各有没有、平台的开不开放、看哪几侧的组合
    /// </summary>
    /// <remarks>
    /// 期望值是取到的那一份所在的侧，取不到为空
    /// </remarks>
    [Theory]
    [InlineData("acme", true, true, true, true, true, "acme")]
    [InlineData("acme", true, true, false, true, true, "platform")]
    [InlineData("acme", true, true, false, true, false, null)]
    [InlineData("acme", true, true, false, false, true, null)]
    [InlineData("acme", true, false, false, true, true, null)]
    [InlineData("acme", false, true, true, true, true, "platform")]
    [InlineData("platform", true, true, false, true, false, "platform")]
    [InlineData("platform", true, true, false, false, true, null)]
    public async Task OwnOrPlatform_PrefersTheTenantsOwn_ThenWhatThePlatformOpens(string side, bool own, bool platform, bool hasOwn, bool hasPlatform, bool open, string? expected)
    {
        var (found, isOwn) = await OwnOrPlatform.FindAsync(
            side,
            own,
            platform,
            owner => ValueTask.FromResult((TenantIds.IsPlatform(owner) ? hasPlatform : hasOwn) ? owner : null),
            _ => open);

        Assert.Equal((expected, expected == "acme"), (found, isOwn));
    }

    /// <summary>
    /// 按缺省 30 天读一次保留天数
    /// </summary>
    private static async Task<Result<int>> ReadRetentionAsync(IConfigValueReader? reader)
    {
        await using var services = new ServiceCollection().BuildServiceProvider();
        var context = App.CreateContext(services, new InvocationContextOptions(), TestContext.Current.CancellationToken);
        return await RetentionDays.ReadAsync(reader, "test.retention-days", 30, static value => Error.Validation("TEST_VALIDATION_001", "test.invalid", MessageArguments.Of(("value", value))), context);
    }

    /// <summary>
    /// 总是给出同一个结果的参数读取
    /// </summary>
    private sealed class FixedConfig(Result<Maybe<string>> value) : IConfigValueReader
    {
        public ValueTask<Result<Maybe<string>>> GetAsync(string key, InvocationContext context) => ValueTask.FromResult(value);
    }
}
