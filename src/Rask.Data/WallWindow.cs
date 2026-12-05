namespace Rask.Data;

/// <summary>
///     The stretch of time a list's day-and-minute filter names on the wall clock of a zone, as the two UTC instants a
///     query compares a moment with: from the first instant the clock shows the start, up to — not including — the first
///     instant it has shown the whole of the last day or minute for the last time.
/// </summary>
/// <remarks>
///     <para>
///         The end is worked out on the wall clock and only then made an instant: the last minute's end is the wall time
///         one minute on, so <c>02:59</c> ends at the wall clock's <c>03:00</c>, never at the instant of <c>02:59</c> plus a
///         minute (which, on the night the clocks go back, falls inside the repeated hour and cuts its second pass off).
///     </para>
///     <para>
///         Twice a year a wall time is not one instant. A wall time the clock shows twice (the hour gained in autumn) starts
///         a window at its FIRST pass and ends one at its SECOND, so a window over the repeated hour holds both of its
///         passes. A wall time the clock skips (the hour lost in spring) is the instant of the jump, where the clock reaches
///         the first time after it: the window holds exactly what the clock showed inside it.
///     </para>
/// </remarks>
internal static class WallWindow
{
    /// <summary>The instants a window from <paramref name="from" /> to <paramref name="to" /> starts and ends at.</summary>
    /// <param name="from">The first day, or null for no start.</param>
    /// <param name="fromTime">The time of day the first day starts at, to the minute; its midnight when null.</param>
    /// <param name="to">The last day, included, or null for no end.</param>
    /// <param name="toTime">The last minute of the last day, included; the whole day when null.</param>
    /// <param name="zone">The zone whose wall clock the days and times are on.</param>
    /// <returns>The first instant in the window, and the first instant past it; null for an open side.</returns>
    internal static (DateTimeOffset? Start, DateTimeOffset? End) Of(
        DateOnly? from, TimeOnly? fromTime, DateOnly? to, TimeOnly? toTime, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        DateTimeOffset? start = from is { } first ? Earliest(first.ToDateTime(ToTheMinute(fromTime ?? TimeOnly.MinValue)), zone) : null;
        DateTimeOffset? end = to is { } last ? Past(last, toTime, zone) : null;
        return (start, end);
    }

    // The wall time just past the window, made the instant the clock reaches it for the last time.
    private static DateTimeOffset? Past(DateOnly last, TimeOnly? time, TimeZoneInfo zone)
    {
        if (time is { } minute)
        {
            return Latest(last.ToDateTime(ToTheMinute(minute)).AddMinutes(1), zone);
        }

        return last == DateOnly.MaxValue ? null : Latest(last.AddDays(1).ToDateTime(TimeOnly.MinValue), zone);
    }

    private static TimeOnly ToTheMinute(TimeOnly time) => new(time.Hour, time.Minute);

    // The first instant the clock shows `wall`: the first pass of a repeated time, the jump for a skipped one.
    private static DateTimeOffset Earliest(DateTime wall, TimeZoneInfo zone)
    {
        if (zone.IsAmbiguousTime(wall))
        {
            return Instant(wall, zone.GetAmbiguousTimeOffsets(wall).Max());
        }

        return zone.IsInvalidTime(wall) ? TheJumpOver(wall, zone) : Instant(wall, zone);
    }

    // The last instant the clock shows `wall`: the second pass of a repeated time, the jump for a skipped one.
    private static DateTimeOffset Latest(DateTime wall, TimeZoneInfo zone)
    {
        if (zone.IsAmbiguousTime(wall))
        {
            return Instant(wall, zone.GetAmbiguousTimeOffsets(wall).Min());
        }

        return zone.IsInvalidTime(wall) ? TheJumpOver(wall, zone) : Instant(wall, zone);
    }

    private static DateTimeOffset Instant(DateTime wall, TimeSpan offset) =>
        new(DateTime.SpecifyKind(wall - offset, DateTimeKind.Utc), TimeSpan.Zero);

    // A wall time the clock shows once.
    private static DateTimeOffset Instant(DateTime wall, TimeZoneInfo zone) =>
        new(TimeZoneInfo.ConvertTimeToUtc(wall, zone), TimeSpan.Zero);

    // The instant the clock jumps over `wall`, a time it skips: the first instant it shows `wall` or later. Found by halving
    // the stretch between the instant `wall` names at the offset after the jump (the clock still short of it) and at the
    // offset before it (the clock past it) — no zone in use skips more than a few hours, so six on either side are outside.
    private static DateTimeOffset TheJumpOver(DateTime wall, TimeZoneInfo zone)
    {
        var before = zone.GetUtcOffset(wall.AddHours(-6));
        var after = zone.GetUtcOffset(wall.AddHours(6));
        var shortOf = DateTime.SpecifyKind(wall - (before > after ? before : after), DateTimeKind.Utc);
        var past = DateTime.SpecifyKind(wall - (before > after ? after : before), DateTimeKind.Utc);
        while ((past - shortOf).Ticks > 1)
        {
            var middle = shortOf.AddTicks((past - shortOf).Ticks / 2);
            if (TimeZoneInfo.ConvertTimeFromUtc(middle, zone) >= wall)
            {
                past = middle;
            }
            else
            {
                shortOf = middle;
            }
        }

        return new DateTimeOffset(past, TimeSpan.Zero);
    }
}
