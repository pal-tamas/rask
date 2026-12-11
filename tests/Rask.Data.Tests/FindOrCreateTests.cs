using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     <c>X.FindOrCreate</c>: the one a predicate matches, or a new one saved — and two callers that create at once both
///     handed the row that won, because the unique index behind the match refuses the second insert.
/// </summary>
public sealed class FindOrCreateTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly Guid _acme = Guid.NewGuid();
    private readonly Guid _globex = Guid.NewGuid();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Two_callers_that_create_at_once_both_get_the_one_row_that_won()
    {
        await using var database = await StartAsync();
        Keg? rival = null;

        var mine = await Keg.FindOrCreate(k => k.Label == "a1", async () =>
        {
            // Another caller finds none either and saves first, between this one's read and its insert.
            (rival, _) = await Keg.FindOrCreate(k => k.Label == "a1", () => Keg.Labelled("a1", "theirs"), Token);
            return Keg.Labelled("a1", "mine");
        }, Token);

        Assert.Equal((rival!.Id, "theirs", false), (mine.Row.Id, mine.Row.Code, mine.Created));
        Assert.Equal(1, await database.Context.Set<Keg>().CountAsync(Token));
    }

    [Fact]
    public async Task A_race_lost_to_an_index_with_no_message_hands_back_the_winner_too()
    {
        await using var database = await StartAsync();
        Bung? rival = null;

        var mine = await Bung.FindOrCreate(b => b.Label == "a1", async () =>
        {
            (rival, _) = await Bung.FindOrCreate(b => b.Label == "a1", () => Bung.Labelled("a1", "theirs"), Token);
            return Bung.Labelled("a1", "mine");
        }, Token);

        Assert.Equal((rival!.Id, "theirs", false), (mine.Row.Id, mine.Row.Maker, mine.Created));
        Assert.Equal(1, await database.Context.Set<Bung>().CountAsync(Token));
    }

    [Fact]
    public async Task A_refusal_by_an_index_the_match_does_not_name_surfaces()
    {
        await using var database = await StartAsync();
        await Keg.FindOrCreate(k => k.Label == "a1", () => Keg.Labelled("a1", "c1"), Token);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            Keg.FindOrCreate(k => k.Label == "a2", () => Keg.Labelled("a2", "c1"), Token));

        Assert.Equal([Keg.CodeTaken], refused.Errors["Code"]);
    }

    [Fact]
    public async Task A_race_inside_a_transaction_surfaces_the_refusal()
    {
        await using var database = await StartAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Db.Transaction(() =>
            Keg.FindOrCreate(k => k.Label == "a1", async () =>
            {
                await Keg.FindOrCreate(k => k.Label == "a1", () => Keg.Labelled("a1", "theirs"), Token);
                return Keg.Labelled("a1", "mine");
            }, Token), cancellationToken: Token));

        Assert.Equal([Keg.LabelTaken], refused.Errors["Label"]);
    }

    [Fact]
    public async Task A_soft_deleted_row_does_not_match_and_its_index_still_refuses_a_new_one()
    {
        await using var database = await StartAsync();
        await Keg.FindOrCreate(k => k.Label == "a1", () => Keg.Labelled("a1", "c1"), Token);
        await Keg.DeleteWhere(k => k.Label == "a1", Token);
        var built = false;

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Keg.FindOrCreate(k => k.Label == "a1", () =>
        {
            built = true;
            return Keg.Labelled("a1", "c2");
        }, Token));

        Assert.True(built);
        Assert.Equal([Keg.LabelTaken], refused.Errors["Label"]);
    }

    [Fact]
    public async Task A_tenant_finds_only_its_own_row_and_makes_one_where_only_another_has_it()
    {
        await using var database = await StartAsync();
        Ledger acme;
        using (TenantInFlight.Use(_acme))
        {
            (acme, _) = await Ledger.FindOrCreate(l => l.Reference == "R-1", () => Ledger.For("R-1"), Token);
        }

        Ledger globex, again;
        bool againMade;
        using (TenantInFlight.Use(_globex))
        {
            (globex, _) = await Ledger.FindOrCreate(l => l.Reference == "R-1", () => Ledger.For("R-1"), Token);
            (again, againMade) = await Ledger.FindOrCreate(l => l.Reference == "R-1", () => Ledger.For("R-1"), Token);
        }

        Assert.NotEqual(acme.Id, globex.Id);
        Assert.Equal(globex.Id, again.Id);
        Assert.False(againMade);
        Assert.Equal(2, await database.Context.Set<Ledger>().IgnoreQueryFilters().CountAsync(Token));
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: Token);
}
