namespace Rask.Data.Tests;

/// <summary>What a trimaran is painted with: a value object of one text.</summary>
public sealed partial record HullPaint(string Value) : Text(Value, MaxLength: 12);

/// <summary>What a trimaran weighs: a value object of one number.</summary>
public sealed partial record HullWeight(long Value) : Integer(Value, Min: 1);

/// <summary>A trimaran's size: a value object of several values.</summary>
public sealed partial record HullSize(int Length, int Beam) : Value;

/// <summary>What a trimaran sails under.</summary>
public enum TrimaranRig
{
    Sloop,
    Ketch,
}

/// <summary>A draft that says only the name and whether it is insured.</summary>
public sealed record TrimaranDraft(string Name, bool Insured);

/// <summary>A draft that names every kind of member, one it may leave null among them.</summary>
public sealed record TrimaranLine(string Name, string? Motto, string? Trim, bool Insured, TrimaranRig Rig, int Berths, IReadOnlyList<string> Flags);

/// <summary>An edit that names the berths alone.</summary>
public sealed record TrimaranRefit(int Berths);

// An aggregate whose members start somewhere (DraftStartTests): what a create is not given stays where its initializer
// put it, and what an edit does not name stays as stored.
public sealed partial class Trimaran : Aggregate<Guid>
{
    private Trimaran() { } // EF materialization

    public string Name { get; private set; } = "";

    public string? Motto { get; private set; } = "Onward";

    public HullPaint? Trim { get; private set; } = HullPaint.Create("blue");

    public HullWeight Weight { get; private set; } = HullWeight.Create(900);

    public HullSize? Size { get; private set; } = HullSize.Create(12, 8);

    public bool Insured { get; private set; } = true;

    public TrimaranRig Rig { get; private set; } = TrimaranRig.Ketch;

    public int Berths { get; private set; } = 6;

    /// <summary>On no draft: it starts at a <c>false</c> it says itself, which RASK354 asks for and RASKSUP006 answers CA1805 on.</summary>
    public bool LaidUp { get; private set; } = false;

    public decimal? Draught { get; private set; } = 1.5m;

    public int? Crew { get; private set; }

    public IReadOnlyList<string> Flags { get; private set; } = ["Q", "H"];

    public HasMany<Outrigger> Outriggers { get; } = [];

    public static Task<Trimaran> Create(TrimaranDraft d) => Create<Trimaran>(d);

    public static Task<Trimaran> Create(TrimaranLine l) => Create<Trimaran>(l);

    public static Task<Trimaran> Create(CreateRequest r) => Create<Trimaran>(r);

    public void Update(UpdateRequest r) => base.Update(r);

    public void Refit(TrimaranRefit r) => base.Update(r);
}

public sealed class Outrigger : Entity<Guid>
{
    private Outrigger() { } // EF materialization

    public int Litres { get; private set; }

    public bool Watertight { get; private set; } = true;

    public string? Maker { get; private set; } = "yard";
}
