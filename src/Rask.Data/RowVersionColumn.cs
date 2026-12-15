using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Rask.Values;

namespace Rask.Data;

/// <summary>An aggregate's <see cref="Aggregate{TId}.Version" />: a <see cref="RowVersion" /> stored as an <see cref="int" /> concurrency token.</summary>
/// <remarks>Not SQL Server's <c>rowversion</c>: an ordinary <c>int</c> column, the same on every provider, which Rask moves on each save.</remarks>
internal static class RowVersionColumn
{
    private static readonly ValueConverter<RowVersion, int> Converter = new(static v => v.Value, static v => new RowVersion(v));

    /// <summary>Maps the <c>Version</c> of <paramref name="builder" />'s aggregate as the concurrency token.</summary>
    /// <param name="builder">The aggregate's builder.</param>
    internal static void Map(EntityTypeBuilder builder) =>
        builder.Property<RowVersion>(Columns.Version).HasConversion(Converter).IsConcurrencyToken();
}
