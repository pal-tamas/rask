using Microsoft.AspNetCore.Authorization;
using Rask.Values;

namespace Rask.Data.Tests;

// A partial aggregate whose public methods are operations and whose non-public factory is born through its generated
// entry; sealing it takes a captain or an admiral, planning one an admiral (OperationEntryTests).
public sealed partial class Expedition : Aggregate<Guid>
{
    private Expedition() { } // EF materialization

    public string Title { get; private set; } = "";

    public int Seats { get; private set; }

    public bool Sealed { get; private set; }

    public string? Remark { get; private set; }

    public void Book(int seats) => Seats = seats;

    [Authorize(Roles = "Captain,Admiral")]
    public void Seal() => Sealed = true;

    // F-09: kept, cleared or set — a form's empty field keeps it.
    public void Annotate(Change<string?> remark) => Remark = remark.Applied(Remark);

    public async Task Rename(string title)
    {
        await Task.Yield();
        if (Sealed)
        {
            throw new TestRefusal("A sealed expedition keeps its name.", nameof(Title));
        }

        Title = title;
    }

    // Every save takes the expeditions' lock without waiting, so a test that holds it sees whether a run took it.
    protected override async IAsyncEnumerable<Problem> Saving()
    {
        await using var turn = await Db.Lock(Lock).For(TimeSpan.Zero);
        if (Seats is < 1 or > 100)
        {
            yield return Problem.At(Seats, "An expedition takes 1 to 100 seats.");
        }

        if (Sealed && Seats > 50)
        {
            yield return Problem.At(Seats, "A sealed expedition takes at most 50.");
        }
    }

    internal const string Lock = "expeditions";

    // A sealed expedition is kept: what its delete, and the editor's Delete before it asks, refuse. Only an admiral deletes one.
    [Authorize(Roles = "Admiral")]
    protected override async IAsyncEnumerable<Problem> Deleting()
    {
        if (Sealed)
        {
            yield return Problem.Whole("A sealed expedition is kept.");
        }
    }

    [Authorize(Roles = "Admiral")]
    public static Task<Expedition> Plan(string title, int seats) => Create<Expedition>(() => new Expedition { Title = title, Seats = seats });

    // The tests' own way to a stored expedition, past the factory's roles.
    internal static Expedition Planned(string title, int seats) => new() { Title = title, Seats = seats };

    public new void Delete() => base.Delete();

    public static void Configure(Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<Expedition> builder)
    {
        builder.Property(e => e.Title).HasMaxLength(10);
        builder.Property(e => e.Remark).HasMaxLength(20);
    }
}
