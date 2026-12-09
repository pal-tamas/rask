using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Rask.Data.Tests;

/// <summary>A row of the cabinet form's shelves: its <paramref name="Id" /> names a saved one, none a new one.</summary>
public sealed record ShelfRow(Guid? Id, string Label, int Slots);

/// <summary>A row that names a member no shelf has.</summary>
public sealed record ShelfColourRow(Guid? Id, string Colour);

// A cabinet whose shelves are what its form's rows say (NestedChildrenTests): Set(rows) writes them, a sealed shelf
// refuses a change and its removal through its own rules, and a label is a shelf's alone within the cabinet.
public sealed class Cabinet : Aggregate<Guid>
{
    internal const string LabelTaken = "This label is on another shelf of the cabinet.";

    private Cabinet() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<CabinetShelf> Shelves { get; } = [];

    internal static Cabinet Of(string name, params ShelfRow[] shelves)
    {
        var cabinet = new Cabinet { Name = name };
        _ = cabinet.Shelves.Set(shelves);
        return cabinet;
    }

    public void Arrange(IReadOnlyList<ShelfRow> shelves) => _ = Shelves.Set(shelves);

    // A new shelf's label starts with the cabinet's own: what the factory needs of the parent.
    public SyncResult<CabinetShelf> ArrangeLabelled(IReadOnlyList<ShelfRow> shelves) =>
        Shelves.Set(shelves, row => CabinetShelf.Labelled(Name, row));

    public void Paint(IReadOnlyList<ShelfColourRow> shelves) => _ = Shelves.Set(shelves);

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

    internal static CabinetShelf Labelled(string cabinet, ShelfRow row) => new() { Label = cabinet + " " + row.Label, Slots = row.Slots };

    internal void Seal() => Sealed = true;

    // Sealing is the one change a sealed shelf takes.
    protected override async IAsyncEnumerable<Problem> ChangeRules()
    {
        if (Sealed && IsChanged(except: () => Sealed))
        {
            yield return Problem.Whole(SealedStaysAsItIs);
        }
    }

    protected override async IAsyncEnumerable<Problem> DeletionRules()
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
public sealed partial class Pantry : Aggregate<Guid>, IVersioned, IUpdatable
{
    private Pantry() { } // EF materialization

    public string Name { get; private set; } = "";

    public HasMany<PantryJar> Jars { get; } = [];
}

public sealed class PantryJar : Entity<Guid>
{
    private PantryJar() { } // EF materialization

    public string Label { get; private set; } = "";

    public int Grams { get; private set; }
}
