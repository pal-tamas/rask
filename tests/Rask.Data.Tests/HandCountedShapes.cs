using Microsoft.EntityFrameworkCore;
using TapId = Rask.Data.Tests.Shapes.Counted.TapId;

namespace Rask.Data.Tests.Shapes.HandCounted;

// Shapes.Counted as an app writes it today: the ids by hand, their relationships configured, and the tap a draught counts
// at declared with b.Computed over a { get; private set; } property. The same names, in a namespace of their own.

/// <summary>A tap, written by hand.</summary>
public sealed class Tap
{
    public TapId Id { get; set; }

    // The Version every aggregate keeps, which the counted tap has as one.
    public RowVersion Version { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>A draught holding its taps' ids, and the one it counts at as a declared computed column.</summary>
public sealed class Draught
{
    public Guid Id { get; set; }

    public RowVersion Version { get; set; }

    public decimal Litres { get; set; }

    public TapId OriginalTapId { get; set; }

    public TapId? ModifiedTapId { get; set; }

    public TapId TapId { get; private set; }
}

/// <summary>The hand-written model: the two relationships as <c>HasOne&lt;T&gt;().WithMany()</c>, the third column computed.</summary>
public sealed class HandCountedContext(DbContextOptions<HandCountedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tap>().Property(t => t.Version).IsConcurrencyToken();
        modelBuilder.Entity<Draught>(b =>
        {
            b.Property(f => f.Version).IsConcurrencyToken();
            b.HasOne<Tap>().WithMany().HasForeignKey(f => f.OriginalTapId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<Tap>().WithMany().HasForeignKey(f => f.ModifiedTapId).OnDelete(DeleteBehavior.NoAction);
            b.Computed(f => f.TapId, f => f.ModifiedTapId ?? f.OriginalTapId);
            b.HasIndex(f => f.TapId).Covering(f => new { f.Litres });
        });
        modelBuilder.ApplyRaskConventions();
    }
}
