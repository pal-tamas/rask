using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>A row whose class several tables share, so a context has to be told which table it is of: a <see cref="ReferenceTo{TTarget}" />.</summary>
internal interface ISharedRow
{
    /// <summary>Its entry in <paramref name="context" />, as a row of the entity type <paramref name="name" />.</summary>
    EntityEntry EntryIn(DbContext context, string name);

    /// <summary>The entry of <paramref name="entity" />, a row of <paramref name="type" />, whether its class is that table's alone or not.</summary>
    static EntityEntry Of(DbContext context, object entity, IReadOnlyEntityType type) =>
        entity is ISharedRow row ? row.EntryIn(context, type.Name) : context.Entry(entity);

    /// <summary>The builder of <paramref name="type" />, whether its class is that table's alone or not.</summary>
    static EntityTypeBuilder BuilderOf(ModelBuilder modelBuilder, IMutableEntityType type) =>
        type.HasSharedClrType ? modelBuilder.SharedTypeEntity(type.Name, type.ClrType) : modelBuilder.Entity(type.ClrType);

    /// <summary>The rows of <paramref name="type" />, whether <typeparamref name="TRow" /> is that table's alone or not.</summary>
    static DbSet<TRow> SetOf<[DynamicallyAccessedMembers(DataTrimming.Entity)] TRow>(DbContext context, IReadOnlyEntityType type)
        where TRow : class =>
        type.HasSharedClrType ? context.Set<TRow>(type.Name) : context.Set<TRow>();
}
