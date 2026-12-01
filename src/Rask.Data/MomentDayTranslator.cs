using System.Reflection;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Query.SqlExpressions;
using Microsoft.EntityFrameworkCore.Storage;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Reads a moment's day on the calendar of <see cref="Clock.Zone" /> in a query — <c>f.FueledAt.Day</c>, which
///     <c>GroupBy(f =&gt; f.FueledAt.Day)</c> and <c>Where(f =&gt; f.FueledAt.Day == day)</c> read — from a column that keeps
///     the moment as UTC, through the provider's <see cref="IMomentDays" />: the same day on every database.
/// </summary>
/// <remarks>
///     <para>
///         The zone is <see cref="Clock.Zone" /> as the query is translated: SQL Server and PostgreSQL write it into the
///         SQL, SQLite reads it as each row is. As the zone is in the SQL, it is in the compiled query's cache key too
///         (<see cref="ZonedQueryCacheKeys{TProvider}" />): a query run again under another zone is compiled for that zone.
///     </para>
///     <para>
///         A column that keeps the moment as the wall clock (<see cref="StoredTimes.Local" />) has its day read off its
///         date part, as it stands. Its <c>.Utc</c> would be a conversion of every row, so it is refused for a comparison
///         of moments, which compares the column itself; a part of its time is refused as a UTC column's is.
///     </para>
///     <para>
///         A part of the time read off such a column — <c>.Date</c>, <c>.Year</c>, <c>.Hour</c> — would be the UTC
///         instant's, an hour or two off the day of <see cref="Clock.Zone" /> near midnight, so it is refused with the way
///         to say it: <c>.Day</c> for the day, a comparison of moments for a range of time, <c>.Utc</c> in memory.
///     </para>
/// </remarks>
/// <param name="typeMappings">The provider's type mappings.</param>
/// <param name="sql">The provider's SQL expression factory.</param>
/// <param name="days">The provider's way to write a moment's day; none where the provider has no Rask package.</param>
internal sealed class MomentDayTranslator(
    IRelationalTypeMappingSource typeMappings, ISqlExpressionFactory sql, IEnumerable<IMomentDays> days)
    : IMemberTranslatorPlugin, IMemberTranslator
{
    private static readonly HashSet<string> TimeParts = new(StringComparer.Ordinal)
    {
        nameof(DateTime.Date), nameof(DateTime.Year), nameof(DateTime.Month), nameof(DateTime.Day), nameof(DateTime.Hour),
        nameof(DateTime.Minute), nameof(DateTime.Second), nameof(DateTime.Millisecond), nameof(DateTime.DayOfWeek),
        nameof(DateTime.DayOfYear), nameof(DateTime.TimeOfDay),
    };

    // The mappings `.Utc` made, so a part of that instant (`.Utc.Date`) is refused as one of the column's is.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<RelationalTypeMapping, RelationalTypeMapping> ReadAsUtc = [];

    private readonly IMomentDays? _days = days.LastOrDefault();

    public IEnumerable<IMemberTranslator> Translators => [this];

    public SqlExpression? Translate(
        SqlExpression? instance,
        MemberInfo member,
        Type returnType,
        IDiagnosticsLogger<DbLoggerCategory.Query> logger)
    {
        if (instance is not ColumnExpression { TypeMapping: { } stored } column)
        {
            return null;
        }

        if (OneValueConverters.KeepsWallClock(stored.Converter))
        {
            return OnTheWall(column, stored, member);
        }

        if ((member.DeclaringType == typeof(DateTime) || member.DeclaringType == typeof(DateTimeOffset)) &&
            TimeParts.Contains(member.Name) && (IsUtcMoment(stored) || ReadAsUtc.TryGetValue(stored, out _)))
        {
            throw new InvalidOperationException(
                $"'{column.Name}.{member.Name}' is a part of the UTC instant the column keeps, an hour or two off the app's "
                + "own day near midnight. Read the day as '.Day' (a DateOnly in Clock.Zone), a stretch of time by comparing "
                + "moments ('f.At >= from && f.At < to'), and compute with '.Utc' once the rows are read.");
        }

        if (member.DeclaringType == typeof(Moment) && string.Equals(member.Name, nameof(Moment.Utc), StringComparison.Ordinal) &&
            IsUtcMoment(stored))
        {
            return Utc(column, stored);
        }

        if (_days is null || member.DeclaringType != typeof(Moment) ||
            !string.Equals(member.Name, nameof(Moment.Day), StringComparison.Ordinal) || !IsUtcMoment(stored))
        {
            return null;
        }

        var mapping = typeMappings.FindMapping(typeof(DateTime), stored.StoreType) ?? typeMappings.FindMapping(typeof(DateTime));
        return mapping is null
            ? null
            : _days.WallDay(
                new ColumnExpression(column.Name, column.TableAlias, column.Column, typeof(DateTime), mapping, column.IsNullable), Clock.Zone);
    }

    // A column that keeps the moment as the wall clock: `.Day` is its date part; `.Utc` and a part of the time are refused.
    private SqlExpression? OnTheWall(ColumnExpression column, RelationalTypeMapping stored, MemberInfo member)
    {
        if (member.DeclaringType == typeof(Moment) && string.Equals(member.Name, nameof(Moment.Utc), StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"'{column.Name}.Utc' would convert every row's wall-clock time to UTC: the app keeps moments as the wall "
                + "clock (StoredTimes.Local). Compare the moments themselves — 'f.At > since', 'f.At >= from && f.At < to', "
                + "'Min(f => f.At)' — which compares the column, and read '.Utc' in memory once the rows are read.");
        }

        if ((member.DeclaringType == typeof(DateTime) || member.DeclaringType == typeof(DateTimeOffset)) && TimeParts.Contains(member.Name))
        {
            throw new InvalidOperationException(
                $"'{column.Name}.{member.Name}' is a part of the UTC instant the moment holds, which the column, keeping the "
                + "wall clock (StoredTimes.Local), does not. Read the day as '.Day' (a DateOnly in Clock.Zone), a stretch of "
                + "time by comparing moments ('f.At >= from && f.At < to'), and compute with '.Utc' once the rows are read.");
        }

        if (member.DeclaringType != typeof(Moment) || !string.Equals(member.Name, nameof(Moment.Day), StringComparison.Ordinal) ||
            (typeMappings.FindMapping(typeof(DateTime), stored.StoreType) ?? typeMappings.FindMapping(typeof(DateTime))) is not { } mapping)
        {
            return null;
        }

        var wall = new ColumnExpression(column.Name, column.TableAlias, column.Column, typeof(DateTime), mapping, column.IsNullable);
        return _days?.DayOfWall(wall) ?? sql.Convert(wall, typeof(DateOnly), typeMappings.FindMapping(typeof(DateOnly)));
    }

    // `f.At.Utc`: the column itself, read as the DateTimeOffset (offset zero) it holds, so a query compares it with an
    // instant — `Where(f => f.At.Utc >= cutoff)` — and stays an index seek.
    private ColumnExpression? Utc(ColumnExpression column, RelationalTypeMapping stored)
    {
        if ((typeMappings.FindMapping(typeof(DateTime), stored.StoreType) ?? typeMappings.FindMapping(typeof(DateTime))) is not { } mapping)
        {
            return null;
        }

        var utc = (RelationalTypeMapping)mapping.WithComposedConverter(UtcOffsetConverter.Instance, null, null, null, null);
        ReadAsUtc.AddOrUpdate(utc, utc);
        return new ColumnExpression(column.Name, column.TableAlias, column.Column, typeof(DateTimeOffset), utc, column.IsNullable);
    }

    // A column Rask keeps a moment in as UTC: the moment's own column, or its `.Value` read through WallClockInUtc.
    private static bool IsUtcMoment(RelationalTypeMapping mapping) =>
        ReferenceEquals(mapping.Converter, WallClockInUtc.Converter) ||
        ReferenceEquals(OneValueConverters.StoredAs(mapping.Converter), WallClockInUtc.Converter);
}
