using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Rask.Data;

/// <summary>
///     On SQLite, marks every column a <see cref="Guid" /> is kept in as text — a <see cref="Guid" />, a
///     <see cref="Guid" />?, a typed id or a value object stored as one — <see cref="GuidsInLowerCase.Annotation" />: the
///     column holds the id in lower case (<see cref="LowerGuidTypeMapping" />), and the migration snapshot keeps the mark,
///     so the first migration after the change lowers the rows a database holds (<see cref="GuidsInLowerCase" />).
/// </summary>
/// <remarks>
///     Runs before the conventions a context's <c>ConfigureConventions</c> adds, so a typed id the model registry is about
///     to give a text converter (<see cref="GuidIdTextConvention" />) is still a <see cref="Guid" /> here and marked too. A
///     column declared otherwise (<c>BLOB</c>), a property converted to text by the app, and a <see cref="Guid" /> inside a
///     JSON document are not marked.
/// </remarks>
/// <param name="sqlite">Whether the model is SQLite's: anywhere else nothing is marked.</param>
internal sealed class SqliteGuidTextConvention(bool sqlite) : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        if (!sqlite)
        {
            return;
        }

        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes().Where(static e => !e.IsMappedToJson()))
        {
            Mark(entityType);
        }
    }

    private static void Mark(IConventionTypeBase type)
    {
        foreach (var property in type.GetDeclaredProperties().Where(IsGuidText))
        {
            property.Builder.HasAnnotation(GuidsInLowerCase.Annotation, true);
        }

        foreach (var complex in type.GetDeclaredComplexProperties().Where(static c => !c.ComplexType.IsMappedToJson()))
        {
            Mark(complex.ComplexType);
        }
    }

    // A Guid on its way to a text column: the property's own, or what its converter stores.
    private static bool IsGuidText(IConventionProperty property)
    {
        if (property.GetProviderClrType() is { } provider && provider != typeof(Guid))
        {
            return false;
        }

        var stored = property.GetValueConverter()?.ProviderClrType ?? Nullable.GetUnderlyingType(property.ClrType) ?? property.ClrType;
        return stored == typeof(Guid) && LowerGuidTypeMapping.Writes(property.GetColumnType());
    }
}
