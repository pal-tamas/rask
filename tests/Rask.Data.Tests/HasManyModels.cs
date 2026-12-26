using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>What a part is stowed from; <paramref name="Id" /> is never read, as a new part is made of it.</summary>
public sealed record CargoPartSpec(Guid? Id, string Hold, decimal Tonnes);

// A delivery in parts, its children declared as one HasMany property: written as a form's rows by the generated Update
// (HasManyTests), and one at a time by the cargo's own verbs.
public sealed partial class Cargo : Aggregate<Guid>
{
    private Cargo() { } // EF materialization

    public string Ship { get; private set; } = "";

    public HasMany<CargoPart> Parts { get; } = [];

    public void Update(UpdateRequest r) => base.Update(r);

    public static Cargo Load(string ship, IReadOnlyList<CargoPartSpec> parts)
    {
        var cargo = new Cargo { Ship = ship };
        cargo.StowAll([.. parts]);
        return cargo;
    }

    public CargoPart Stow(string hold, decimal tonnes)
    {
        var part = CargoPart.For(new CargoPartSpec(null, hold, tonnes));
        Parts.Add(part);
        return part;
    }

    public bool Unload(CargoPart part) => Parts.Remove(part);

    public void StowAll(params CargoPartSpec[] parts) => Parts.Add(parts.Select(CargoPart.For));

    public int UnloadLighterThan(decimal tonnes) => Parts.RemoveAll(p => p.Tonnes < tonnes);

    public void UnloadAll() => Parts.Clear();

    // The parts load back in the order the last Update gave them.
    public static void Configure(EntityTypeBuilder<Cargo> builder) => builder.InOrder(c => c.Parts);
}

public sealed class CargoPart : Entity<Guid>
{
    private CargoPart() { } // EF materialization

    public string Hold { get; private set; } = "";

    public decimal Tonnes { get; private set; }

    internal static CargoPart For(CargoPartSpec spec)
    {
        var part = new CargoPart();
        part.Take(spec);
        return part;
    }

    internal void Take(CargoPartSpec spec) => (Hold, Tonnes) = (spec.Hold, spec.Tonnes);

    protected override async IAsyncEnumerable<Problem> Saving()
    {
        if (Tonnes <= 0)
        {
            yield return Problem.At(Tonnes, "A part weighs something.");
        }
    }
}

// A barge whose holds are named, each name once per barge: a unique index over the parent and the name.
public sealed partial class Barge : Aggregate<Guid>
{
    private Barge() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<BargeHold> Holds { get; } = [];

    public void Update(UpdateRequest r) => base.Update(r);

    public static Barge Named(string name, params string[] holds)
    {
        var barge = new Barge { Name = name };
        barge.Holds.Add(holds.Select(BargeHold.Named));
        return barge;
    }
}

public sealed class BargeHold : Entity<Guid>
{
    private BargeHold() { } // EF materialization

    public string Name { get; private set; } = "";

    internal static BargeHold Named(string name) => new() { Name = name };

    public static void Configure(EntityTypeBuilder<BargeHold> builder) => builder.HasIndex("BargeId", nameof(Name)).IsUnique();
}
