namespace Rask.Data.Tests;

// A filed return: the aggregate whose own business state holds the fills it claims (HeldByTests).
public sealed class LedgerReturn : Aggregate<Guid>, IVersioned
{
    private LedgerReturn() { } // EF materialization

    public string Name { get; private set; } = "";

    public static LedgerReturn Named(string name) => new() { Name = name };

    public new void Delete() => base.Delete();
}

// A fill a filed return may hold: while held it neither changes (but for its HeldBy) nor goes — the Eszaf shape.
public sealed class HeldFill : Aggregate<Guid>, IVersioned
{
    public const string Kept = "A filed return holds it: it cannot change.";
    public const string Stays = "A filed return holds it: it cannot be deleted.";
    public const string NewHeld = "A new fill is held by nothing yet.";

    private readonly List<HeldFillPart> _parts = [];

    private HeldFill() { } // EF materialization

    public decimal Litres { get; private set; }

    public BelongsTo<LedgerReturn>? HeldBy { get; private set; }

    public IReadOnlyCollection<HeldFillPart> Parts => _parts;

    // What Updating(changed) was told last, for the tests to read: changed.Has(() => Litres), changed.Has(() => Parts).
    internal static (bool Litres, bool Parts, bool Anything)? Seen { get; set; }

    public static HeldFill Of(decimal litres) => new() { Litres = litres };

    public static HeldFill HeldFrom(decimal litres, LedgerReturn filed) =>
        new() { Litres = litres, HeldBy = filed };

    public void Correct(decimal litres) => Litres = litres;

    public void Split(decimal litres) => _parts.Add(HeldFillPart.Of(litres));

    // The filed return's step, reached from its ReturnFiled handler: the fill's own state, set by the fill's own step.
    public void HoldFor(LedgerReturn filed) => HeldBy = filed;

    public void Release() => HeldBy = null;

    protected override async IAsyncEnumerable<Problem> Creating()
    {
        if (HeldBy is not null)
        {
            yield return Problem.Whole(NewHeld);
        }
    }

    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        Seen = (changed.Has(() => Litres), changed.Has(() => Parts), changed.AnyExcept());
        if (HeldBy is not null && changed.AnyExcept(() => HeldBy))
        {
            yield return Problem.Whole(Kept);
        }
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (HeldBy is not null)
        {
            yield return Problem.Whole(Stays);
        }
    }

    public new void Delete() => base.Delete();
}

// A part of a fill: a change to one is a change of the fill's Parts.
public sealed class HeldFillPart : Entity<Guid>
{
    private HeldFillPart() { } // EF materialization

    public decimal Litres { get; private set; }

    internal static HeldFillPart Of(decimal litres) => new() { Litres = litres };
}
