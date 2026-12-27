using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>Where a catamaran starts, worked out each time: what generated code cannot say again.</summary>
internal static class CatamaranStart
{
    public static string Motto => "Onward";

    public static string Paint => "blue";

    public static string Maker => "yard";

    public static bool Insured => true;

    public static int Berths => 6;
}

/// <summary>What a catamaran carries: a value object of several values, each of which may be missing.</summary>
public sealed partial record CatamaranStores(string? Water, string? Fuel) : Value;

// An aggregate whose members start where its CreateRequest cannot (UnsaidStartTests): the clock, a new id, a computed static.
public sealed partial class Catamaran : Aggregate<Guid>
{
    private Catamaran() { } // EF materialization

    public string Name { get; private set; } = "";

    public string? Motto { get; private set; } = CatamaranStart.Motto;

    public string Maker { get; private set; } = CatamaranStart.Maker;

#pragma warning disable RASK380 // what a save stores for the box left alone is what these tests ask
    public bool Insured { get; private set; } = CatamaranStart.Insured;
#pragma warning restore RASK380

    public Guid? Papers { get; private set; } = Guid.NewGuid();

    public DateTimeOffset? LaunchedAt { get; private set; } = Clock.Now;

    public HullPaint? Trim { get; private set; } = HullPaint.Create(CatamaranStart.Paint);

    public CatamaranStores? Stores { get; private set; } = CatamaranStores.Create(CatamaranStart.Paint, null);

    public int Berths { get; private set; } = CatamaranStart.Berths;

    public HasMany<Daggerboard> Boards { get; } = [];

    public static Task<Catamaran> Create(CreateRequest r) => Create<Catamaran>(r);

    public void Update(UpdateRequest r) => base.Update(r);
}

public sealed class Daggerboard : Entity<Guid>
{
    private Daggerboard() { } // EF materialization

    public int Length { get; private set; }

#pragma warning disable RASK380 // what a save stores for the box left alone is what these tests ask
    public bool Raised { get; private set; } = CatamaranStart.Insured;
#pragma warning restore RASK380

    public string? Maker { get; private set; } = CatamaranStart.Maker;

    public CatamaranStores? Stores { get; private set; } = CatamaranStores.Create(CatamaranStart.Paint, null);
}

/// <summary>A tender kept at the house jetty unless it says otherwise: a reference that starts somewhere.</summary>
public sealed partial class Tender : Aggregate<Guid>
{
    private Tender() { } // EF materialization

    public string Name { get; private set; } = "";

    public BelongsTo<Jetty>? Home { get; private set; } = Jetty.HouseId;

    public static Task<Tender> Create(CreateRequest r) => Create<Tender>(r);
}

/// <summary>A buoy whose light and call sign only the tachograph module may write, and which both start somewhere.</summary>
public sealed partial class LitBuoy : Aggregate<Guid>
{
    private LitBuoy() { } // EF materialization

    public string Name { get; private set; } = "";

    public string? Light { get; private set; } = "white";

    public string? CallSign { get; private set; } = CatamaranStart.Motto;

    public static Task<LitBuoy> Create(CreateRequest r) => Create<LitBuoy>(r);

    public static void Configure(EntityTypeBuilder<LitBuoy> b)
    {
        b.Gated(x => x.Light, TruckModule.Tachograph);
        b.Gated(x => x.CallSign, TruckModule.Tachograph);
    }
}
