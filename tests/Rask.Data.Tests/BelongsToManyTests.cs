using Microsoft.EntityFrameworkCore;
using Rask.Data.Tests.Quays;

namespace Rask.Data.Tests;

/// <summary>An aggregate that refers to many rows of another by their ids alone, in a table with no class.</summary>
public sealed class BelongsToManyTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task What_an_aggregate_refers_to_is_loaded_with_it_and_saved_as_it_changes()
    {
        await using var db = await Start();
        var (red, green, blue) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"), await QuayLamp.Create("blue"));
        var round = await LampRound.Create([red.Id, green.Id, red.Id]);

        await LampRound.Visit(round.Id, [green.Id, blue.Id]);

        var lamps = (await db.Context.Set<LampRound>().Include(r => r.Lamps).AsNoTracking().SingleAsync(TestContext.Current.CancellationToken)).Lamps;
        Assert.Equal(new[] { green.Id, blue.Id }.ToHashSet(), lamps.Select(l => l.Id).ToHashSet());
        Assert.Equal(2, lamps.Count);
    }

    [Fact]
    public async Task One_more_is_added_beside_those_it_has()
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var round = await LampRound.Create([red.Id]);

        await LampRound.Add(round.Id, green.Id);

        Assert.Equal(2, await Rows(db, "LampRoundLamps"));
    }

    [Fact]
    public async Task A_delete_takes_its_references_and_leaves_what_they_name()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        var round = await LampRound.Create([red.Id]);

        await LampRound.Delete(round.Id);

        Assert.Equal((0, 1), (await Rows(db, "LampRoundLamps"), await db.Context.Set<QuayLamp>().CountAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task What_is_referred_to_is_not_deleted()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        await LampRound.Create([red.Id]);

        var refused = await Assert.ThrowsAnyAsync<Conflict>(() => QuayLamp.Delete(red.Id));

        Assert.NotEmpty(refused.Message);
        Assert.Equal(1, await db.Context.Set<QuayLamp>().CountAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_id_that_names_nothing_is_refused_under_the_list()
    {
        await using var db = await Start();
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LampRound.Create([QuayLampId.Create()]));

        Assert.Equal(["Lamps"], refused.Errors.Keys);
    }

    [Fact]
    public async Task A_second_that_refers_to_one_is_refused_with_the_apps_sentence()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        await QuayMast.Create([red.Id]);

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => QuayMast.Create([red.Id]));

        Assert.Equal([QuayMast.LampTaken], refused.Errors["Lamps"]);
    }

    // The database only says the row is there, in any tenant: an id of another tenant's is refused as one that names nothing.
    [Fact]
    public async Task An_id_of_another_tenants_row_is_refused_under_the_list_as_it_is_made_and_as_it_changes()
    {
        await using var db = await Start();
        var (here, there) = (Guid.NewGuid(), Guid.NewGuid());
        HarbourLight theirs;
        using (TenantInFlight.Use(there))
        {
            theirs = await HarbourLight.Create("theirs");
        }

        using var _ = TenantInFlight.Use(here);
        var ours = await HarbourLight.Create("ours");
        var watch = await LightWatch.Create([ours.Id]);

        var made = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LightWatch.Create([ours.Id, theirs.Id]));
        var changed = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LightWatch.Watch(watch.Id, [theirs.Id]));

        Assert.Equal(("Lights", "Lights"), (Assert.Single(made.Errors.Keys), Assert.Single(changed.Errors.Keys)));
    }

    // The rows of an app whose links had a class of their own: each keeps the id it had, and a new one gets one.
    [Fact]
    public async Task A_table_whose_rows_had_ids_of_their_own_is_taken_over_as_it_is()
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var mast = await QuayMast.Create([red.Id]);
        var stored = await Ids(db);

        await QuayMast.Hang(mast.Id, [red.Id, green.Id]);

        Assert.Equal((2, true), ((await Ids(db)).Count, (await Ids(db)).Contains(Assert.Single(stored))));
    }

    // Rows the app wrote itself, their ids as its own text: found by it, whatever the database compares.
    [Fact]
    public async Task A_row_whose_id_the_app_kept_as_text_is_removed_and_its_neighbour_stays()
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var mast = await QuayMast.Create([red.Id, green.Id]);
        await db.Context.Database.ExecuteSqlRawAsync(
            "UPDATE \"MastLamp\" SET \"id\" = lower(\"id\")", TestContext.Current.CancellationToken);
        var stored = await Ids(db);

        await QuayMast.Hang(mast.Id, [green.Id]);

        Assert.Contains(Assert.Single(await Ids(db)), stored);
    }

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);

    private static Task<List<string>> Ids(TestDatabase db) =>
        db.Context.Database.SqlQueryRaw<string>("SELECT \"id\" AS \"Value\" FROM \"MastLamp\"").ToListAsync(TestContext.Current.CancellationToken);

    private static Task<int> Rows(TestDatabase db, string table) =>
        db.Context.Database.SqlQueryRaw<int>($"SELECT COUNT(*) AS \"Value\" FROM \"{table}\"").SingleAsync(TestContext.Current.CancellationToken);
}
