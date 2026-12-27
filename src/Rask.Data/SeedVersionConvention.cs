using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Rask.Values;

namespace Rask.Data;

/// <summary>
///     Starts a seeded row of an aggregate at the first version: a <c>HasData</c> seed that names no <c>Version</c> — an
///     anonymous object, which is how a seed with private setters is written — is stored at <c>Version</c> 1, as a new row
///     is.
/// </summary>
/// <remarks>
///     <para>
///         The <c>Version</c> every aggregate has is required, and EF Core refuses a seed that leaves a required column
///         out. Such a table's <c>Version</c> gets the database default <c>1</c>, and the seed's insert leaves the column to
///         it. Only a table seeded that way: no other table's schema changes.
///     </para>
///     <para>
///         A save never leans on the default: an aggregate starts at <see cref="RowVersion.First" />, which is written as it
///         is. A seed that names its <c>Version</c> (an instance of the class, or <c>Version = …</c>) is stored as it says.
///     </para>
/// </remarks>
internal sealed class SeedVersionConvention : IModelFinalizingConvention
{
    // RowVersion.First as its column stores it, in SQL every provider reads the same.
    private const string FirstVersionSql = "1";

    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        foreach (var entityType in modelBuilder.Metadata.GetEntityTypes())
        {
            if (entityType.FindDeclaredProperty(Columns.Version) is not { IsConcurrencyToken: true } version
                || version.ClrType != typeof(RowVersion)
                || version.GetDefaultValueSql() is not null
                || !entityType.GetSeedData().Any(static seed => !seed.TryGetValue(Columns.Version, out var value) || value is null))
            {
                continue;
            }

            version.Builder.HasDefaultValueSql(FirstVersionSql, fromDataAnnotation: true);
            version.Builder.ValueGenerated(ValueGenerated.OnAdd, fromDataAnnotation: true);
        }
    }
}
