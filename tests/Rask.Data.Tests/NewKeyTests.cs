using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// Keyed by a plain Guid, holding a child keyed by one: neither writes its own Id.
public sealed class Tally : Aggregate<Guid>
{
    private Tally() { }

    public string Name { get; private set; } = "";

    public HasMany<TallyMark> Marks { get; } = [];

    public static Tally Named(string name) => new() { Name = name };

    public TallyMark Mark(string note)
    {
        var mark = TallyMark.Noting(note);
        Marks.Add(mark);
        return mark;
    }
}

public sealed class TallyMark : Entity<Guid>
{
    private TallyMark() { }

    public string Note { get; private set; } = "";

    internal static TallyMark Noting(string note) => new() { Note = note };
}

public sealed class NewKeyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public void A_new_aggregate_and_its_new_child_hold_a_version_7_key_before_the_save()
    {
        var tally = Tally.Named("gate");

        var mark = tally.Mark("one");
        var parcel = Parcel.New("fragile", DeliveryAddress.Of("1 Main St", "Szeged"), ParcelWeight.Of(2.5m, "kg"));

        Assert.Equal(7, tally.Id.Version);
        Assert.Equal(7, mark.Id.Version);
        Assert.Equal(7, parcel.Id.Value.Version);
        Assert.NotEqual(tally.Id, mark.Id);
    }

    [Fact]
    public async Task A_loaded_row_keeps_the_key_it_was_stored_under()
    {
        await using var database = await TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
        var tally = Tally.Named("gate");
        var mark = tally.Mark("one");
        var parcel = Parcel.New("fragile", DeliveryAddress.Of("1 Main St", "Szeged"), ParcelWeight.Of(2.5m, "kg"));
        database.Context.AddRange(tally, parcel);
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        database.Context.ChangeTracker.Clear();

        var storedTally = (await database.Load<Tally>(tally.Id, TestContext.Current.CancellationToken))!;
        var storedParcel = (await database.Load<Parcel>(parcel.Id, TestContext.Current.CancellationToken))!;

        Assert.Equal(tally.Id, storedTally.Id);
        Assert.Equal(mark.Id, Assert.Single(storedTally.Marks).Id);
        Assert.Equal(parcel.Id, storedParcel.Id);
    }
}
