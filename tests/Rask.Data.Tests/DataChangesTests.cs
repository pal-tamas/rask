using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A save tells the open pages' queries which aggregates it wrote — once it is durable, whoever wrote it.
/// </summary>
[Collection(ProcessWideDbCollection.Name)]
public sealed class DataChangesTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_save_outdates_the_queries_reading_what_it_wrote_and_no_other()
    {
        await using var database = await StartDatabaseAsync();
        using var cards = ListeningQuery.Reading(typeof(RateCard));
        using var ledgers = ListeningQuery.Reading(typeof(Ledger));

        database.Context.Add(RateCard.For("HU"));
        await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, cards.Outdates);
        Assert.Equal(0, ledgers.Outdates);
    }

    [Fact]
    public async Task A_child_is_reported_as_the_aggregate_that_owns_it()
    {
        await using var database = await StartDatabaseAsync();
        var tenant = Guid.NewGuid();
        using var ledgers = ListeningQuery.Reading(typeof(Ledger));

        using (TenantInFlight.Use(tenant))
        {
            var ledger = Ledger.For("L-1");
            ledger.Add("opening balance");
            database.Context.Add(ledger);
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        // A screen asks for the ledger, never for its entries on their own.
        Assert.Equal(1, ledgers.Outdates);
    }

    // A page may read an aggregate's entities on their own, one or two levels under it: whatever a save of the aggregate changed, it is told, and once.
    [Fact]
    public async Task A_page_that_reads_entities_on_their_own_is_told_once_of_each_save_of_their_aggregate()
    {
        await using var database = await StartDatabaseAsync();
        using var tenant = TenantInFlight.Use(Guid.NewGuid());
        using var root = ListeningQuery.Reading(typeof(Arrays.Tote));
        using var items = ListeningQuery.Reading(typeof(Arrays.ToteItem));
        using var tags = ListeningQuery.Reading(typeof(Arrays.ToteItemTag));
        using var all = ListeningQuery.Reading(typeof(Arrays.Tote), typeof(Arrays.ToteItem), typeof(Arrays.ToteItemTag));
        using var others = ListeningQuery.Reading(typeof(LedgerEntry), typeof(RateCard));
        (int, int, int, int, int) Told() => (root.Outdates, items.Outdates, tags.Outdates, all.Outdates, others.Outdates);
        var ct = TestContext.Current.CancellationToken;

        var tote = Arrays.Tote.Packed("Blue", "Tea");
        database.Context.Add(tote);
        await database.Context.SaveChangesAsync(ct);
        Assert.Equal((1, 1, 1, 1, 0), Told());

        // A row two levels down, and nothing else.
        tote.Items.Single().Tag("ripe");
        await database.Context.SaveChangesAsync(ct);
        Assert.Equal((2, 2, 2, 2, 0), Told());

        // An entity goes, with what stands under it.
        tote.Remove("Tea");
        await database.Context.SaveChangesAsync(ct);
        Assert.Equal((3, 3, 3, 3, 0), Told());

        // The whole aggregate goes.
        database.Context.Remove(tote);
        await database.Context.SaveChangesAsync(ct);
        Assert.Equal((4, 4, 4, 4, 0), Told());

        await database.Context.SaveChangesAsync(ct);
        Assert.Equal((4, 4, 4, 4, 0), Told());
    }

    // A read that depends on the tenant alone is kept for all of its pages. Kept past a save of the aggregate, a page opened afterwards, or loaded
    // again, was handed what was read before it.
    [Fact]
    public async Task What_a_tenants_pages_share_of_an_aggregates_entities_is_read_again_for_a_page_opened_after_a_save()
    {
        await using var database = await StartDatabaseAsync();
        using var tenant = TenantInFlight.Use(Guid.NewGuid());
        var ct = TestContext.Current.CancellationToken;
        var shared = Core.Querying.QuerySite.SharedBy([typeof(LedgerEntry)]).Shared!;
        var key = Core.Querying.SharedQueries.KeyNow(shared.Reads)!.Value;
        using var open = ListeningQuery.Reading(typeof(LedgerEntry)); // the page that was there, holding what it read
        var (reads, opened) = (0, new object());
        Task<object?> Read(CancellationToken _) => Task.FromResult<object?>(++reads);
        await shared.Hold(key, open).Get(Read, again: false, ct);
        await shared.Hold(key, opened).Get(Read, again: false, ct);
        Assert.Equal(1, reads);

        var ledger = Ledger.For("L-1");
        ledger.Add("opening balance");
        database.Context.Add(ledger);
        await database.Context.SaveChangesAsync(ct);
        var fresh = await shared.Hold(key, opened).Get(Read, again: false, ct);

        Assert.Equal((2, 2), (reads, (int)fresh.Value!));
    }

    // One statement over many rows (ExecuteUpdate, ExecuteDelete) is one write.
    [Fact]
    public async Task A_page_that_reads_entities_on_their_own_is_told_once_of_a_set_write()
    {
        await using var database = await StartDatabaseAsync();
        using var tenant = TenantInFlight.Use(Guid.NewGuid());
        var ct = TestContext.Current.CancellationToken;
        foreach (var reference in new[] { "L-1", "L-2" })
        {
            var ledger = Ledger.For(reference);
            ledger.Add("opening balance");
            database.Context.Add(ledger);
        }

        await database.Context.SaveChangesAsync(ct);
        using var entries = ListeningQuery.Reading(typeof(LedgerEntry));

        await Ledger.Where(l => l.Reference != "").ExecuteUpdate(s => s.SetProperty(l => l.Reference, "L-9"), ct);
        Assert.Equal(1, entries.Outdates);

        await Ledger.Where(l => l.Reference == "L-9").ExecuteDelete(ct);
        Assert.Equal(2, entries.Outdates);
    }

    [Fact]
    public async Task Inside_a_transaction_it_waits_for_the_commit()
    {
        await using var database = await StartDatabaseAsync();
        using var cards = ListeningQuery.Reading(typeof(RateCard));

        await using (var transaction = await database.Context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            database.Context.Add(RateCard.For("HU"));
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);

            // Written, not committed: a read now could see the rows as they were and keep that.
            Assert.Equal(0, cards.Outdates);

            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(1, cards.Outdates);
    }

    [Fact]
    public async Task A_rolled_back_transaction_tells_nobody()
    {
        await using var database = await StartDatabaseAsync();
        using var cards = ListeningQuery.Reading(typeof(RateCard));

        await using (var transaction = await database.Context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken))
        {
            database.Context.Add(RateCard.For("HU"));
            await database.Context.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.RollbackAsync(TestContext.Current.CancellationToken);
        }

        Assert.Equal(0, cards.Outdates);
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        // TestDatabase registers the interceptor itself, as AddRaskData does.
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
