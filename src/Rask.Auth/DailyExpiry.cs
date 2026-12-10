namespace Rask.Auth;

/// <summary>
/// The next moment a wall-clock time of day comes round in a zone: what <see cref="AuthOptions.ExpireDailyAt" /> ends
/// sessions at.
/// </summary>
internal static class DailyExpiry
{
    /// <summary>The first instant after <paramref name="now" /> at which <paramref name="zone" />'s clock reads <paramref name="at" />.</summary>
    /// <remarks>
    /// A time the clock skips that day (spring forward) is the moment the clock jumps past it; a time it shows twice (fall
    /// back) is the first of the two.
    /// </remarks>
    internal static DateTimeOffset After(DateTimeOffset now, TimeOnly at, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);

        // From yesterday's, for a time the clock shows twice: the day it falls on is skipped as soon as it is past.
        var day = today.AddDays(-1);
        var moment = On(day, at, zone);
        while (moment <= now)
        {
            day = day.AddDays(1);
            moment = On(day, at, zone);
        }

        return moment;
    }

    private static DateTimeOffset On(DateOnly day, TimeOnly at, TimeZoneInfo zone)
    {
        var wall = day.ToDateTime(at, DateTimeKind.Unspecified);

        if (zone.IsAmbiguousTime(wall))
        {
            // The larger offset is the earlier instant: the first time the clock shows it.
            var offset = zone.GetAmbiguousTimeOffsets(wall).Max();
            return new DateTimeOffset(wall, offset);
        }

        // Skipped: the first wall-clock minute after it that exists is where the clock jumped to.
        while (zone.IsInvalidTime(wall))
        {
            wall = wall.AddMinutes(1);
            wall = wall.AddTicks(-(wall.Ticks % TimeSpan.TicksPerMinute));
        }

        return new DateTimeOffset(wall, zone.GetUtcOffset(wall));
    }
}
