using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests.Quays;

// The two shapes of an app's link tables: ids alone in a table of Rask's own naming, and the table of an app whose links had a class,
// with an id of their own and one owner a target.

/// <summary>A harbour lamp a mast may carry.</summary>
public sealed partial class QuayLamp : Aggregate<QuayLampId>
{
    public string Name { get; private set; } = "";

    public static Task<QuayLamp> Create(string name) => Create<QuayLamp>(() => new QuayLamp { Name = name });

    public new void Delete() => base.Delete();
}

/// <summary>A round of lamps to look after: any number of them, or none yet.</summary>
public sealed partial class LampRound : Aggregate<LampRoundId>
{
    public BelongsToMany<QuayLamp> Lamps { get; } = [];

    public static Task<LampRound> Create(IReadOnlyList<QuayLampId> lamps) => Create<LampRound>(() =>
    {
        var round = new LampRound();
        round.Lamps.Set(lamps);
        return round;
    });

    public void Visit(IReadOnlyList<QuayLampId> lamps) => Lamps.Set(lamps);

    public void Add(QuayLampId lamp) => Lamps.Add(lamp);

    public new void Delete() => base.Delete();
}

/// <summary>A mast, whose lamps hang on no other: the table and the row ids of an app that had a class for them.</summary>
public sealed partial class QuayMast : Aggregate<QuayMastId>
{
    public const string LampTaken = "The lamp hangs on another mast.";

    public BelongsToMany<QuayLamp> Lamps { get; } = [];

    public static Task<QuayMast> Create(IReadOnlyList<QuayLampId> lamps) => Create<QuayMast>(() =>
    {
        var mast = new QuayMast();
        mast.Lamps.Set(lamps);
        return mast;
    });

    public void Hang(IReadOnlyList<QuayLampId> lamps) => Lamps.Set(lamps);

    public static void Configure(EntityTypeBuilder<QuayMast> b) =>
        b.Reference(m => m.Lamps)
            .ToTable("MastLamp", "mastId", "lampId")
            .KeepsRowId("id")
            .Unique(LampTaken, "MastLamp_lampId_key");
}
