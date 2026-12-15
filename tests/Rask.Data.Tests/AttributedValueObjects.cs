using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>Value objects whose columns EF's [Precision] on the property, or its Configure, shapes over their own declaration.</summary>
public sealed class Granary : Aggregate<int>, IUpdatable
{
    private Granary() { }

    public RigDriver Keeper { get; private set; }

    public RigDriver Deputy { get; private set; }

#pragma warning disable RASK128 // the attribute disagrees with RigLitres' own facets on purpose — it is what is tested
    [Precision(12, 3)]
    public RigLitres Stock { get; private set; }
#pragma warning restore RASK128

    public RigChip Badge { get; private set; }

#pragma warning disable RASK128 // Configure disagrees with RigDriver's MaxLength: 20 on purpose — it is what is tested
    public static void Configure(EntityTypeBuilder<Granary> builder)
    {
        builder.Property(g => g.Keeper).HasMaxLength(50);
        builder.Property(g => g.Deputy).HasMaxLength(10);
    }
#pragma warning restore RASK128
}
