using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>A column of a snapshot's table, as the migration that keeps it for one more release needs it.</summary>
/// <param name="Name">The column's name.</param>
/// <param name="Path">The member that mapped it, by its path (<see cref="Retirement.PathOf" />).</param>
/// <param name="ClrType">What the column stores, as .NET reads it: never a value object or an enum, which the snapshot does not name.</param>
/// <param name="StoreType">The column's type in the database, or null where the snapshot leaves it to the provider.</param>
/// <param name="IsNullable">Whether the column takes NULL — not whether its member does: a derived type's may not be null, its column may.</param>
/// <param name="Property">The property that mapped it; null for a JSON document's column.</param>
/// <param name="HoldsList">Whether it holds a list: a primitive collection, or a JSON document of many.</param>
internal sealed record RetiredColumn(
    string Name, string Path, Type ClrType, string? StoreType, bool IsNullable, IReadOnlyProperty? Property, bool HoldsList)
{
    /// <summary>The columns <paramref name="type" /> maps in a table: its own, its value objects', and one per JSON document.</summary>
    /// <param name="type">An entity or complex type.</param>
    /// <param name="store">The table.</param>
    /// <param name="jsonType">The type of a JSON document's column that states none.</param>
    /// <returns>The columns.</returns>
    internal static IEnumerable<RetiredColumn> Of(IReadOnlyTypeBase type, StoreObjectIdentifier store, string? jsonType = null)
    {
        foreach (var property in type.GetProperties())
        {
            if (property.GetColumnName(store) is { } name)
            {
                yield return new RetiredColumn(
                    name, Retirement.PathOf(property), StoredType(property), property.GetColumnType(store), property.IsColumnNullable(store), property,
                    property.GetElementType() is not null);
            }
        }

        foreach (var complex in type.GetComplexProperties())
        {
            if (complex.ComplexType.GetContainerColumnName() is { } document)
            {
                yield return new RetiredColumn(
                    document, Retirement.PathOf(complex), typeof(string), complex.ComplexType.GetContainerColumnType() ?? jsonType, Optional(complex), null,
                    complex.IsCollection);
                continue;
            }

            foreach (var column in Of(complex.ComplexType, store, jsonType))
            {
                yield return column;
            }
        }
    }

    /// <summary>
    ///     Whether the database fills the column itself — an identity, a <c>rowversion</c>, a computed column — so a row
    ///     written without it reads as any other.
    /// </summary>
    internal bool IsFilledByTheDatabase =>
        Property is { } property &&
        (property.GetComputedColumnSql() is not null || IsRowVersion ||
         property.GetAnnotations().Any(static a =>
             a.Name.EndsWith(":ValueGenerationStrategy", StringComparison.Ordinal) && a.Value is { } strategy &&
             !string.Equals(strategy.ToString(), "None", StringComparison.Ordinal)));

    /// <summary>Whether it is the database's own row version, which every write of the row moves.</summary>
    internal bool IsRowVersion => Property is { IsConcurrencyToken: true, ValueGenerated: ValueGenerated.OnAddOrUpdate };

    // A snapshot names what the column stores already; a model names the value object, and the converter what it stores.
    private static Type StoredType(IReadOnlyProperty property)
    {
        var type = property.GetValueConverter()?.ProviderClrType ?? property.GetProviderClrType() ?? property.ClrType;
        type = Nullable.GetUnderlyingType(type) ?? type;
        return type.IsEnum ? Enum.GetUnderlyingType(type) : type;
    }

    // One value object's document may be null where it, or a value object that holds it, may.
    private static bool Optional(IReadOnlyComplexProperty complex) =>
        complex.IsNullable || (complex.DeclaringType is IReadOnlyComplexType held && Optional(held.ComplexProperty)) ||
        complex.DeclaringType is IReadOnlyEntityType { BaseType: not null };
}
