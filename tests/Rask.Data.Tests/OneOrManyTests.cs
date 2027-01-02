using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Quays;

namespace Rask.Data.Tests;

/// <summary>A list that holds one at least: no save leaves it empty, whatever emptied it, and only a save that empties it or keeps it so is refused.</summary>
public sealed class OneOrManyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly SqlCommandLog _log = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task One_made_without_any_is_refused_under_each_list_at_once()
    {
        await using var db = await Start();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SignalTower.Create("North", [], []));

        Assert.Equal(["Lamps", "Steps"], refused.Errors.Keys.Order());
        Assert.All(refused.Errors.Values, said => Assert.Equal([Rules.Required], said));
        Assert.Equal(0, await db.Context.Set<SignalTower>().CountAsync(Token));
    }

    [Fact]
    public async Task A_step_that_empties_the_list_is_refused_and_one_that_fills_it_again_is_not()
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var tower = await SignalTower.Create("North", [red.Id], ["first"]);

        var darkened = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SignalTower.Darken(tower.Id, Token));
        var felled = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SignalTower.Fell(tower.Id, Token));
        await SignalTower.Swap(tower.Id, green.Id, Token);

        Assert.Equal(("Lamps", "Steps"), (Assert.Single(darkened.Errors.Keys), Assert.Single(felled.Errors.Keys)));
        Assert.Equal([green.Id], (await db.Load<SignalTower>(tower.Id, Token))!.Lamps.Select(lamp => lamp.Id));
    }

    [Fact]
    public async Task A_dry_run_says_what_the_save_would()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        var tower = await SignalTower.Create("North", [red.Id], ["first"]);

        var failures = await SignalTower.DryRunDarken(tower.Id, Token);

        Assert.Equal((Rules.Required, "Lamps"), (Assert.Single(failures).Message, Assert.Single(failures[0].Fields)));
    }

    [Fact]
    public async Task Of_many_made_at_once_the_one_without_any_is_named()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LitPier.Create(
            [
                new() { Name = "North", Lamps = [red.Id], Planks = [new() { Wood = "oak" }] },
                new() { Name = "South", Lamps = [], Planks = [new() { Wood = "elm" }] },
            ],
            Token));

        Assert.Equal("[1].Lamps", Assert.Single(refused.Errors.Keys));
    }

    // Rows of an app from before the list was said to hold one at least.
    [Fact]
    public async Task A_stored_one_with_none_is_archived_restored_and_deleted_but_not_changed()
    {
        await using var db = await Start();
        var tower = await StoredEmpty(db);

        var renamed = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SignalTower.Rename(tower, "South", Token));
        using var admin = Current.UsePrincipal(new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Role, "admin")], "test", ClaimTypes.Name, ClaimTypes.Role)));
        await SignalTower.Archive(tower, Token);
        await SignalTower.Restore(tower, Token);
        await SignalTower.Delete(tower, Token);

        Assert.Equal(["Lamps", "Steps"], renamed.Errors.Keys.Order());
        Assert.Equal(0, await db.Context.Set<SignalTower>().IgnoreQueryFilters().CountAsync(Token));
    }

    [Fact]
    public async Task An_archiving_that_empties_the_list_is_refused()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        var tower = await SignalTower.Create("North", [red.Id], ["first"]);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SignalTower.Retire(tower.Id, Token));

        Assert.Equal("Lamps", Assert.Single(refused.Errors.Keys));
    }

    // Through a context of the app's own, whose query brought no rows of the lists: they are asked of the database, once a list.
    [Fact]
    public async Task What_a_context_never_loaded_is_asked_of_the_database_once_a_list()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        await SignalTower.Create("North", [red.Id], ["first"]);
        await SignalTower.Create("South", [red.Id], ["first"]);

        await Db.Transaction(
            async () =>
            {
                await using var context = Db.CreateContext();
                foreach (var tower in await context.Set<SignalTower>().ToListAsync(Token))
                {
                    tower.Rename("Renamed");
                }

                _log.Clear();
                await context.SaveChangesAsync(Token);
            },
            manyAggregates: "both are renamed at once",
            cancellationToken: Token);

        Assert.Equal(2, _log.Texts.Count(sql => sql.Contains("COUNT(", StringComparison.Ordinal)));
        Assert.Equal(2, await db.Context.Set<SignalTower>().CountAsync(tower => tower.Name == "Renamed", Token));
    }

    [Fact]
    public async Task One_a_context_never_loaded_that_has_none_is_refused()
    {
        await using var db = await Start();
        await StoredEmpty(db);
        await using var context = Db.CreateContext();
        (await context.Set<SignalTower>().SingleAsync(Token)).Rename("South");

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => context.SaveChangesAsync(Token));

        Assert.Equal(["Lamps", "Steps"], refused.Errors.Keys.Order());
    }

    [Fact]
    public async Task A_save_of_what_is_loaded_asks_nothing_more()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        var tower = await SignalTower.Create("North", [red.Id], ["first"]);
        _log.Clear();

        await SignalTower.Rename(tower.Id, "South", Token);

        Assert.DoesNotContain(_log.Texts, sql => sql.Contains("COUNT(", StringComparison.Ordinal));
        Assert.Equal(1, await db.Context.Set<SignalTower>().CountAsync(t => t.Name == "South", Token));
    }

    private static async Task<SignalTowerId> StoredEmpty(TestDatabase db)
    {
        var red = await QuayLamp.Create("red");
        var tower = await SignalTower.Create("North", [red.Id], ["first"]);
        await db.Context.Database.ExecuteSqlRawAsync("DELETE FROM \"signal_tower_lamps\"", Token);
        await db.Context.Set<TowerStep>().ExecuteDeleteAsync(Token);
        return tower.Id;
    }

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString).AddInterceptors(_log), cancellationToken: Token);
}
