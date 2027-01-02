using Rask.Core.Routing;
using Rask.Core.Tests.Values;
using Rask.Values;

namespace Rask.Core.Tests.Routing;

/// <summary>Days and times in the address, ISO 8601's as the browser's own fields write them, a range as its interval: read and written.</summary>
public class DateRangeRouteValueTests
{
    [Fact]
    public void A_range_is_written_as_two_ISO_days_and_a_slash()
    {
        var written = RouteValueFormatter.Format(new DateRange(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));

        Assert.Equal("2026-11-01/2026-11-30", written);
    }

    public static TheoryData<object, string> Moments => new()
    {
        { new DateOnly(2026, 3, 5), "2026-03-05" },
        { new DateTime(2026, 3, 5, 9, 30, 0, DateTimeKind.Unspecified), "2026-03-05T09:30:00" },
        { new DateTimeOffset(2026, 3, 5, 9, 30, 0, TimeSpan.FromHours(1)), "2026-03-05T09:30:00+01:00" },
        { new TimeOnly(9, 30), "09:30" },
        { new TimeOnly(9, 30, 15), "09:30:15" },
    };

    [Theory]
    [MemberData(nameof(Moments))]
    public void A_day_and_a_time_are_written_as_ISO_and_read_back(object value, string text)
    {
        var written = RouteValueFormatter.Format(value);

        Assert.Equal(text, Uri.UnescapeDataString(written));
        Assert.True(RouteValueParser.TryParse(value.GetType(), text, out var read));
        Assert.Equal(value, read);
    }

    [Fact]
    public void Two_ISO_days_and_a_slash_are_read_as_the_range()
    {
        var ok = RouteValueParser.TryParse(typeof(DateRange), "2026-11-01/2026-11-30", out var read);

        Assert.True(ok);
        Assert.Equal(new DateRange(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), read);
    }

    [Theory]
    [InlineData("2026-11-30/2026-11-01")]
    [InlineData("2026-11-01")]
    [InlineData("2026-13-01/2026-11-30")]
    [InlineData("01/11/2026")]
    [InlineData("")]
    public void A_backwards_or_unreadable_range_is_not_read(string raw)
    {
        var ok = RouteValueParser.TryParse(typeof(DateRange), raw, out var read);

        Assert.False(ok);
        Assert.Null(read);
    }

    [Fact]
    public void A_derived_range_is_read_through_its_own_rules()
    {
        var quarter = RouteValueParser.TryParse(typeof(ReturnPeriod), "2026-10-01/2026-12-31", out var read);
        var refused = RouteValueParser.TryParse(typeof(ReturnPeriod), "2026-10-01/2026-10-15", out _);

        Assert.True(quarter);
        Assert.IsType<ReturnPeriod>(read);
        Assert.False(refused);
    }
}
