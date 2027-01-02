using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     Stores a UTC instant — what a <see cref="Rask.Values.Moment" /> holds — as the wall-clock time it shows in
///     <see cref="Clock.Zone" />, and reads the wall-clock time back as the instant it names: a column of an app that keeps
///     its moments as the wall clock (<see cref="StoredTimes.Local" />). The inverse of <see cref="WallClockInUtc" />.
/// </summary>
/// <remarks>
///     <para>
///         The zone is read as each value is converted, so a test's <c>Clock.Fake</c> zone and the app's
///         <c>AddRask(timeZone: …)</c> are both followed. A query's parameter goes through it too, so
///         <c>Where(f =&gt; f.At &lt; cutoff)</c> compares the column with the cutoff's wall-clock time.
///     </para>
///     <para>
///         Every instant shows one wall time, so a write never meets the hour the clock skips in spring. A wall time the
///         clock shows twice in autumn names two instants, and is read back as the FIRST — still in summer time — by the
///         one rule a <c>Moment</c> follows (<see cref="WallClock" />): the column cannot tell the two apart.
///     </para>
/// </remarks>
internal static class InstantOnTheWall
{
    /// <summary>The converter, the UTC instant to the wall clock and back.</summary>
    public static ValueConverter<DateTime, DateTime> Converter { get; } = new(utc => ToWall(utc), wall => ToUtc(wall));

    /// <summary>The wall-clock time of <see cref="Clock.Zone" /> an instant shows.</summary>
    /// <param name="utc">The instant; one of <see cref="DateTimeKind.Unspecified" /> is read as UTC.</param>
    /// <returns>The wall-clock time, of <see cref="DateTimeKind.Unspecified" />.</returns>
    public static DateTime ToWall(DateTime utc) => WallClock.ToWall(utc, Clock.Zone);

    /// <summary>The UTC instant a wall-clock time of <see cref="Clock.Zone" /> names, as the database hands it back.</summary>
    /// <param name="wall">The wall-clock time, of <see cref="DateTimeKind.Unspecified" /> as a column reads.</param>
    /// <returns>The instant, of <see cref="DateTimeKind.Utc" />.</returns>
    public static DateTime ToUtc(DateTime wall) =>
        WallClock.ToUtc(wall.Kind == DateTimeKind.Unspecified ? wall : DateTime.SpecifyKind(wall, DateTimeKind.Unspecified), Clock.Zone);
}
