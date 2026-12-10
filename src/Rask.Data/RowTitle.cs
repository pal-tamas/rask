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
        var properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var titled = Array.Find(properties, static p => p.IsDefined(typeof(TitleAttribute), inherit: true))
                     ?? Array.Find(properties, static p => string.Equals(p.Name, "Name", StringComparison.Ordinal));

        return titled?.GetValue(row) is { } value && Written(value) is { Length: > 0 } title ? title : DisplayNames.Of(type);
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
