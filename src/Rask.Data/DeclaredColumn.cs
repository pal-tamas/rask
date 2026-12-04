using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     A property whose column is named as though the property had another name: Rask.Auth's <c>Password</c>, kept in the
///     column a <c>PasswordHash</c> property had, so a table made before the rename needs no migration.
/// </summary>
/// <remarks>
///     At convention strength, so EF Core names it <c>PasswordHash</c> and Rask's naming (or the app's <c>ColumnNames</c>)
///     names it from that — <c>password_hash</c> — as it named the property before.
/// </remarks>
internal static class DeclaredColumn
{
    /// <summary>The annotation holding the name the column is named from.</summary>
    internal const string Annotation = "Rask:ColumnNamedAs";

    /// <summary>Names <paramref name="property" />'s column as a property called <paramref name="declared" /> would be.</summary>
    /// <param name="property">The property.</param>
    /// <param name="declared">The name its column is named from.</param>
    internal static void As(PropertyBuilder property, string declared)
    {
        property.HasAnnotation(Annotation, declared);
        ((IConventionProperty)property.Metadata).Builder.HasColumnName(declared);
    }

    /// <summary>The name <paramref name="property" />'s column is named from: its own, unless <see cref="As" /> gave another.</summary>
    internal static string NameOf(IReadOnlyProperty property) =>
        property.FindAnnotation(Annotation)?.Value as string ?? property.Name;
}
