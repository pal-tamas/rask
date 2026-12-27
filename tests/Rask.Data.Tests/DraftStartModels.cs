namespace Rask.Data.Tests;

/// <summary>What a trimaran is painted with: a value object of one text.</summary>
public sealed partial record HullPaint(string Value) : Text(Value, MaxLength: 12);

/// <summary>A draft that says only the name and whether it is insured.</summary>
public sealed record TrimaranDraft(string Name, bool Insured);

// An aggregate whose members start somewhere (DraftStartTests): what a create is not given stays where its initializer
// put it.
public sealed partial class Trimaran : Aggregate<Guid>
{
    private Trimaran() { } // EF materialization

    public string Name { get; private set; } = "";

    public string? Motto { get; private set; } = "Onward";

    public HullPaint? Trim { get; private set; } = HullPaint.Create("blue");

    public bool Insured { get; private set; } = true;

    public static Task<Trimaran> Create(TrimaranDraft d) => Create<Trimaran>(d);

    public static Task<Trimaran> Create(CreateRequest r) => Create<Trimaran>(r);
}
