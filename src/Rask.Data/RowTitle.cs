using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     What a sentence about one row calls it: its <see cref="TitleAttribute" /> member, else its <c>Name</c>, else its type's
///     display name — one convention for every sentence that names a row.
/// </summary>
internal static class RowTitle
{
    /// <summary>The title of <paramref name="row" />, written for the reader.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2075",
        Justification = "A mapped entity's properties, which EF Core already keeps to materialise it.")]
    internal static string Of(object row)
    {
        var type = row.GetType();
        return Member(type)?.GetValue(row) is { } value && value is not IHeldReference && Written(value) is { Length: > 0 } title
            ? title
            : DisplayNames.Of(type);
    }

    /// <summary>
    ///     The member that names a row of <paramref name="type" />: its <see cref="TitleAttribute" /> one, else its <c>Name</c>,
    ///     else none. A <c>References&lt;X&gt;</c> member names the row by X's own title, which only a read can find.
    /// </summary>
    [UnconditionalSuppressMessage("Trimming", "IL2070",
        Justification = "A mapped entity's properties, which EF Core already keeps to materialise it.")]
    internal static PropertyInfo? Member(Type type)
    {
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        return Array.Find(properties, static p => p.IsDefined(typeof(TitleAttribute), inherit: true))
               ?? Array.Find(properties, static p => string.Equals(p.Name, "Name", StringComparison.Ordinal));
    }

    /// <summary>The aggregate a <c>References&lt;X&gt;</c> (or <c>References&lt;X&gt;?</c>) member names: X; else null.</summary>
    internal static Type? Referenced(Type member)
    {
        var held = Nullable.GetUnderlyingType(member) ?? member;
        return held.IsGenericType && held.GetGenericTypeDefinition() == typeof(References<>) ? held.GetGenericArguments()[0] : null;
    }

    /// <summary>
    ///     A value as a reader reads it: a value object as <see cref="Format.Value" /> writes it, a day or a moment as
    ///     <see cref="Format" /> does; empty for none.
    /// </summary>
    internal static string Written(object? value) => value switch
    {
        null => "",
        Value held => Format.Value(held),
        string text => text,
        DateOnly day => Format.Day(day),
        DateTime moment => Format.Moment(moment),
        DateTimeOffset moment => Format.Moment(moment),
        IFormattable formattable => formattable.ToString(null, System.Globalization.CultureInfo.CurrentCulture),
        _ => value.ToString() ?? "",
    };

    /// <summary>
    ///     A range of two ends that is no value object of Rask's, written as <see cref="Format.Value" /> writes one:
    ///     "3/1/2026 – 3/10/2026", an open end "3/1/2026 – open-ended".
    /// </summary>
    internal static string Span(object? from, object? to) =>
        to is null
            ? Rask.Core.Globalization.RaskStrings.Get(Rask.Core.Globalization.RaskString.RangeOpenEnded, "{0} – open-ended", Written(from))
            : Written(from) + " – " + Written(to);
}
