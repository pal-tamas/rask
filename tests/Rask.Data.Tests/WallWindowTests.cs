namespace Rask.Data.Tests;

/// <summary>
///     The instants a list's day-and-minute window names on Budapest's wall clock, across both clock changes of 2031: summer
///     time begins on 30 March at 02:00 (the clock jumps to 03:00) and ends on 26 October at 03:00 (back to 02:00).
/// </summary>
public sealed class WallWindowTests
{
    private static readonly TimeZoneInfo Budapest = TimeZoneInfo.FindSystemTimeZoneById("Europe/Budapest");

    private static readonly DateOnly SpringSunday = new(2031, 3, 30), AutumnSunday = new(2031, 10, 26);

    [Fact]
    public void A_window_over_the_repeated_hour_starts_at_its_first_pass_and_ends_after_its_second()
    {
        var (start, end) = WallWindow.Of(AutumnSunday, new TimeOnly(2, 0), AutumnSunday, new TimeOnly(2, 59), Budapest);

        var holds = (Holds(start, end, Utc(2031, 10, 26, 0, 30)), Holds(start, end, Utc(2031, 10, 26, 1, 30)));

        Assert.Equal(Utc(2031, 10, 26, 0, 0), start);
        Assert.Equal(Utc(2031, 10, 26, 2, 0), end);
        Assert.Equal((true, true), holds);
    }

    [Fact]
    public void The_last_minute_ends_on_the_wall_clock_not_a_minute_after_its_instant()
    {
        // 02:59 the first time round is 00:59Z; a minute added to that instant would end the window at 01:00Z, inside the
        // repeated hour, and leave its second pass out.
        var (_, end) = WallWindow.Of(null, null, AutumnSunday, new TimeOnly(2, 59), Budapest);

        var cutAtTheInstant = Utc(2031, 10, 26, 1, 0);

        Assert.NotEqual(cutAtTheInstant, end);
        Assert.Equal(Utc(2031, 10, 26, 2, 0), end);
    }

    [Fact]
    public void A_window_inside_the_repeated_hour_holds_both_of_its_passes()
    {
        var (start, end) = WallWindow.Of(AutumnSunday, new TimeOnly(2, 10), AutumnSunday, new TimeOnly(2, 19), Budapest);

        var held = (start, end);

        Assert.Equal((Utc(2031, 10, 26, 0, 10), Utc(2031, 10, 26, 1, 20)), held);
    }

    [Fact]
    public void The_day_the_clocks_go_back_is_twenty_five_hours_long()
    {
        var (start, end) = WallWindow.Of(AutumnSunday, null, AutumnSunday, null, Budapest);

        var length = end - start;

        Assert.Equal(Utc(2031, 10, 25, 22, 0), start);
        Assert.Equal(TimeSpan.FromHours(25), length);
    }

    [Fact]
    public void The_day_the_clocks_go_forward_is_twenty_three_hours_long()
    {
        var (start, end) = WallWindow.Of(SpringSunday, null, SpringSunday, null, Budapest);

        var length = end - start;

        Assert.Equal(Utc(2031, 3, 29, 23, 0), start);
        Assert.Equal(TimeSpan.FromHours(23), length);
    }

    [Fact]
    public void A_skipped_wall_time_is_the_instant_of_the_jump_so_a_window_inside_the_gap_is_empty()
    {
        var (start, end) = WallWindow.Of(SpringSunday, new TimeOnly(2, 15), SpringSunday, new TimeOnly(2, 45), Budapest);

        var jump = Utc(2031, 3, 30, 1, 0);

        Assert.Equal(jump, start);
        Assert.Equal(jump, end);
    }

    [Fact]
    public void A_window_across_the_gap_holds_what_the_clock_showed_on_either_side()
    {
        var (start, end) = WallWindow.Of(SpringSunday, new TimeOnly(1, 30), SpringSunday, new TimeOnly(3, 29), Budapest);

        var holds = (Holds(start, end, Utc(2031, 3, 30, 0, 30)), Holds(start, end, Utc(2031, 3, 30, 1, 29)), Holds(start, end, Utc(2031, 3, 30, 1, 30)));

        Assert.Equal((true, true, false), holds);
    }

    [Fact]
    public void An_open_side_is_no_bound_and_a_time_is_taken_to_the_minute()
    {
        var (start, end) = WallWindow.Of(new DateOnly(2031, 7, 1), new TimeOnly(6, 0, 45), null, null, Budapest);

        var bounds = (start, end);

        Assert.Equal((Utc(2031, 7, 1, 4, 0), (DateTimeOffset?)null), bounds);
    }

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);

    private static bool Holds(DateTimeOffset? start, DateTimeOffset? end, DateTimeOffset at) => at >= start && at < end;
}
