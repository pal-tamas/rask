using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Shapes.Counted;

// A computed reference: the pistol a fueling counts at is the one it was moved to, or the one it was taken at — a getter the
// database keeps as a stored computed column, queried, indexed and covered like any BelongsTo.

/// <summary>A pistol of a station.</summary>
public sealed class Pistol : Aggregate<Guid>
{
    private Pistol() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static Pistol Named(string name) => new() { Name = name };
}

/// <summary>A fueling, taken at one pistol and maybe moved to another, counting at the one it was moved to.</summary>
public sealed class Fueling : Aggregate<Guid>
{
    private Fueling() { } // EF materialization

    public decimal Litres { get; private set; }

    public BelongsTo<Pistol> OriginalPistol { get; private set; }

    public BelongsTo<Pistol>? ModifiedPistol { get; private set; }

    /// <summary>Where it counts: computed by the database, never written.</summary>
    public BelongsTo<Pistol> Pistol => ModifiedPistol ?? OriginalPistol;

    internal static Fueling At(Pistol pistol, decimal litres) => new() { OriginalPistol = pistol, Litres = litres };

    public void MoveTo(Pistol? pistol) => ModifiedPistol = pistol;

    public static void Configure(EntityTypeBuilder<Fueling> builder) =>
        builder.HasIndex(f => f.Pistol).Covering(f => new { f.Litres });
}

/// <summary>The fueling's model under Rask's conventions, to compare with <see cref="HandCounted.HandCountedContext" />.</summary>
public sealed class CountedContext(DbContextOptions<CountedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Pistol>();
        modelBuilder.Entity<Fueling>(Fueling.Configure);
        modelBuilder.ApplyRaskConventions();
    }
}
