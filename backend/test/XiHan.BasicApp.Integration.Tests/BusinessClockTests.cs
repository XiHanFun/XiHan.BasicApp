// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using XiHan.BasicApp.Contracts.Settings;
using XiHan.BasicApp.Identity.Infrastructure;
using XiHan.BasicApp.Integration.Tests.Infrastructure;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证业务时钟
/// </summary>
/// <remarks>
/// 业务日按系统参数 <c>settings.business-time-zone</c> 切：没设即 UTC，平台设、租户可覆盖，认不出的时区保存即拒绝；验证码的每日上限到业务日的零点清零
/// </remarks>
public sealed class BusinessClockTests : IDisposable
{
    private const string Key = "settings.business-time-zone";

    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public void BusinessDay_StartsAtLocalMidnight_AndADaylightSavingDayIsShorter()
    {
        var shanghai = BusinessDay.Of(new DateTimeOffset(2026, 10, 28, 16, 30, 0, TimeSpan.Zero), TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai"));
        Assert.Equal(new DateOnly(2026, 10, 29), shanghai.Date);
        Assert.Equal(new DateTimeOffset(2026, 10, 28, 16, 0, 0, TimeSpan.Zero), shanghai.Start);
        Assert.Equal(new DateTimeOffset(2026, 10, 29, 16, 0, 0, TimeSpan.Zero), shanghai.End);

        // 纽约 2026-03-08 拨快一小时：这一天只有 23 小时
        var spring = BusinessDay.Of(new DateTimeOffset(2026, 3, 8, 17, 0, 0, TimeSpan.Zero), TimeZoneInfo.FindSystemTimeZoneById("America/New_York"));
        Assert.Equal(new DateOnly(2026, 3, 8), spring.Date);
        Assert.Equal(TimeSpan.FromHours(23), spring.End - spring.Start);
    }

    [Fact]
    public async Task BusinessDay_FollowsThePlatformZone_AndATenantOverride()
    {
        var (server, platform, tenant) = await SettingsTestHost.StartAsync(_database.ConnectionString);
        await using var running = server;
        var instant = new DateTimeOffset(2026, 10, 28, 16, 30, 0, TimeSpan.Zero);
        Task<BusinessDay> DayAsync(string? tenantId)
            => SettingsTestHost.InvokeAsync(server, tenantId, async ctx => (await ctx.Services.GetRequiredService<IBusinessClock>().DayOfAsync(instant, ctx)).ValueOrThrow());

        // 没设即 UTC
        Assert.Equal((new DateOnly(2026, 10, 28), "UTC"), ((await DayAsync(null)).Date, (await DayAsync(null)).TimeZone));

        // 认不出的时区保存即拒绝；平台设成上海，UTC 16:30 已是第二天，租户跟着平台
        var (rejected, _) = await SettingsTestHost.SetBuiltInConfigAsync(server, platform, Key, "Mars/Olympus");
        Assert.Equal(HttpStatusCode.BadRequest, rejected);
        var (saved, savedBody) = await SettingsTestHost.SetBuiltInConfigAsync(server, platform, Key, "Asia/Shanghai");
        Assert.True(saved == HttpStatusCode.OK, savedBody.ToString());
        Assert.Equal(new DateOnly(2026, 10, 29), (await DayAsync(null)).Date);
        Assert.Equal(new DateOnly(2026, 10, 29), (await DayAsync("contoso")).Date);

        // 租户改成纽约：只影响这个租户
        var (overridden, overriddenBody) = await server.SendAsync(BasicAppTestServer.Request(HttpMethod.Post, "/api/configs", """{"key":"settings.business-time-zone","name":"Business time zone","value":"America/New_York"}""", tenant));
        Assert.True(overridden.StatusCode == HttpStatusCode.Created, overriddenBody.ToString());
        var newYork = await DayAsync("contoso");
        Assert.Equal((new DateOnly(2026, 10, 28), new DateTimeOffset(2026, 10, 29, 4, 0, 0, TimeSpan.Zero)), (newYork.Date, newYork.End));
        Assert.Equal(new DateOnly(2026, 10, 29), (await DayAsync(null)).Date);
    }

    [Fact]
    public async Task DailyCodeLimit_ResetsAtTheBusinessMidnight_NotTheUtcOne()
    {
        var clock = new ManualClock(new DateTimeOffset(2026, 10, 28, 15, 30, 0, TimeSpan.Zero));
        await using var server = await BasicAppTestServer.StartAsync(_database.ConnectionString, configure: builder =>
        {
            builder.Services.AddSingleton<TimeProvider>(clock);
            builder.Configuration.AddInMemoryCollection([new("BasicApp:Auth:VerificationCodeDailyPerTarget", "2")]);
        });
        var codes = server.Services.GetRequiredService<VerificationCodes>();
        var shanghai = TimeZoneInfo.FindSystemTimeZoneById("Asia/Shanghai");

        // 上海 23:30：同一个目标两次用完当天的额度（不同用途不受发码间隔限制）
        var today = BusinessDay.Of(clock.GetUtcNow(), shanghai);
        Assert.True((await codes.IssueAsync("a", "s", "ann@acme.test", string.Empty, null, today, CancellationToken.None)).IsSuccess);
        Assert.True((await codes.IssueAsync("b", "s", "ann@acme.test", string.Empty, null, today, CancellationToken.None)).IsSuccess);
        Assert.Equal("IDENTITY_UNAVAILABLE_003", (await codes.IssueAsync("c", "s", "ann@acme.test", string.Empty, null, today, CancellationToken.None)).Error?.Code);

        // 过了上海的零点（UTC 还是同一天）：额度重新计
        clock.Set(new DateTimeOffset(2026, 10, 28, 16, 30, 0, TimeSpan.Zero));
        var tomorrow = BusinessDay.Of(clock.GetUtcNow(), shanghai);
        Assert.Equal(new DateOnly(2026, 10, 29), tomorrow.Date);
        Assert.True((await codes.IssueAsync("d", "s", "ann@acme.test", string.Empty, null, tomorrow, CancellationToken.None)).IsSuccess);
    }
}
