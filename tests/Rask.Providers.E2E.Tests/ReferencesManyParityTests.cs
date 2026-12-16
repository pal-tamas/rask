using Microsoft.EntityFrameworkCore;
using Rask.Cqrs;
using Rask.Data.Tests.Shapes.Linked;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     A <c>ReferencesMany</c> on each provider: a set written as the difference only, an id held once, the delete of a card a
///     watchlist still names refused with the sentence naming both, and <c>Contains</c> read as an <c>EXISTS</c> over its table.
/// </summary>
public abstract class ReferencesManyParityTests(ProviderLeg leg) : ParityTests<LinkedRowsContext>(leg)
{
    [Fact]
    public async Task Setting_the_ids_writes_only_the_difference_and_keeps_the_row_both_hold()
    {
        RequireServer();
        var (a, b, c) = await CardsAsync();
        var id = await WatchlistAsync(w => w.Cover([a, b]));
        await using var db = Open();
        var watchlist = await db.Set<Watchlist>().Include("__CardsRows").SingleAsync(w => w.Id == id, Ct);

        watchlist.Cover([b, c]);
        db.ChangeTracker.DetectChanges();
        var states = db.ChangeTracker.Entries().Where(static e => e.Metadata.ClrType.Name == "__CardsRow")
            .Select(static e => e.State).Order().ToList();
        await db.SaveChangesAsync(Ct);

        Assert.Equal([EntityState.Unchanged, EntityState.Deleted, EntityState.Added], states);
        Assert.Equal([b, c], (await HeldAsync(id)).OrderBy(static held => held.Value));
    }

    [Fact]
    public async Task An_id_added_twice_is_held_once()
    {
        RequireServer();
        var (a, b, _) = await CardsAsync();

        var id = await WatchlistAsync(w =>
        {
            Assert.True(w.Watch(a));
            Assert.False(w.Watch(a));
            w.Cover([b, b, a]);
        });

        Assert.Equal([a, b], (await HeldAsync(id)).OrderBy(static held => held.Value));
    }

    [Fact]
    public async Task An_id_let_go_and_added_back_in_one_save_keeps_its_row()
    {
        RequireServer();
        var (a, _, _) = await CardsAsync();
        var id = await WatchlistAsync(w => w.Watch(a));
        await using var db = Open();
        var watchlist = await db.Set<Watchlist>().Include("__CardsRows").SingleAsync(w => w.Id == id, Ct);

        watchlist.Unwatch(a);
        watchlist.Watch(a);
        await db.SaveChangesAsync(Ct);

        Assert.Equal([a], await HeldAsync(id));
    }

    [Fact]
    public async Task Two_sets_of_one_target_are_two_tables()
    {
        RequireServer();
        var (a, b, _) = await CardsAsync();

        var id = await WatchlistAsync(w =>
        {
            w.Watch(a);
            w.Spare(b);
        });

        await using var db = Open();
        var watchlist = await db.Set<Watchlist>().Include("__CardsRows").Include("__SparesRows").SingleAsync(w => w.Id == id, Ct);
        Assert.Equal([a], watchlist.Cards.Select(static held => held.Id));
        Assert.Equal([b], watchlist.Spares.Select(static held => held.Id));
    }

    [Fact]
    public async Task Deleting_a_card_a_watchlist_still_names_is_refused_naming_both()
    {
        RequireServer();
        var (a, _, _) = await CardsAsync();
        await WatchlistAsync(w => w.Watch(a));
        await using var db = Open();

        db.Remove(await db.Set<FuelCard>().SingleAsync(c => c.Id == a, Ct));
        var refused = await Assert.ThrowsAsync<InUse>(() => db.SaveChangesAsync(Ct));

        Assert.Equal(FuelCard.InUse, Assert.Single(refused.Failures).Message);
    }

    [Fact]
    public async Task Deleting_the_watchlist_takes_its_rows_and_leaves_the_cards()
    {
        RequireServer();
        var (a, b, _) = await CardsAsync();
        var id = await WatchlistAsync(w => w.Cover([a, b]));
        await using var db = Open();

        db.Remove(await db.Set<Watchlist>().SingleAsync(w => w.Id == id, Ct));
        await db.SaveChangesAsync(Ct);

        Assert.Equal(3, await db.Set<FuelCard>().CountAsync(Ct));
        Assert.Equal(0, await db.Set<Watchlist>().CountAsync(Ct));
    }

    [Fact]
    public async Task Contains_in_a_query_finds_the_watchlists_holding_the_id()
    {
        RequireServer();
        var (a, b, _) = await CardsAsync();
        await WatchlistAsync(w => w.Watch(a), "first");
        await WatchlistAsync(w => w.Cover([a, b]), "second");
        await using var db = Open();

        var holding = await db.Set<Watchlist>().Where(w => w.Cards.Contains(b)).Select(static w => w.Title).ToListAsync(Ct);
        var spared = await db.Set<Watchlist>().Where(w => w.Spares.Contains(a)).CountAsync(Ct);

        Assert.Equal(["second"], holding);
        Assert.Equal(0, spared);
    }

    private protected override LinkedRowsContext Open() => Leg.Open<LinkedRowsContext>(o => new LinkedRowsContext(o));

    private async Task<(FuelCardId A, FuelCardId B, FuelCardId C)> CardsAsync()
    {
        await using var db = Open();
        var cards = new[] { FuelCard.Named("a"), FuelCard.Named("b"), FuelCard.Named("c") };
        db.AddRange(cards);
        await db.SaveChangesAsync(Ct);
        return (cards[0].Id, cards[1].Id, cards[2].Id);
    }

    private async Task<int> WatchlistAsync(Action<Watchlist> fill, string title = "watched")
    {
        await using var db = Open();
        var watchlist = Watchlist.Titled(title);
        fill(watchlist);
        db.Add(watchlist);
        await db.SaveChangesAsync(Ct);
        return watchlist.Id;
    }

    private async Task<List<FuelCardId>> HeldAsync(int id)
    {
        await using var db = Open();
        var watchlist = await db.Set<Watchlist>().Include("__CardsRows").SingleAsync(w => w.Id == id, Ct);
        return [.. watchlist.Cards.Select(static held => held.Id)];
    }
}

public sealed class SqliteReferencesManyParityTests() : ReferencesManyParityTests(ProviderLeg.Sqlite("references-many"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerReferencesManyParityTests() : ReferencesManyParityTests(ProviderLeg.SqlServer("rask_e2e_references_many"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresReferencesManyParityTests() : ReferencesManyParityTests(ProviderLeg.Postgres(LinkedContext.Schema));
