using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests.Shapes.ChildReferenced;

// A reference to a child of another aggregate, before and after: a bake held its tray's id and the relationship TA's
// fueling configures for its pistol — HasOne<Pistol>().WithMany().HasForeignKey(…).OnDelete(NoAction) — and now holds one
// BelongsTo<OvenTray>. The oven and its trays are the same on both sides.

/// <summary>An oven tray's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct OvenTrayId(Guid Value);

/// <summary>An oven: the aggregate holding its trays.</summary>
public sealed class Oven : Aggregate<Guid>
{
    private Oven() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<OvenTray> Trays { get; } = [];

    internal static Oven Named(string name, int slots)
    {
        var oven = new Oven { Name = name };
        for (var slot = 1; slot <= slots; slot++)
        {
            oven.Trays.Add(OvenTray.At(slot));
        }

        return oven;
    }
}

/// <summary>One tray of an oven: a child, which a bake elsewhere names.</summary>
public sealed class OvenTray : Entity<OvenTrayId>
{
    private OvenTray() { } // EF materialization

    public int Slot { get; private set; }

    internal static OvenTray At(int slot) => new() { Id = OvenTrayId.Create(), Slot = slot };
}

/// <summary>A bake on one tray, or on none yet: its tray a reference.</summary>
public sealed class Bake : Aggregate<Guid>
{
    private Bake() { } // EF materialization

    public decimal Kilos { get; private set; }

    public BelongsTo<OvenTray>? Tray { get; private set; }

    internal static Bake On(OvenTrayId tray, decimal kilos) => new() { Tray = tray, Kilos = kilos };
}

/// <summary>The same model with the tray a <c>BelongsTo</c>: nothing configured.</summary>
public sealed class ChildReferencedContext(DbContextOptions<ChildReferencedContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        ModelRegistry.ApplyConventions(configurationBuilder);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Oven>();
        modelBuilder.Entity<Bake>();
        modelBuilder.ApplyRaskConventions();
    }
}
