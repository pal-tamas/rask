using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Rask.Data;

/// <summary>
///     A column of UTC <see cref="DateTime" />s read as the <see cref="DateTimeOffset" /> at offset zero each one is: how a
///     query reads a moment's <c>.Utc</c> — <c>Where(f =&gt; f.At.Utc &gt; cutoff)</c>.
/// </summary>
internal static class UtcOffsetConverter
{
    /// <summary>The converter: the instant's UTC <see cref="DateTime" /> in, the column's value read back at offset zero.</summary>
    internal static ValueConverter<DateTimeOffset, DateTime> Instance { get; } =
        new(static at => at.UtcDateTime, static utc => new DateTimeOffset(DateTime.SpecifyKind(utc, DateTimeKind.Utc)));

    /// <summary>
    ///     The converter of a column that keeps the moment as the wall clock (<see cref="StoredTimes.Local" />): the
    ///     instant in as the wall-clock time it shows, the column's wall time read back as the instant it names, at offset
    ///     zero (<see cref="InstantOnTheWall" />) — so <c>Where(f =&gt; f.At.Utc &gt; cutoff)</c> sends the cutoff's wall time
    ///     and compares the column itself, and a projection of <c>.Utc</c> reads the instant.
    /// </summary>
    internal static ValueConverter<DateTimeOffset, DateTime> OnTheWall { get; } =
        new(static at => InstantOnTheWall.ToWall(at.UtcDateTime), static wall => new DateTimeOffset(InstantOnTheWall.ToUtc(wall)));
}
