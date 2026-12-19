// Copyright (c) 2021-Present XiHanFun and contributors.
// Licensed under the MIT License. See LICENSE in the project root for license information.

using Microsoft.Extensions.Configuration;
using XiHan.BasicApp.Identity;

namespace XiHan.BasicApp.Integration.Tests;

/// <summary>
/// 验证认证参数的配置节
/// </summary>
/// <remarks>
/// 次数只收正整数：小数会被截成 0，等于把这项防护关掉或让谁都登不上
/// </remarks>
public sealed class IdentityOptionsTests
{
    private static IdentityOptions Read(string key, string? value)
        => IdentityOptions.FromConfiguration(new ConfigurationBuilder().AddInMemoryCollection([new KeyValuePair<string, string?>($"{IdentityOptions.ConfigurationSection}:{key}", value)]).Build());

    [Theory]
    [InlineData("MaxFailedAccessAttempts")]
    [InlineData("LoginThrottleAccountLimit")]
    [InlineData("LoginThrottleIpLimit")]
    [InlineData("TwoFactorTicketMaxFailures")]
    [InlineData("VerificationCodeDailyPerTarget")]
    [InlineData("VerificationCodeDailyPerAddress")]
    [InlineData("VerificationCodeMaxFailures")]
    public void ACount_MustBeAPositiveInteger(string key)
    {
        foreach (var value in new[] { "0.5", "2.9", "0", "-1", "many" })
        {
            var rejected = Assert.Throws<ArgumentException>(() => Read(key, value));
            Assert.Contains(key, rejected.Message, StringComparison.Ordinal);
        }

        Assert.NotNull(Read(key, "3"));
    }

    [Fact]
    public void Counts_AreReadAsWritten_AndDurationsMayStillBeFractions()
    {
        Assert.Equal(3, Read("MaxFailedAccessAttempts", "3").MaxFailedAccessAttempts);
        Assert.Equal(TimeSpan.FromSeconds(30), Read("AccessTokenMinutes", "0.5").AccessTokenLifetime);
    }
}
