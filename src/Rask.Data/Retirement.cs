using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Rask.Data;

/// <summary>
///     The mark <c>RetiredColumns</c> puts on a column (or table) it keeps for one migration, as the differ reads it
///     back from a snapshot (<see cref="RetiredMigrations" />).
/// </summary>
/// <remarks>Linked into Rask.SqlServer, as Rask's migration differ is.</remarks>
internal static class Retirement
{
    /// <summary>On a retired column's property (or a retired table's entity type): the property (or entity) that mapped it.</summary>
    internal const string Annotation = "Rask:Retired";

    /// <summary>Whether <paramref name="metadata" /> is marked retired.</summary>
    /// <param name="metadata">A property, or an entity or complex type.</param>
    /// <returns>True when it carries <see cref="Annotation" />.</returns>
    internal static bool IsRetired(IReadOnlyAnnotatable metadata) => metadata.FindAnnotation(Annotation) is not null;
}
