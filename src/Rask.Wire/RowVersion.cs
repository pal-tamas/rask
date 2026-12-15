using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Rask.Values;

/// <summary>
///     An aggregate's version: the optimistic-concurrency token every aggregate has (<c>x.Version</c>), stored as an
///     <see cref="int" /> column and sent as a number. A save made from a copy read at an older version is refused.
/// </summary>
/// <remarks>
///     <para>
///         Compared, never computed: two versions are equal or one is later, and nothing adds to one — Rask moves it on each
///         save. Pass the one a row was read at — <c>X.Rename(id, row.Version, name)</c> — rather than a number.
///     </para>
///     <para>
///         Not SQL Server's <c>rowversion</c> (a <c>byte[]</c> the server writes): Rask's <see cref="RowVersion" /> is an
///         <see cref="int" /> concurrency column Rask moves itself, the same on SQLite, SQL Server and PostgreSQL.
///     </para>
/// </remarks>
/// <param name="Value">The stored number, for a column or a message: a new row's is 1, and each save moves it on by one.</param>
[JsonConverter(typeof(RowVersionJsonConverter))]
public readonly record struct RowVersion(int Value) : IComparable<RowVersion>
{
    /// <summary>Whether <paramref name="left" /> is older than <paramref name="right" />.</summary>
    /// <param name="left">One version.</param>
    /// <param name="right">The other.</param>
    /// <returns>True when <paramref name="left" /> came first.</returns>
    public static bool operator <(RowVersion left, RowVersion right) => left.CompareTo(right) < 0;

    /// <summary>Whether <paramref name="left" /> is newer than <paramref name="right" />.</summary>
    /// <param name="left">One version.</param>
    /// <param name="right">The other.</param>
    /// <returns>True when <paramref name="left" /> came later.</returns>
    public static bool operator >(RowVersion left, RowVersion right) => left.CompareTo(right) > 0;

    /// <summary>Whether <paramref name="left" /> is not newer than <paramref name="right" />.</summary>
    /// <param name="left">One version.</param>
    /// <param name="right">The other.</param>
    /// <returns>True when <paramref name="left" /> came first or is the same.</returns>
    public static bool operator <=(RowVersion left, RowVersion right) => left.CompareTo(right) <= 0;

    /// <summary>Whether <paramref name="left" /> is not older than <paramref name="right" />.</summary>
    /// <param name="left">One version.</param>
    /// <param name="right">The other.</param>
    /// <returns>True when <paramref name="left" /> came later or is the same.</returns>
    public static bool operator >=(RowVersion left, RowVersion right) => left.CompareTo(right) >= 0;

    /// <summary>The version a new row starts at.</summary>
    internal static RowVersion First { get; } = new(1);

    /// <summary>The version the next save of a row at this one stores.</summary>
    /// <returns>The next version.</returns>
    internal RowVersion Next() => new(Value + 1);

    /// <inheritdoc />
    public int CompareTo(RowVersion other) => Value.CompareTo(other.Value);

    /// <summary>The stored number, as text.</summary>
    /// <returns>The number in the invariant culture.</returns>
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);
}

/// <summary>A <see cref="RowVersion" /> in JSON: the number it holds.</summary>
internal sealed class RowVersionJsonConverter : JsonConverter<RowVersion>
{
    public override RowVersion Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        new(reader.GetInt32());

    public override void Write(Utf8JsonWriter writer, RowVersion value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);
        writer.WriteNumberValue(value.Value);
    }
}
