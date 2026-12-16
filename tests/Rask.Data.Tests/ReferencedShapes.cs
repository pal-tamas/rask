using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;

namespace Rask.Data.Tests.Shapes.Referenced;

// Linked into Rask.Providers.E2E.Tests as well: Shapes.HandReferenced's quarry, its references now References.

/// <summary>An excavator's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct ExcavatorId(Guid Value);

/// <summary>A quarry: an aggregate others refer to.</summary>
public sealed class Quarry : Aggregate<Guid>
{
    private Quarry() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static Quarry Named(string name) => new() { Name = name };
}

/// <summary>An excavator, kept at one quarry or none.</summary>
public sealed class Excavator : Aggregate<ExcavatorId>
{
    private Excavator() { } // EF materialization

    public string Make { get; private set; } = "";

    public References<Quarry>? Quarry { get; private set; }

    internal static Excavator Made(string make, Quarry? quarry) =>
        new() { Make = make, Quarry = quarry };
}

/// <summary>A dig: always by one excavator, its spoil dumped at a quarry or not yet.</summary>
public sealed class Dig : Aggregate<Guid>
{
    private Dig() { } // EF materialization

    public decimal Tonnes { get; private set; }

    public References<Excavator> Excavator { get; private set; }

    public References<Quarry>? DumpedAt { get; private set; }

    internal static Dig By(ExcavatorId excavator, decimal tonnes) =>
        new() { Excavator = excavator, Tonnes = tonnes };

    public void Dump(Quarry quarry) => DumpedAt = quarry;
}

/// <summary>
///     The quarry's model under Rask's conventions: each References mapped as the relationship it stands for, the dig's
///     excavator keeping the <c>OnDelete(Restrict)</c> its hand-written model stated, as an app keeps that line.
/// </summary>
public sealed class ReferencedQuarryContext(DbContextOptions<ReferencedQuarryContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Quarry>();
        modelBuilder.Entity<Excavator>();
        var dig = modelBuilder.Entity<Dig>();
        modelBuilder.ApplyRaskConventions();
        dig.Reference(d => d.Excavator).OnDelete(DeleteBehavior.Restrict);
    }
}

/// <summary>
///     <see cref="ReferencedQuarryContext" /> under TA's rule — EF Core's foreign-key index convention removed for the whole
///     model — after the move to <c>References</c> (RASK269) deleted each lone <c>HasIndex(x =&gt; x.ExcavatorId)</c>: the
///     references' columns are indexed all the same.
/// </summary>
public sealed class OwnIndexesQuarryContext(DbContextOptions<OwnIndexesQuarryContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        ModelRegistry.ApplyConventions(configurationBuilder);
        configurationBuilder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Quarry>();
        modelBuilder.Entity<Excavator>();
        var dig = modelBuilder.Entity<Dig>();
        modelBuilder.ApplyRaskConventions();
        dig.Reference(d => d.Excavator).OnDelete(DeleteBehavior.Restrict);
    }
}
