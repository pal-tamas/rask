using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// A BelongsTo to a child of another aggregate in TA's fueling shape (ChildBelongsToTests): a dispense counted at one hose
// of a pump island, the hose a child its island holds in order — numbered within that hose, locked by it, gated.

/// <summary>A hose's key, a typed id over a <see cref="Guid" />.</summary>
public readonly partial record struct HoseId(Guid Value);

/// <summary>A pump island: the aggregate holding its hoses, in the order they were fitted.</summary>
public sealed class Island : Aggregate<Guid>, IDeletable
{
    private Island() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<Hose> Hoses { get; } = [];

    public static Island Fitted(string name, params string[] hoses)
    {
        var island = new Island { Name = name };
        foreach (var hose in hoses)
        {
            island.Hoses.Add(Hose.Named(hose));
        }

        return island;
    }

    public void Remove(HoseId hose) => Hoses.RemoveAll(h => h.Id == hose);

    public void Seal(HoseId hose) => Hoses.Single(h => h.Id == hose).Seal();

    public static void Configure(EntityTypeBuilder<Island> builder) => builder.InOrder(i => i.Hoses);
}

/// <summary>One hose of an island: a child, which a dispense elsewhere is counted at.</summary>
public sealed class Hose : Entity<HoseId>
{
    public const string InUse = "A dispense is counted at the hose: it cannot be removed.";

    private Hose() { } // EF materialization

    public string Name { get; private set; } = "";

    public bool Sealed { get; private set; }

    internal static Hose Named(string name) => new() { Name = name };

    internal void Seal() => Sealed = true;

    public static void Configure(EntityTypeBuilder<Hose> builder) => builder.WhenReferenced(InUse);
}

/// <summary>A dispense counted at a hose — TA's <c>Fueling.Pistol</c> — numbered within it by its hour, then its id.</summary>
public sealed class Dispense : Aggregate<Guid>
{
    public const string HoseSealed = "The hose is sealed: nothing is counted at it.";

    private Dispense() { } // EF materialization

    public BelongsTo<Hose>? CountedAt { get; private set; }

    public int Hour { get; private set; }

    public decimal Litres { get; private set; }

    public int? Sequence { get; private set; }

    public static Dispense At(HoseId hose, int hour, decimal litres = 10m) =>
        new() { CountedAt = hose, Hour = hour, Litres = litres };

    public void MoveTo(HoseId hose) => CountedAt = hose;

    public void Correct(decimal litres) => Litres = litres;

    public static void Configure(EntityTypeBuilder<Dispense> builder)
    {
        builder.Numbered(d => d.Sequence, within: d => d.CountedAt, by: d => new { d.Hour, d.Id });
        builder.LockedBy(d => d.CountedAt, (Hose h) => h.Sealed, HoseSealed);
    }
}

/// <summary>The app's own kind of gate, for <see cref="HoseCheck" />.</summary>
public enum HoseModule
{
    Calibration,
}

/// <summary>A check of a hose's meter, the hose it was made at written only while calibration is open.</summary>
public sealed class HoseCheck : Aggregate<Guid>, IVersioned
{
    private HoseCheck() { } // EF materialization

    public string Note { get; private set; } = "";

    public BelongsTo<Hose>? CheckedAt { get; private set; }

    public static HoseCheck Of(string note, HoseId? at) => new() { Note = note, CheckedAt = at };

    public void Describe(string note, HoseId? at)
    {
        Note = note;
        CheckedAt = at;
    }

    public static void Configure(EntityTypeBuilder<HoseCheck> builder) => builder.Gated(c => c.CheckedAt, HoseModule.Calibration);
}

/// <summary>
///     TA's fueling as it is written now: taken at one hose, maybe moved to another, and counted at the one it was moved to —
///     a computed reference to a child, numbered within it.
/// </summary>
public sealed class Reckoning : Aggregate<Guid>
{
    private Reckoning() { } // EF materialization

    public BelongsTo<Hose> OriginalHose { get; private set; }

    public BelongsTo<Hose>? ModifiedHose { get; private set; }

    /// <summary>Where it counts: computed by the database, no foreign key of its own.</summary>
    public BelongsTo<Hose> CountedAt => ModifiedHose ?? OriginalHose;

    public int Hour { get; private set; }

    public int? Sequence { get; private set; }

    public static Reckoning At(HoseId hose, int hour) => new() { OriginalHose = hose, Hour = hour };

    public void MoveTo(HoseId? hose) => ModifiedHose = hose;

    public static void Configure(EntityTypeBuilder<Reckoning> builder) =>
        builder.Numbered(t => t.Sequence, within: t => t.CountedAt, by: t => new { t.Hour, t.Id });
}
