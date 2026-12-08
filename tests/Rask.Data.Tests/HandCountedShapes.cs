using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Shapes.HandCounted;

// Shapes.Counted as an app writes it today: the ids by hand, their relationships configured, and the pistol a fueling counts
// at declared with b.Computed over a { get; private set; } property. The same names, in a namespace of their own.

/// <summary>A pistol, written by hand.</summary>
public sealed class Pistol
{
    public Guid Id { get; set; }

    public string Name { get; set; } = "";
}

/// <summary>A fueling holding its pistols' ids, and the one it counts at as a declared computed column.</summary>
public sealed class Fueling
{
    public Guid Id { get; set; }

    public decimal Litres { get; set; }

    public Guid OriginalPistolId { get; set; }

    public Guid? ModifiedPistolId { get; set; }

    public Guid PistolId { get; private set; }
}

/// <summary>The hand-written model: the two relationships as <c>HasOne&lt;T&gt;().WithMany()</c>, the third column computed.</summary>
public sealed class HandCountedContext(DbContextOptions<HandCountedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Pistol>();
        modelBuilder.Entity<Fueling>(b =>
        {
            b.HasOne<Pistol>().WithMany().HasForeignKey(f => f.OriginalPistolId).OnDelete(DeleteBehavior.NoAction);
            b.HasOne<Pistol>().WithMany().HasForeignKey(f => f.ModifiedPistolId).OnDelete(DeleteBehavior.NoAction);
            b.Computed(f => f.PistolId, f => f.ModifiedPistolId ?? f.OriginalPistolId);
            b.HasIndex(f => f.PistolId).Covering(f => new { f.Litres });
        });
        modelBuilder.ApplyRaskConventions();
    }
}
