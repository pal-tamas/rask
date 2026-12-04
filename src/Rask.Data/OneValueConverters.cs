using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using Microsoft.EntityFrameworkCore.Query;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     The converters Rask gives a value object of one value, and the way back from that value to the object —
///     which is what lets a read face, holding the bare value, read through a converter the app put in their place.
/// </summary>
internal static class OneValueConverters
{
    private static readonly ConcurrentDictionary<Type, ValueConverter> FromValue = new();

    /// <summary>
    ///     The converter that stores a value object as ONE of the values it holds, built back from it with what the column
    ///     cannot say — a <see cref="Money" /> stored as its amount, in a currency its holder knows. Read through by a query
    ///     (<c>t.Supplier.Vat.Amount</c>) as the column itself, like any of Rask's own; never used to build the value object
    ///     from a value elsewhere.
    /// </summary>
    /// <param name="value">What is written: <c>m =&gt; m.Amount</c>, or a check that ends in it.</param>
    /// <param name="build">The value object built back from the column.</param>
    /// <param name="held">The member the column is, when <paramref name="value" /> is more than reading it.</param>
    public static ValueConverter<TValueObject, TValue> Part<TValueObject, TValue>(
        Expression<Func<TValueObject, TValue>> value, Expression<Func<TValue, TValueObject>> build, MemberInfo? held = null) =>
        new Own<TValueObject, TValue>(value, build, stored: null, held: held);

    /// <summary>The converter that stores the value object as the one value it holds.</summary>
    public static ValueConverter<TValueObject, TValue> Create<TValueObject, TValue>(
        Expression<Func<TValueObject, TValue>> value, Expression<Func<TValue, TValueObject>> build)
    {
        FromValue.TryAdd(typeof(TValueObject), new ValueConverter<TValue, TValueObject>(build, value));
        return new Own<TValueObject, TValue>(value, build, stored: null);
    }

    /// <summary>
    ///     How a face holding the value reads a column the write side stores through <paramref name="written" />:
    ///     what the provider stores the value as for Rask's own converter (nothing, where the column holds the value
    ///     itself), else the value rebuilt into the value object and stored the app's way.
    /// </summary>
    public static ValueConverter? ForValue(ValueConverter written)
    {
        if (written is IOwn own)
        {
            return own.Stored;
        }

        var valueObject = Nullable.GetUnderlyingType(written.ModelClrType) ?? written.ModelClrType;
        return FromValue.TryGetValue(valueObject, out var fromValue) ? fromValue.ComposeWith(written) : null;
    }

    /// <summary>
    ///     Whether <paramref name="converter" /> is Rask's own, storing its value object as the one value
    ///     <paramref name="member" /> reads — so a query that reads that member reads the column itself.
    /// </summary>
    public static bool StoresAs(ValueConverter? converter, MemberInfo member) =>
        converter is IOwn { Held: { } held } && held.HasSameMetadataDefinitionAs(member);

    /// <summary>
    ///     How the provider stores the value Rask's own <paramref name="converter" /> reads from its value object — a
    ///     wall-clock moment as UTC on PostgreSQL — or null where the column holds the value as it is.
    /// </summary>
    public static ValueConverter? StoredAs(ValueConverter? converter) => (converter as IOwn)?.Stored;

    /// <summary>Whether <paramref name="converter" /> is Rask's own converter of a one-value value object.</summary>
    public static bool IsOwn(ValueConverter? converter) => converter is IOwn;

    /// <summary>
    ///     <paramref name="first" /> then a <see cref="Guid" /> in the form SQL Server sorts by time: Rask's own converter
    ///     of a one-value value object stays Rask's own, so its <c>.Value</c> still reads the column.
    /// </summary>
    /// <param name="first">The converter the property has already, or null for a bare <see cref="Guid" />.</param>
    /// <returns>The converter the property stores through.</returns>
    public static ValueConverter ThenStoredGuid(ValueConverter? first) =>
        first is IOwn own ? own.StoringThrough(StoredGuidConverter.Plain) : StoredGuidConverter.After(first);

    /// <summary>
    ///     <paramref name="written" />, then <paramref name="stored" /> on the way to the column: Rask's own converter
    ///     stays Rask's own — its <c>.Value</c> still reads the column, through <paramref name="stored" /> — and an
    ///     app's is composed with it.
    /// </summary>
    public static ValueConverter Then(ValueConverter written, ValueConverter stored) =>
        written is IOwn own ? own.StoringThrough(stored) : written.ComposeWith(stored);

    /// <summary>
    ///     Rask's own converter of a <see cref="Moment" /> (<paramref name="written" />), storing the instant the moment
    ///     holds as UTC and building it back from that instant — exactly, the hour the clock shows twice in autumn
    ///     included — while its <c>.Value</c>, read in a query, still reads the column through
    ///     <see cref="WallClockInUtc" />. Null for a converter of the app's own, whose stored value Rask cannot know.
    /// </summary>
    public static ValueConverter? StoringInstant(ValueConverter written) => (written as IOwn)?.OfInstant(inDocument: false);

    /// <summary>
    ///     Rask's own converter of a <see cref="Moment" /> inside a JSON document: the instant written as UTC, as a column
    ///     stores it, but read back by what the document holds — an instant (a value with its Z) exactly, and a wall-clock
    ///     time of <see cref="Clock.Zone" /> (one without, written before a document held instants) as the moment reads one
    ///     (<see cref="WallClockInUtc.InDocument" />). Null for a converter of the app's own.
    /// </summary>
    public static ValueConverter? StoringInstantInDocument(ValueConverter written) => (written as IOwn)?.OfInstant(inDocument: true);

    /// <summary>
    ///     Rask's own converter of a <see cref="Moment" /> (<paramref name="written" />), storing the instant it holds as the
    ///     wall-clock time it shows in <see cref="Clock.Zone" /> and building it back from that wall time
    ///     (<see cref="InstantOnTheWall" />): a column of an app that keeps moments as the wall clock
    ///     (<see cref="StoredTimes.Local" />). Its <c>.Value</c>, the UTC instant, reads the column through the same
    ///     conversion. Null for a converter of the app's own.
    /// </summary>
    public static ValueConverter? StoringWallClock(ValueConverter written) => (written as IOwn)?.OnTheWall();

    /// <summary>Whether <paramref name="converter" /> keeps a moment as the wall clock (<see cref="StoringWallClock" />).</summary>
    public static bool KeepsWallClock(ValueConverter? converter) =>
        ReferenceEquals(converter, InstantOnTheWall.Converter) || ReferenceEquals(StoredAs(converter), InstantOnTheWall.Converter);

    private interface IOwn
    {
        /// <summary>The member the converter reads the value from — <c>v.Value</c> — or null for a computed one.</summary>
        MemberInfo? Held { get; }

        /// <summary>What the provider stores the value as, or null for the value itself.</summary>
        ValueConverter? Stored { get; }

        /// <summary>The same converter, storing the value through <paramref name="stored" />.</summary>
        ValueConverter StoringThrough(ValueConverter stored);

        /// <summary>
        ///     The same converter of a moment, storing its instant as UTC (<see cref="StoringInstant" />), in a JSON document
        ///     when <paramref name="inDocument" /> (<see cref="StoringInstantInDocument" />).
        /// </summary>
        ValueConverter OfInstant(bool inDocument);

        /// <summary>The same converter of a moment, storing its instant as the wall clock (<see cref="StoringWallClock" />).</summary>
        ValueConverter OnTheWall();
    }

    private sealed class Own<TValueObject, TValue>(
        Expression<Func<TValueObject, TValue>> value,
        Expression<Func<TValue, TValueObject>> build,
        ValueConverter? stored,
        Instant instant = Instant.None,
        MemberInfo? held = null)
        : ValueConverter<TValueObject, TValue>(
            instant switch
            {
                Instant.None => Through(value, stored),
                Instant.OnTheWall => Through(InstantOf(value), stored),
                _ => InstantOf(value),
            },
            instant switch
            {
                Instant.InColumn => FromInstant(build),
                Instant.InDocument => FromDocument(build),
                _ => Back(build, stored),
            }), IOwn
    {
        public MemberInfo? Held { get; } =
            held ?? (value.Body is MemberExpression { Member: var member } access && access.Expression == value.Parameters[0] ? member : null);

        public ValueConverter? Stored { get; } = stored;

        public ValueConverter StoringThrough(ValueConverter stored) =>
            new Own<TValueObject, TValue>(value, build, Stored is null ? stored : Stored.ComposeWith(stored), held: Held);

        // In a document the moment is built from what was read as it is: one of DateTimeKind.Utc is its instant, and an
        // unspecified one — a wall-clock time a document held before — a wall-clock time of Clock.Zone.
        public ValueConverter OfInstant(bool inDocument)
        {
            if (!typeof(Moment).IsAssignableFrom(typeof(TValueObject)) || typeof(TValue) != typeof(DateTime))
            {
                throw new InvalidOperationException($"{typeof(TValueObject).Name} is no moment over a DateTime.");
            }

            return inDocument
                ? new Own<TValueObject, TValue>(value, build, WallClockInUtc.InDocument, Instant.InDocument)
                : new Own<TValueObject, TValue>(value, build, WallClockInUtc.Converter, Instant.InColumn);
        }

        public ValueConverter OnTheWall()
        {
            if (!typeof(Moment).IsAssignableFrom(typeof(TValueObject)) || typeof(TValue) != typeof(DateTime))
            {
                throw new InvalidOperationException($"{typeof(TValueObject).Name} is no moment over a DateTime.");
            }

            return new Own<TValueObject, TValue>(value, build, InstantOnTheWall.Converter, Instant.OnTheWall);
        }

        // v => v.Utc.UtcDateTime: the instant the moment holds, as UTC.
        private static Expression<Func<TValueObject, TValue>> InstantOf(Expression<Func<TValueObject, TValue>> read)
        {
            var moment = Expression.Convert(read.Parameters[0], typeof(Moment));
            var instant = typeof(Moment).GetProperty(nameof(Moment.Utc))!;
            var inUtc = typeof(DateTimeOffset).GetProperty(nameof(DateTimeOffset.UtcDateTime))!;
            var utc = Expression.Property(Expression.Property(moment, instant), inUtc);
            return Expression.Lambda<Func<TValueObject, TValue>>(utc, read.Parameters);
        }

        // c => build(InDocument(c)): what a document holds — an instant with its Z, or a wall-clock time of Clock.Zone a
        // document written before it held instants keeps — built into the moment as the instant it names.
        private static Expression<Func<TValue, TValueObject>> FromDocument(Expression<Func<TValue, TValueObject>> build)
        {
            Expression<Func<DateTime, DateTime>> read = static stored => InDocument(stored);
            var held = Expression.Parameter(typeof(TValue), "held");
            var utc = Expression.Convert(
                ReplacingExpressionVisitor.Replace(read.Parameters[0], Expression.Convert(held, typeof(DateTime)), read.Body), typeof(TValue));
            return Expression.Lambda<Func<TValue, TValueObject>>(ReplacingExpressionVisitor.Replace(build.Parameters[0], utc, build.Body), held);
        }

        // A moment a document holds: an instant as itself, a wall-clock time an older document kept as the instant it names.
        private static DateTime InDocument(DateTime held) =>
            held.Kind == DateTimeKind.Unspecified ? WallClockInUtc.ToUtc(held) : held.ToUniversalTime();

        // c => build(DateTime.SpecifyKind(c, DateTimeKind.Utc)): the column's UTC instant, built into the moment as one.
        private static Expression<Func<TValue, TValueObject>> FromInstant(Expression<Func<TValue, TValueObject>> build)
        {
            var column = Expression.Parameter(typeof(TValue), "utc");
            var kind = typeof(DateTime).GetMethod(nameof(DateTime.SpecifyKind), [typeof(DateTime), typeof(DateTimeKind)])!;
            var utc = Expression.Call(kind, column, Expression.Constant(DateTimeKind.Utc));
            return Expression.Lambda<Func<TValue, TValueObject>>(ReplacingExpressionVisitor.Replace(build.Parameters[0], utc, build.Body), column);
        }

        // v => stored(read(v)): the value read from the object, then stored the provider's way.
        private static Expression<Func<TValueObject, TValue>> Through(Expression<Func<TValueObject, TValue>> read, ValueConverter? stored) =>
            stored is null
                ? read
                : Expression.Lambda<Func<TValueObject, TValue>>(
                    ReplacingExpressionVisitor.Replace(
                        stored.ConvertToProviderExpression.Parameters[0], read.Body, stored.ConvertToProviderExpression.Body),
                    read.Parameters);

        // c => build(back(c)): the value read back from the provider's form, then built into the object.
        private static Expression<Func<TValue, TValueObject>> Back(Expression<Func<TValue, TValueObject>> build, ValueConverter? stored) =>
            stored is null
                ? build
                : Expression.Lambda<Func<TValue, TValueObject>>(
                    ReplacingExpressionVisitor.Replace(build.Parameters[0], stored.ConvertFromProviderExpression.Body, build.Body),
                    stored.ConvertFromProviderExpression.Parameters);
    }

    // How Rask's own converter of a moment stores it: its value as it is, its instant in a column, its instant in a
    // JSON document, which may still hold a wall-clock time written before, or its instant as the wall clock shows it.
    private enum Instant
    {
        None,
        InColumn,
        InDocument,
        OnTheWall,
    }
}
