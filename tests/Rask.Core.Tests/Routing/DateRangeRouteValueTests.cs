using Rask.Core.Routing;
using Rask.Core.Tests.Values;
using Rask.Values;

namespace Rask.Core.Tests.Routing;

/// <summary>A range of days in the address: ISO 8601's interval, <c>?days=2026-11-01/2026-11-30</c>, read and written.</summary>
public class DateRangeRouteValueTests
{
    [Fact]
    public void A_range_is_written_as_two_ISO_days_and_a_slash()
    {
        var written = RouteValueFormatter.Format(new DateRange(new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)));

        Assert.Equal("2026-11-01/2026-11-30", written);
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
