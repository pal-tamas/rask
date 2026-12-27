using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// Keyed by a plain Guid, holding a child keyed by one: neither writes its own Id.
public sealed class KeyedLedger : Aggregate<Guid>
{
    private KeyedLedger() { }

    public string Name { get; private set; } = "";

    public HasMany<LedgerTick> Marks { get; } = [];

    public static KeyedLedger Named(string name) => new() { Name = name };

    public LedgerTick Mark(string note)
    {
        var mark = LedgerTick.Noting(note);
        Marks.Add(mark);
        return mark;
    }
}

public sealed class LedgerTick : Entity<Guid>
{
    private LedgerTick() { }

    public string Note { get; private set; } = "";

    internal static LedgerTick Noting(string note) => new() { Note = note };
}

public sealed class NewKeyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_new_aggregate_and_its_new_child_hold_a_version_7_key_before_the_save()
    {
        var ledger = KeyedLedger.Named("gate");

        var mark = ledger.Mark("one");
        var parcel = await GeneratedDrafts.Unsaved(() => Parcel.Create(new() { Label = "fragile", Destination = DeliveryAddress.Of("1 Main St", "Szeged"), Weight = ParcelWeight.Of(2.5m, "kg") }));

        Assert.Equal(7, ledger.Id.Version);
        Assert.Equal(7, mark.Id.Version);
        Assert.Equal(7, parcel.Id.Value.Version);
        Assert.NotEqual(ledger.Id, mark.Id);
    }

    [Fact]
    public async Task A_loaded_row_keeps_the_key_it_was_stored_under()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);
        var ledger = KeyedLedger.Named("gate");
        var mark = ledger.Mark("one");
        var parcel = await GeneratedDrafts.Unsaved(() => Parcel.Create(new() { Label = "fragile", Destination = DeliveryAddress.Of("1 Main St", "Szeged"), Weight = ParcelWeight.Of(2.5m, "kg") }));
        database.Context.AddRange(ledger, parcel);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        database.Context.ChangeTracker.Clear();

        var storedLedger = (await database.Load<KeyedLedger>(ledger.Id, TestContext.Current.CancellationToken))!;
        var storedParcel = (await database.Load<Parcel>(parcel.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(ledger.Id, storedLedger.Id);
        Assert.Equal(mark.Id, Assert.Single(storedLedger.Marks).Id);
        Assert.Equal(parcel.Id, storedParcel.Id);
    }
}
