using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Rask.Data;

/// <summary>
///     The mark <c>RetiredColumns</c> puts on a column (or table) it keeps for one migration, as the differ reads it
///     back from a snapshot (<see cref="RetiredMigrations" />), and what both ask of a column that leaves the model.
/// </summary>
/// <remarks>Linked into Rask.SqlServer, as Rask's migration differ is.</remarks>
internal static class Retirement
{
    /// <summary>
    ///     On a retired column's property (or a retired table's entity type): the property (or entity) that mapped it, a
    ///     value object's member by its path (<c>Price.Amount</c>).
    /// </summary>
    internal const string Annotation = "Rask:Retired";

    /// <summary>
    ///     On an enum stored as text: a name of it, which is what a column that leaves the model starts at — the empty text
    ///     another text starts at is no enum's. The snapshot holds a bare <c>string</c>, so the release that maps the enum says it.
    /// </summary>
    internal const string Reads = "Rask:Reads";

    /// <summary>Whether <paramref name="metadata" /> is marked retired.</summary>
    /// <param name="metadata">A property, or an entity or complex type.</param>
    /// <returns>True when it carries <see cref="Annotation" />.</returns>
    internal static bool IsRetired(IReadOnlyAnnotatable metadata) => metadata.FindAnnotation(Annotation) is not null;

    /// <summary>A member by its path from the entity: <c>Note</c>, or <c>Price.Amount</c> inside a value object.</summary>
    /// <param name="member">A property or a complex property.</param>
    /// <returns>The path.</returns>
    internal static string PathOf(IReadOnlyPropertyBase member)
    {
        var path = member.Name;
        for (var type = member.DeclaringType as IReadOnlyComplexType; type is not null; type = type.ComplexProperty.DeclaringType as IReadOnlyComplexType)
        {
            path = type.ComplexProperty.Name + "." + path;
        }

        return path;
    }

    /// <summary>
    ///     Why no value could stand in <paramref name="column" /> for the rows the new release adds, or null when one can: a
    ///     made-up foreign key names no row, a unique column takes one value once, a discriminator names a type, and a check
    ///     refuses what it was not written for.
    /// </summary>
    /// <param name="property">The property that mapped the column.</param>
    /// <param name="column">The column.</param>
    /// <returns>What the column is, for the sentence the migration says it in; null when nothing speaks against a value.</returns>
    internal static string? HoldsNoOtherValue(IReadOnlyProperty property, string column)
    {
        if (property.IsForeignKey())
        {
            return "a foreign key";
        }

        if (property.IsKey() || property.IsUniqueIndex())
        {
            return "part of a unique key";
        }

        if (property.DeclaringType is not IReadOnlyEntityType entity)
        {
            return null;
        }

        if (ReferenceEquals(entity.FindDiscriminatorProperty(), property))
        {
            return "the discriminator of its table";
        }

        return entity.GetCheckConstraints().Any(c => c.Sql.Contains(column, StringComparison.OrdinalIgnoreCase)) ? "a column a check constraint reads" : null;
    }
}
