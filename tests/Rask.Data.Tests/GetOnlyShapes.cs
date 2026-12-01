using Microsoft.EntityFrameworkCore;
using Referenced = Rask.Data.Tests.Shapes.Referenced;

namespace Rask.Data.Tests.Shapes.GetOnly;

// Linked into Rask.Providers.E2E.Tests as well: one meter written { get; } and the same meter written { get; private set; },
// mapped to the same table, so EF Core's migration differ can say there is nothing between them on every provider.

/// <summary>How a meter shows what it reads.</summary>
public enum MeterKind
{
    Analog,
    Digital,
}

/// <summary>A meter's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct MeterId(Guid Value);

/// <summary>A one-value value object, its column the property's own.</summary>
public sealed record MeterLabel(string Value);

/// <summary>A value object of two values that only its constructor sets.</summary>
public sealed class MeterBounds : ValueObject
{
    private MeterBounds() { } // EF materialization

    public MeterBounds(int low, int high)
    {
        Low = low;
        High = high;
    }

    public int Low { get; }

    public int High { get; }

    protected override IEnumerable<object?> EqualityComponents()
    {
        yield return Low;
        yield return High;
    }
}

/// <summary>
///     A data-shaped meter: nothing in it assigns a value, so every one is <c>{ get; }</c> — the generated Create and Update make and
///     edits it, and EF Core loads it, through the backing fields.
/// </summary>
public sealed class Meter : Aggregate<MeterId>, IUpdatable, IDeletable
{
    public string Serial { get; }

    public int Range { get; }

    public int? Limit { get; }

    public decimal Scale { get; }

    public MeterKind Kind { get; }

    public MeterKind? Fallback { get; }

    public MeterLabel Label { get; }

    public MeterLabel? Note { get; }

    public MeterId? Spare { get; }

    public MeterBounds Bounds { get; }

    public BelongsTo<Referenced.Quarry>? Site { get; }

    /// <summary>Computed from the others: never a column.</summary>
    public string Display => Serial + " (" + Kind + ")";
}

/// <summary>The same meter with every value behind a private setter.</summary>
public sealed class SettableMeter : Aggregate<MeterId>
{
    private SettableMeter() { } // EF materialization

    public string Serial { get; private set; } = "";

    public int Range { get; private set; }

    public int? Limit { get; private set; }

    public decimal Scale { get; private set; }

    public MeterKind Kind { get; private set; }

    public MeterKind? Fallback { get; private set; }

    public MeterLabel Label { get; private set; } = new("");

    public MeterLabel? Note { get; private set; }

    public MeterId? Spare { get; private set; }

    public SettableBounds Bounds { get; private set; } = new(0, 0);

    public BelongsTo<Referenced.Quarry>? Site { get; private set; }

    public string Display => Serial + " (" + Kind + ")";
}

/// <summary>The bounds with private setters.</summary>
public sealed class SettableBounds : ValueObject
{
    private SettableBounds() { } // EF materialization

    public SettableBounds(int low, int high)
    {
        Low = low;
        High = high;
    }

    public int Low { get; private set; }

    public int High { get; private set; }

    protected override IEnumerable<object?> EqualityComponents()
    {
        yield return Low;
        yield return High;
    }
}

/// <summary>The meter written <c>{ get; }</c>, as Rask maps it, in the table both meters share.</summary>
public sealed class GetOnlyMeterContext(DbContextOptions<GetOnlyMeterContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Referenced.Quarry>();
        modelBuilder.Entity<Meter>(e =>
        {
            e.ToTable("meters");
            ValueObjectColumn.Map(e.Property(x => x.Label), (MeterLabel v) => v.Value);
            ValueObjectColumn.Map(e.Property(x => x.Note), (MeterLabel v) => v.Value);
            e.ComplexProperty(x => x.Bounds);
        });
        modelBuilder.ApplyRaskConventions();
    }
}

/// <summary>The meter written <c>{ get; private set; }</c>, in the same table.</summary>
public sealed class SettableMeterContext(DbContextOptions<SettableMeterContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Referenced.Quarry>();
        modelBuilder.Entity<SettableMeter>(e =>
        {
            e.ToTable("meters");
            ValueObjectColumn.Map(e.Property(x => x.Label), (MeterLabel v) => v.Value);
            ValueObjectColumn.Map(e.Property(x => x.Note), (MeterLabel v) => v.Value);
            e.ComplexProperty(x => x.Bounds);
        });
        modelBuilder.ApplyRaskConventions();
    }
}
