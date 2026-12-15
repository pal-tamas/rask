using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

// A cabinet whose shelves are what its form's rows say (NestedChildrenTests): its generated Update writes them, a sealed
// shelf refuses a change and its removal through its own rules, and a label is a shelf's alone within the cabinet.
public sealed partial class Cabinet : Aggregate<Guid>
{
    internal const string LabelTaken = "This label is on another shelf of the cabinet.";

    private Cabinet() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<CabinetShelf> Shelves { get; } = [];

    public void Update(UpdateRequest r) => base.Update(r);

    internal static Cabinet Of(string name, params (string Label, int Slots)[] shelves)
    {
        var cabinet = new Cabinet { Name = name };
        cabinet.Shelves.Add(shelves.Select(static s => CabinetShelf.Of(s.Label, s.Slots)));
        return cabinet;
    }

    public void Seal(Guid shelf) => Shelves.Single(s => s.Id == shelf).Seal();
}

public sealed class CabinetShelf : Entity<Guid>
{
    internal const string SealedStaysAsItIs = "A sealed shelf stays as it is.";
    internal const string SealedStaysIn = "A sealed shelf stays in the cabinet.";

    private CabinetShelf() { } // EF materialization

    public string Label { get; private set; } = "";

    public int Slots { get; private set; }

    public bool Sealed { get; private set; }

    internal static CabinetShelf Of(string label, int slots) => new() { Label = label, Slots = slots };

    internal void Seal() => Sealed = true;

    // Sealing is the one change a sealed shelf takes.
    protected override async IAsyncEnumerable<Problem> Updating(Changes changed)
    {
        if (Sealed && changed.AnyExcept(() => Sealed))
        {
            yield return Problem.Whole(SealedStaysAsItIs);
        }
    }

    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (Sealed)
        {
            yield return Problem.Whole(SealedStaysIn);
        }
    }

    public static void Configure(EntityTypeBuilder<CabinetShelf> builder) =>
        builder.HasIndex("CabinetId", nameof(Label)).IsUnique().HasAnnotation(UniqueViolation.MessageAnnotation, Cabinet.LabelTaken);
}

// A pantry that writes no Create and no Update of its own: both are generated, its jars rows of each — and, declared
// partial, it has the requests a form binds.
public sealed partial class Pantry : Aggregate<Guid>
{
    private Pantry() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<PantryJar> Jars { get; } = [];

    public static Task<Pantry> Create(CreateRequest r) => Create<Pantry>(r);
    public void Update(UpdateRequest r) => base.Update(r);
}

public sealed class PantryJar : Entity<Guid>
{
    private PantryJar() { } // EF materialization

    public string Label { get; private set; } = "";

    public int Grams { get; private set; }
}
