using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data;

/// <summary>
///     The read model's view of a shared aggregate's sharing table when its face reads tenant values: the generated row type
///     (<c>ProductReadTenantValues</c>) on the table the write model made, keyed by the tenant and the shared row, loaded with
///     every read of the face, and filtered to the tenant in flight's row — so the face's <c>CategoryId</c> and
///     <c>Category</c> are that tenant's, and none with no tenant or across them.
/// </summary>
internal static class ReadTenantValueRows
{
    // Each row type, with the shared aggregate whose sharing table it reads.
    private static readonly ConcurrentDictionary<Type, Type> Rows = new();

    /// <summary>The shared aggregate <paramref name="row" /> is the sharing table of, or null when it is no tenant-value row.</summary>
    internal static Type? AggregateOf(IReadOnlyEntityType row) => Rows.GetValueOrDefault(row.ClrType);

    /// <summary>Maps the row, its navigations, and the face's collection of it, loaded with the face.</summary>
    [UnconditionalSuppressMessage("Trimming", "IL2072",
        Justification = "The tenant's key value type (a Guid, an int, a long), which the model maps already.")]
    internal static EntityTypeBuilder Map(
        ModelBuilder modelBuilder, ReadEntityMapping mapping, ReadTenantValuesMapping values, IReadOnlyProperty key, IEntityType? written, Type tenant)
    {
        var aggregate = mapping.WriteType;
        Rows[values.RowType] = aggregate;

        var row = modelBuilder.Entity(values.RowType);
        row.Property(tenant, Columns.TenantId).IsRequired();
        row.HasKey(Columns.TenantId, TenantSharing.KeyOf(aggregate));
        if (written is not null)
        {
            TenantSharing.Mirror(row, written);
        }
        else
        {
            // Named as the write model's convention names it, by the context's own table rule.
            ((IConventionEntityType)row.Metadata).Builder.ToTable(TenantSharing.NameOf(aggregate));
        }

        var face = modelBuilder.Entity(mapping.ReadType);
        face.HasMany(values.RowType, values.Navigation).WithOne().HasForeignKey(TenantSharing.KeyOf(aggregate)).HasPrincipalKey(key.Name);
        face.Navigation(values.Navigation).AutoInclude();

        foreach (var reference in values.References)
        {
            row.HasOne(reference.TargetReadType, reference.Navigation).WithMany().HasForeignKey(reference.ForeignKey);
        }

        // The face's own members are read off the row: no column of the face's table holds them.
        foreach (var declaration in TenantValues.Of(aggregate))
        {
            face.Ignore(declaration.KeyName);
            face.Ignore(declaration.Property);
        }

        return row;
    }
}
