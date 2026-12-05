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
