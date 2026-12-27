using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Rask.Values;

namespace Rask.Data;

/// <summary>An aggregate's <see cref="Aggregate{TId}.Version" />: a <see cref="RowVersion" /> stored as an <see cref="int" /> concurrency token.</summary>
/// <remarks>Not SQL Server's <c>rowversion</c>: an ordinary <c>int</c> column, the same on every provider, which Rask moves on each save.</remarks>
internal static class RowVersionColumn
{
    private static readonly RowVersionConverter Converter = new();

    /// <summary>Maps the <c>Version</c> of <paramref name="builder" />'s aggregate as the concurrency token.</summary>
    /// <param name="builder">The aggregate's builder.</param>
    /// <remarks>
    ///     A configuration that keeps no version ignores it first: then it stays ignored. Mapped explicitly and ignored
    ///     after, EF Core logs that the property "was first mapped explicitly and then ignored" on every model build.
    /// </remarks>
    internal static void Map(EntityTypeBuilder builder)
    {
        if (((IConventionEntityType)builder.Metadata).FindIgnoredConfigurationSource(Columns.Version) == ConfigurationSource.Explicit)
        {
            return;
        }

        builder.Property<RowVersion>(Columns.Version).HasConversion(Converter).IsConcurrencyToken();
    }
}
