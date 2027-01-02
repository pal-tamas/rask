namespace Rask.Data.Tests;

// An aggregate updated a member at a time (PartialUpdateTests): one member of each kind a request holds, a list of children,
// and an opener that reads what it is given.
public sealed partial class Barkentine : Aggregate<Guid>
{
    /// <summary>What a barkentine of no masts is refused as.</summary>
    public const string Mastless = "A barkentine has a mast.";

    private Barkentine() { } // EF materialization

    public string Name { get; private set; } = "";

    public HullPaint Paint { get; private set; }

    public int Masts { get; private set; }

    public bool Laden { get; private set; }

    public string? Motto { get; private set; }

    public HullSize? Size { get; private set; }

    public BelongsTo<Roadstead>? Home { get; private set; }

    public HasMany<BarkentineSail> Sails { get; } = [];

    public static Task<Barkentine> Create(CreateRequest r) => Create<Barkentine>(r);

    public void Update(UpdateRequest r)
    {
        Conflict.When(r.Masts < 1, Mastless);
        base.Update(r);
    }
}

public sealed class BarkentineSail : Entity<Guid>
{
    private BarkentineSail() { } // EF materialization

    public string Cloth { get; private set; } = "";

    public int Area { get; private set; }

    public bool Set { get; private set; } = true;

    public string? Maker { get; private set; }
}
