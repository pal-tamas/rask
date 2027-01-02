using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     A value object of several values on a read face — <c>Money Price</c> — mapped as the complex property the write
///     model maps it to: the same columns (or JSON document), the same conversions, member by member.
/// </summary>
/// <remarks>
///     The face holds the very type the aggregate does, so the complex type is the same shape on both sides; what is
///     copied is what EF decided for it — a column's name, a nested value object's converter, a member the write model
///     ignored — so nothing is derived twice.
/// </remarks>
internal static class ReadComplexProperties
{
    /// <summary>Maps <paramref name="column" />'s value object on <paramref name="builder" />.</summary>
    /// <param name="builder">The read face's builder.</param>
    /// <param name="column">The member, named as the face and the write model name it.</param>
    /// <param name="write">The write model's entity, or null when there is none to mirror.</param>
    /// <param name="store">The table the write side lands on, or null for none.</param>
    public static void Map(EntityTypeBuilder builder, ReadColumnMapping column, IEntityType? write, StoreObjectIdentifier? store)
    {
        // The write model does not map the value object — ignored, renamed out of existence, or the entity is not in the
        // context the faces are mirrored from: there is nothing to read its columns and converters from, so it is left out.
        if (write?.FindComplexProperty(column.Path) is not { } source)
        {
            builder.Ignore(column.Member);
            return;
        }

        var complex = builder.ComplexProperty(column.Member);

        if (source.ComplexType.IsMappedToJson())
        {
            complex.ToJson(source.ComplexType.GetContainerColumnName());
        }

        Mirror(complex, source, store);
    }

    // Optional where the write model's is; then every member it maps, and none it does not.
    private static void Mirror(ComplexPropertyBuilder face, IComplexProperty source, StoreObjectIdentifier? store)
    {
        face.Metadata.IsNullable = source.IsNullable;
        var type = face.Metadata.ComplexType;

        foreach (var unmapped in type.GetDeclaredProperties().Select(static p => p.Name)
                     .Concat(type.GetDeclaredComplexProperties().Select(static p => p.Name))
                     .Where(name => source.ComplexType.FindProperty(name) is null && source.ComplexType.FindComplexProperty(name) is null)
                     .ToList())
        {
            face.Ignore(unmapped);
        }

        foreach (var written in source.ComplexType.GetDeclaredProperties())
        {
            // A one-value value object inside is a converted column on the write model; EF Core's convention, seeing a
            // record with no converter yet, took it for a complex type of its own here.
            if (type.FindComplexProperty(written.Name) is not null)
            {
                face.Ignore(written.Name);
            }

            ReadColumnMirror.Copy(face.Property(written.Name).Metadata, written, store, written.Name, written.IsNullable);
        }

        foreach (var written in source.ComplexType.GetDeclaredComplexProperties())
        {
            Mirror(face.ComplexProperty(written.Name), written, store);
        }
    }
}
