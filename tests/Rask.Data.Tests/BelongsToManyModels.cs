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

/// <summary>A light of one harbour, a tenant's.</summary>
public sealed partial class HarbourLight : Aggregate<HarbourLightId>, IBelongsTo<GuidShop>
{
    public string Name { get; private set; } = "";

    public static Task<HarbourLight> Create(string name) => Create<HarbourLight>(() => new HarbourLight { Name = name });

    public new void Delete() => base.Delete();
}

/// <summary>A watch over lights of the same harbour.</summary>
public sealed partial class LightWatch : Aggregate<LightWatchId>, IBelongsTo<GuidShop>
{
    public BelongsToMany<HarbourLight> Lights { get; } = [];

    public static Task<LightWatch> Create(IReadOnlyList<HarbourLightId> lights) => Create<LightWatch>(() =>
    {
        var watch = new LightWatch();
        watch.Lights.Set(lights);
        return watch;
    });

    public void Watch(IReadOnlyList<HarbourLightId> lights) => Lights.Set(lights);
}

/// <summary>A lamp that may be taken down while rounds and posts name it.</summary>
public sealed partial class LooseLamp : Aggregate<LooseLampId>
{
    public string Name { get; private set; } = "";

    public static Task<LooseLamp> Create(string name) => Create<LooseLamp>(() => new LooseLamp { Name = name });

    public new void Delete() => base.Delete();
}

/// <summary>A post that lets a lamp go with its row: any of the spare ones, and all but the last of those it burns.</summary>
public sealed partial class LampPost : Aggregate<LampPostId>
{
    public BelongsToOneOrMany<LooseLamp> Burning { get; } = [];

    public BelongsToMany<LooseLamp> Spares { get; } = [];

    public static Task<LampPost> Create(IReadOnlyList<LooseLampId> burning, IReadOnlyList<LooseLampId> spares) => Create<LampPost>(() =>
    {
        var post = new LampPost();
        post.Burning.Set(burning);
        post.Spares.Set(spares);
        return post;
    });

    public static void Configure(EntityTypeBuilder<LampPost> b)
    {
        b.Reference(p => p.Burning).ClearsOnDelete();
        b.Reference(p => p.Spares).ClearsOnDelete();
    }
}

/// <summary>A pier whose slips — parts of it — each show one lamp at least and are one at least themselves.</summary>
public sealed partial class SlipPier : Aggregate<SlipPierId>
{
    public HasOneOrMany<Slip> Slips { get; } = [];

    public static Task<SlipPier> Create(IReadOnlyList<IReadOnlyList<QuayLampId>> slips) => Create<SlipPier>(() =>
    {
        var pier = new SlipPier();
        pier.Slips.Add(slips.Select(Slip.Of));
        return pier;
    });

    public void Darken(SlipId slip) => Slips.Single(j => j.Id == slip).Darken();

    public void Light(SlipId slip, IReadOnlyList<QuayLampId> lamps) => Slips.Single(j => j.Id == slip).Light(lamps);
}

/// <summary>A slip of a pier.</summary>
public sealed partial class Slip : Entity<SlipId>
{
    public BelongsToOneOrMany<QuayLamp> Lamps { get; } = [];

    internal void Darken() => Lamps.Clear();

    internal void Light(IReadOnlyList<QuayLampId> lamps) => Lamps.Set(lamps);

    internal static Slip Of(IReadOnlyList<QuayLampId> lamps)
    {
        var slip = new Slip();
        slip.Lamps.Set(lamps);
        return slip;
    }
}

/// <summary>A depot of one harbour, whose lamps are parts of it.</summary>
public sealed partial class LampDepot : Aggregate<LampDepotId>, IBelongsTo<GuidShop>
{
    public HasMany<DepotLamp> Lamps { get; } = [];

    public static Task<LampDepot> Create(IReadOnlyList<string> lamps) => Create<LampDepot>(() =>
    {
        var depot = new LampDepot();
        depot.Lamps.Add(lamps.Select(DepotLamp.Named));
        return depot;
    });

    public void Scrap(DepotLampId lamp) => Lamps.Remove(Lamps.Single(l => l.Id == lamp));

    public new void Delete() => base.Delete();
}

/// <summary>A lamp of a depot, on one mast at most.</summary>
public sealed partial class DepotLamp : Entity<DepotLampId>
{
    public string Name { get; private set; } = "";

    public HasOne<DepotMast> Mast { get; }

    internal static DepotLamp Named(string name) => new() { Name = name };
}

/// <summary>A mast that carries lamps of the depots, each lamp on one.</summary>
public sealed partial class DepotMast : Aggregate<DepotMastId>, IBelongsTo<GuidShop>
{
    public string Name { get; private set; } = "";

    public BelongsToOneOrMany<DepotLamp> Lamps { get; } = [];

    public static Task<DepotMast> Create(CreateRequest r) => Create<DepotMast>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public new void Delete() => base.Delete();

    public static void Configure(EntityTypeBuilder<DepotMast> b) => b.Reference(m => m.Lamps).Unique();
}

/// <summary>A round of depot lamps, one at least, that lets a scrapped lamp go.</summary>
public sealed partial class DepotRound : Aggregate<DepotRoundId>, IBelongsTo<GuidShop>
{
    public BelongsToOneOrMany<DepotLamp> Lamps { get; } = [];

    public static Task<DepotRound> Create(CreateRequest r) => Create<DepotRound>(r);

    public static void Configure(EntityTypeBuilder<DepotRound> b) => b.Reference(r => r.Lamps).ClearsOnDelete();
}
