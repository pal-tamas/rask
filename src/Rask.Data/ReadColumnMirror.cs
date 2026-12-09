using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     What the write model decided for one column, copied onto the read face's property that reads it: the name, whether
///     it holds NULL, the store type, the conversion, the length and whether it is Unicode.
/// </summary>
/// <remarks>
///     One copy for a column of the entity and one inside a value object kept as itself, so the two never drift.
/// </remarks>
internal static class ReadColumnMirror
{
    /// <summary>Copies <paramref name="source" />'s mapping onto <paramref name="face" />.</summary>
    /// <param name="face">The read face's property.</param>
    /// <param name="source">The write model's property behind it.</param>
    /// <param name="store">The table the write side lands on, or null for none.</param>
    /// <param name="fallbackName">The column name when the write model gives none.</param>
    /// <param name="holdsNull">Whether the column can hold NULL as the face reads it.</param>
    public static void Copy(IMutableProperty face, IProperty source, StoreObjectIdentifier? store, string fallbackName, bool holdsNull)
    {
        if (source.DeclaringType is IComplexType { ComplexProperty.ComplexType: var complex } && complex.IsMappedToJson())
        {
            // Inside a JSON document a member is named by the document, not by a column.
            if (source.GetJsonPropertyName() is { Length: > 0 } jsonName)
            {
                face.SetJsonPropertyName(jsonName);
            }
        }
        else
        {
            face.SetColumnName((store is { } table ? source.GetColumnName(table) : source.GetColumnName()) ?? fallbackName);
        }

        face.IsNullable = holdsNull;

        if (source.GetColumnType() is { Length: > 0 } columnType)
        {
            face.SetColumnType(columnType);
        }

        Conversion(face, source);

        // The mark a column keeping a moment as UTC carries, which a provider reads a moment's day off (SQL Server's).
        foreach (var mark in (ReadOnlySpan<string>)[MomentsInUtc.Annotation, MomentsInUtc.StoredInUtc])
        {
            if (source.FindAnnotation(mark) is { Value: { } utc })
            {
                face.SetAnnotation(mark, utc);
            }
        }

        if (source.GetMaxLength() is { } maxLength)
        {
            face.SetMaxLength(maxLength);
        }

        if (source.IsUnicode() is { } unicode)
        {
            face.SetIsUnicode(unicode);
        }

        if (source.GetPrecision() is { } precision)
        {
            face.SetPrecision(precision);
        }

        if (source.GetScale() is { } scale)
        {
            face.SetScale(scale);
        }
    }

    /// <summary>
    ///     Whether <paramref name="face" /> holds a type EF Core cannot store without a converter, and no convention gave it
    ///     one — a value object, whose converter only the write model has.
    /// </summary>
    /// <param name="face">The read face's property.</param>
    public static bool NeedsWrittenConverter(IMutableProperty face)
    {
        var type = Nullable.GetUnderlyingType(face.ClrType) ?? face.ClrType;
        return face.GetValueConverter() is null && face.GetProviderClrType() is null && !IsStored(type);
    }

    // What EF Core stores as it is.
    private static bool IsStored(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime) ||
        type == typeof(DateTimeOffset) || type == typeof(DateOnly) || type == typeof(TimeOnly) || type == typeof(TimeSpan) ||
        type == typeof(Guid) || type == typeof(byte[]);

    // Every conversion the write side reads a column through, the face reads it through too — one that keeps the type
    // (bytes compressed to bytes, a string sealed to a string) included, or the face hands back what is stored. A face
    // holding the value object reads it through the very converter the write side has; one holding the bare value (a
    // column a projection or an older face reads) reads Rask's own column as it is, and an app's converter through the
    // value object it was written for.
    private static void Conversion(IMutableProperty face, IProperty source)
    {
        // A converter written out, or only the type it is stored as (HasConversion<string>()), which EF Core builds
        // the converter from: the write model's type mapping holds the one in force.
        var converter = source.GetValueConverter() ??
                        (source.GetProviderClrType() is null ? null : source.FindTypeMapping()?.Converter);
        if (converter is null)
        {
            return;
        }

        var type = face.ClrType;
        if ((Nullable.GetUnderlyingType(type) ?? type) == (Nullable.GetUnderlyingType(converter.ModelClrType) ?? converter.ModelClrType))
        {
            face.SetValueConverter(converter);
            if (source.GetValueComparer() is { } comparer && comparer.Type == type)
            {
                face.SetValueComparer(comparer);
            }

            return;
        }

        // A Unique<T> the face holds as the value itself: read through the value's own converter.
        if (converter is IUniqueConverter unique &&
            (Nullable.GetUnderlyingType(type) ?? type) == (Nullable.GetUnderlyingType(unique.Inner.ModelClrType) ?? unique.Inner.ModelClrType))
        {
            face.SetValueConverter(unique.Inner);
            face.SetValueComparer(unique.InnerComparer);
            return;
        }

        if (OneValueConverters.ForValue(converter) is { } throughValueObject)
        {
            face.SetValueConverter(throughValueObject);
        }
    }
}
