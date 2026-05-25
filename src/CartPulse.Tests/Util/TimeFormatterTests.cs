using System.Text.RegularExpressions;
using CartPulse.Api.Util;
using CartPulse.Tests.TestHelpers;
using Xunit;

namespace CartPulse.Tests.Util;

public class TimeFormatterTests
{
    [Fact]
    public void Format12Hour_MatchesPattern()
    {
        var fmt = new TimeFormatter(TestConfig.Build());
        var output = fmt.Format12Hour(new DateTime(2024, 6, 1, 14, 35, 9, DateTimeKind.Utc));
        Assert.Matches(new Regex(@"^\d{2}:\d{2}:\d{2}\s(AM|PM)$"), output);
    }

    [Fact]
    public void FormatDateAnd12Hour_PrependsDate()
    {
        var fmt = new TimeFormatter(TestConfig.Build());
        var output = fmt.FormatDateAnd12Hour(new DateTime(2024, 6, 1, 14, 35, 9, DateTimeKind.Utc));
        Assert.StartsWith("2024-06-01 ", output);
        Assert.EndsWith(" PM", output);
    }

    [Fact]
    public void ConvertUtcToServerLocal_TreatsUnspecifiedAsUtc()
    {
        var fmt = new TimeFormatter(TestConfig.Build());
        var local = fmt.ConvertUtcToServerLocal(new DateTime(2024, 1, 1, 10, 0, 0, DateTimeKind.Unspecified));
        Assert.Equal(10, local.Hour); // Server timezone configured to UTC in tests
    }
}
