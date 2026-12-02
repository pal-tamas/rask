namespace Rask;

/// <summary>
///     The clock <c>3.Days.Ago</c> and <c>2.Hours.FromNow</c> read: a test's frozen clock when one is in
///     scope, else the app's <see cref="TimeProvider" />, else the system clock.
/// </summary>
/// <remarks>
///     The override is per async flow, so parallel tests that each freeze time never see each other's.
/// </remarks>
internal static class AmbientClock
{
    private static readonly AsyncLocal<TimeProvider?> Override = new();
    private static readonly AsyncLocal<TimeZoneInfo?> ZoneOverride = new();
    private static readonly AsyncLocal<StoredTimes?> StoredTimesOverride = new();

    /// <summary>The app-wide clock, which a host sets from its registered <see cref="TimeProvider" />.</summary>
    internal static TimeProvider Default { get; set; } = TimeProvider.System;

    /// <summary>The app's wall-clock zone, as its host was told it (<c>AddRask(timeZone: …)</c>); null when it was not.</summary>
    internal static TimeZoneInfo? ConfiguredZone { get; set; }

    /// <summary>
    ///     How the app's database keeps its moments, as its host was told it (<c>AddRask(storedTimes: …)</c>): what a
    ///     context's model reads as it is built.
    /// </summary>
    internal static StoredTimes ConfiguredStoredTimes { get; set; }

    /// <summary>
    ///     Whether something said how the app's database keeps moments (<see cref="Configure(StoredTimes, string)" />), rather
    ///     than leaving it at the UTC instant no one chose: what an app's tests adopt only where nothing did.
    /// </summary>
    internal static bool StoredTimesConfigured { get; private set; }

    /// <summary>How the database keeps moments in this async flow: a test's choice, else the app's.</summary>
    internal static StoredTimes StoredTimes => StoredTimesOverride.Value ?? ConfiguredStoredTimes;

    internal static TimeProvider Current => Override.Value ?? Default;

    internal static DateTimeOffset Now => Current.GetUtcNow();

    /// <summary>
    ///     The zone the wall clock shows: a test's, else the app's configured one, else the clock's own local zone —
    ///     the machine's (or the browser's), unless a test's <see cref="TimeProvider" /> says another.
    /// </summary>
    internal static TimeZoneInfo Zone => ZoneOverride.Value ?? ConfiguredZone ?? Current.LocalTimeZone;

    /// <summary>
    ///     The zone someone NAMED — a test's, else the app's configured one — or null where only the machine's is left:
    ///     what a migration fixes into itself, which must never be the zone of the machine that happens to add it.
    /// </summary>
    internal static TimeZoneInfo? NamedZone => ZoneOverride.Value ?? ConfiguredZone;

    /// <summary>Uses <paramref name="clock" /> in this async flow until the returned scope is disposed.</summary>
    internal static IDisposable Use(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var previous = Override.Value;
        Override.Value = clock;
        return new Scope(() => Override.Value = previous);
    }

    /// <summary>Shows the wall clock in <paramref name="zone" /> in this async flow until the returned scope is disposed.</summary>
    internal static IDisposable UseZone(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var previous = ZoneOverride.Value;
        ZoneOverride.Value = zone;
        return new Scope(() => ZoneOverride.Value = previous);
    }

    /// <summary>
    ///     Keeps moments as <paramref name="stored" /> says in this async flow until the returned scope is disposed: a
    ///     test's, for a model it builds there (EF Core keeps one model per context type, so a test of each choice has a
    ///     context type of its own).
    /// </summary>
    internal static IDisposable UseStoredTimes(StoredTimes stored)
    {
        var previous = StoredTimesOverride.Value;
        StoredTimesOverride.Value = stored;
        return new Scope(() => StoredTimesOverride.Value = previous);
    }

    /// <summary>
    ///     Makes <paramref name="stored" /> how the app's database keeps moments — what a host does with
    ///     <c>AddRask(storedTimes: …)</c>. <see cref="StoredTimes.Local" /> keeps the wall clock of a zone, so it needs one
    ///     named; the machine's own is never guessed.
    /// </summary>
    /// <param name="stored">How the database keeps moments.</param>
    /// <param name="call">The call that chose it, as the app wrote it, for the error.</param>
    /// <exception cref="ArgumentException"><see cref="StoredTimes.Local" /> with no zone named.</exception>
    internal static void Configure(StoredTimes stored, string call)
    {
        if (stored == StoredTimes.Local && ConfiguredZone is null)
        {
            throw new ArgumentException(
                $"{call} keeps moments as the wall clock of the app's zone, and the app names no zone: this machine's own "
                + "is not the app's to guess. Name it beside it — AddRask(timeZone: \"Europe/Budapest\", storedTimes: "
                + "StoredTimes.Local), or c.TimeZone on a RaskApp.", nameof(stored));
        }

        ConfiguredStoredTimes = stored;
        StoredTimesConfigured = true;
    }

    /// <summary>
    ///     Makes <paramref name="timeZone" /> the app's wall-clock zone — what a host does with <c>AddRask(timeZone: …)</c>.
    /// </summary>
    /// <param name="timeZone">An IANA id — <c>"Europe/Budapest"</c> — or a Windows one.</param>
    /// <param name="call">The call that named it, as the app wrote it, for the error.</param>
    /// <exception cref="ArgumentException">No zone by that id is known to this machine.</exception>
    internal static void Configure(string timeZone, string call)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timeZone);

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out var zone))
        {
            throw new ArgumentException(
                $"{call} names no time zone this machine knows. Name an IANA zone such as \"Europe/Budapest\"; " +
                "a container image needs its tzdata package for one.", nameof(timeZone));
        }

        ConfiguredZone = zone;
    }

    /// <summary>A moment as the wall clock showed it: <paramref name="moment" /> in <see cref="Zone" />, without its offset.</summary>
    internal static DateTime OnTheWall(DateTimeOffset moment) => TimeZoneInfo.ConvertTime(moment, Zone).DateTime;

    /// <summary>
    ///     A <see cref="DateTime" /> as the wall clock shows it, in <see cref="Zone" />: time is always UTC, so an
    ///     unspecified one is read as UTC, and a machine-local one is converted from the machine's zone.
    /// </summary>
    internal static DateTime OnTheWall(DateTime moment) => WallClock.ToWall(moment, Zone);

    private sealed class Scope(Action restore) : IDisposable
    {
        public void Dispose() => restore();
    }
}
