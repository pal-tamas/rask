using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Shapes.Counted;

// A computed reference: the tap a draught counts at is the one it was moved to, or the one it was taken at — a getter the
// database keeps as a stored computed column, queried, indexed and covered like any References.

/// <summary>A tap's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct TapId(Guid Value);

/// <summary>A tap of a station.</summary>
public sealed class Tap : Aggregate<TapId>
{
    private Tap() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static Tap Named(string name) => new() { Name = name };
}

/// <summary>A draught, taken at one tap and maybe moved to another, counting at the one it was moved to.</summary>
public sealed class Draught : Aggregate<Guid>
{
    private Draught() { } // EF materialization

    public decimal Litres { get; private set; }

    public References<Tap> OriginalTap { get; private set; }

    public References<Tap>? ModifiedTap { get; private set; }

    /// <summary>Where it counts: computed by the database, never written.</summary>
    public References<Tap> Tap => ModifiedTap ?? OriginalTap;

    internal static Draught At(Tap tap, decimal litres) => new() { OriginalTap = tap, Litres = litres };

    public void MoveTo(Tap? tap) => ModifiedTap = tap;

    public static void Configure(EntityTypeBuilder<Draught> builder) =>
        builder.HasIndex(f => f.Tap).Covering(f => new { f.Litres });
}

/// <summary>The draught's model under Rask's conventions, to compare with <see cref="HandCounted.HandCountedContext" />.</summary>
public sealed class CountedContext(DbContextOptions<CountedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Tap>();
        modelBuilder.Entity<Draught>(Draught.Configure);
        modelBuilder.ApplyRaskConventions();
    }
}
