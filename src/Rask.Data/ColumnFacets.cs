using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Rask.Core.Globalization;

namespace Rask.Data;

// What a bare column says of the value a save writes to it, asked as a rule before the row is written: a text column's
// length (HasMaxLength), a decimal column's digits (HasPrecision) and a NOT NULL text column's null. A value object's
// column is its value object's to say, which refused a bad value as it was made, so only a column mapped straight from a
// string or a decimal, with no converter, is asked here. Without it the database would refuse the row with a provider
// error naming no field, or (SQLite) keep it.
internal static class ColumnFacets
{
    /// <summary>
    ///     What the bare columns of <paramref name="entry" /> refuse: every one of a new row, of a stored one only those
    ///     this save changes. Each failure names the property.
    /// </summary>
    internal static IEnumerable<(string Property, string Message)> Refused(EntityEntry entry)
    {
        foreach (var property in entry.Metadata.GetProperties())
        {
            if (!IsBare(property))
            {
                continue;
            }

            var member = entry.Property(property);
            if (entry.State == EntityState.Modified && !member.IsModified)
            {
                continue;
            }

            if (Refusal(property, member.CurrentValue) is { } message)
            {
                yield return (property.Name, message);
            }
        }
    }

    // A column of the row's own, mapped straight from its CLR value: no shadow, no key, no converter.
    private static bool IsBare(IProperty property) =>
        !property.IsShadowProperty()
        && !property.IsKey()
        && (property.ClrType == typeof(string) || (Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType) == typeof(decimal))
        && property.GetValueConverter() is null
        && property.FindTypeMapping()?.Converter is null;

    private static string? Refusal(IProperty property, object? value) => value switch
    {
        null when property.ClrType == typeof(string) && !property.IsNullable => Rules.Required,
        string text when property.GetMaxLength() is { } most && text.Length > most => Rules.TooLong(most),
        decimal number when Digits(property, number) is { } message => message,
        _ => null,
    };

    // A decimal past its column's precision or scale: more digits after the point than the scale, or more before it
    // than the precision leaves.
    private static string? Digits(IProperty property, decimal number)
    {
        if (property.GetPrecision() is not { } precision)
        {
            return null;
        }

        var scale = property.GetScale() ?? 0;
        var after = Scale(number);
        var before = Before(number);
        return after > scale || before > precision - scale
            ? RaskStrings.Get(RaskString.ValidationDigits, "Enter at most {0} digits, {1} of them after the decimal point.", precision, scale)
            : null;
    }

    // The digits after the point it holds, trailing zeros not counted: 1.50m has one.
    private static int Scale(decimal number)
    {
        var text = Math.Abs(number).ToString(CultureInfo.InvariantCulture);
        var point = text.IndexOf('.', StringComparison.Ordinal);
        return point < 0 ? 0 : text.TrimEnd('0').Length - point - 1;
    }

    // The digits before the point, none for a value below one.
    private static int Before(decimal number)
    {
        var whole = decimal.Truncate(Math.Abs(number));
        return whole == 0 ? 0 : whole.ToString(CultureInfo.InvariantCulture).Length;
    }
}
