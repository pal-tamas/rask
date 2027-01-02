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

        await LampRound.Visit(round.Id, [green.Id, blue.Id], TestContext.Current.CancellationToken);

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

        await LampRound.Add(round.Id, green.Id, TestContext.Current.CancellationToken);

        Assert.Equal(2, await Rows(db, "lamp_round_lamps"));
    }

    [Fact]
    public async Task A_delete_takes_its_references_and_leaves_what_they_name()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        var round = await LampRound.Create([red.Id]);

        await LampRound.Delete(round.Id, TestContext.Current.CancellationToken);

        Assert.Equal((0, 1), (await Rows(db, "lamp_round_lamps"), await db.Context.Set<QuayLamp>().CountAsync(TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task What_is_referred_to_is_not_deleted()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        await LampRound.Create([red.Id]);

        var refused = await Assert.ThrowsAnyAsync<Conflict>(() => QuayLamp.Delete(red.Id, TestContext.Current.CancellationToken));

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

    [Fact]
    public async Task A_dry_run_says_what_the_table_would_refuse()
    {
        await using var db = await Start();
        var red = await QuayLamp.Create("red");
        await QuayMast.Create([red.Id]);

        var taken = await QuayMast.DryRunCreate([red.Id], TestContext.Current.CancellationToken);
        var none = await QuayMast.DryRunCreate([QuayLampId.Create()], TestContext.Current.CancellationToken);
        var used = await QuayLamp.DryRunDelete(red.Id, TestContext.Current.CancellationToken);

        Assert.Equal((QuayMast.LampTaken, "Lamps"), (Assert.Single(taken).Message, Assert.Single(taken[0].Fields)));
        Assert.Equal("Lamps", Assert.Single(Assert.Single(none).Fields));
        Assert.Single(used);
    }

    [Fact]
    public async Task A_reference_that_clears_goes_with_the_row_it_names_in_a_save_of_its_owner()
    {
        await using var db = await Start();
        var (red, green) = (await LooseLamp.Create("red"), await LooseLamp.Create("green"));
        var post = await LampPost.Create([red.Id, green.Id], [red.Id]);

        var tried = await LooseLamp.DryRunDelete(red.Id, TestContext.Current.CancellationToken);
        await LooseLamp.Delete(red.Id, TestContext.Current.CancellationToken);

        var stored = (await db.Load<LampPost>(post.Id, TestContext.Current.CancellationToken))!;
        Assert.Empty(tried);
        Assert.Equal((green.Id, 0, true), (Assert.Single(stored.Burning).Id, stored.Spares.Count, stored.Version > post.Version));
    }

    [Fact]
    public async Task The_last_of_a_list_that_holds_one_at_least_refuses_the_delete()
    {
        await using var db = await Start();
        var red = await LooseLamp.Create("red");
        var post = await LampPost.Create([red.Id], [red.Id]);

        var tried = await LooseLamp.DryRunDelete(red.Id, TestContext.Current.CancellationToken);
        var refused = await Assert.ThrowsAnyAsync<Conflict>(() => LooseLamp.Delete(red.Id, TestContext.Current.CancellationToken));

        var stored = (await db.Load<LampPost>(post.Id, TestContext.Current.CancellationToken))!;
        Assert.Equal(refused.Message, Assert.Single(tried).Message);
        Assert.Equal((1, 1), (stored.Burning.Count, stored.Spares.Count));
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
        var changed = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => LightWatch.Watch(watch.Id, [theirs.Id], TestContext.Current.CancellationToken));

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

        await QuayMast.Hang(mast.Id, [red.Id, green.Id], TestContext.Current.CancellationToken);

        Assert.Equal((2, true), ((await Ids(db)).Count, (await Ids(db)).Contains(Assert.Single(stored))));
    }

    // Rows the app wrote itself, their ids as its own text: found by it, however it is written and whether it is a uuid.
    [Theory]
    [InlineData("lower(\"id\")")]
    [InlineData("upper(\"id\")")]
    [InlineData("'row-' || \"lampId\"")]
    public async Task A_row_whose_id_the_app_kept_as_text_is_removed_and_its_neighbour_keeps_its_own(string text)
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var mast = await QuayMast.Create([red.Id, green.Id]);
#pragma warning disable EF1002, EF1003 // the expression, written by the test
        await db.Context.Database.ExecuteSqlRawAsync("UPDATE \"MastLamp\" SET \"id\" = " + text, TestContext.Current.CancellationToken);
#pragma warning restore EF1002, EF1003
        var stored = await Ids(db);

        await QuayMast.Hang(mast.Id, [green.Id], TestContext.Current.CancellationToken);

        Assert.Contains(Assert.Single(await Ids(db)), stored);
    }

    [Fact]
    public async Task What_is_referred_to_is_asked_through_from_both_ends()
    {
        await using var db = await Start();
        var (red, green, blue) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"), await QuayLamp.Create("blue"));
        var first = await LampRound.Create([red.Id, green.Id]);
        var second = await LampRound.Create([green.Id]);

        var ofRed = await LampRound.Where(r => r.Lamps.Any(l => l.Id == red.Id)).Select(r => r.Id);
        var named = await LampRound.Where(r => r.Lamps.Any(l => l.Name == "green")).Count(TestContext.Current.CancellationToken);
        var unused = await QuayLamp.Where(l => !l.LampRounds.Any()).Select(l => l.Id);
        var counted = await QuayLamp.Where(l => l.LampRounds.Count > 1).Select(l => l.Id);
        var loaded = await LampRound.Include(r => r.Lamps).Where(r => r.Id == first.Id).Single(TestContext.Current.CancellationToken);
        var ids = await LampRound.Where(r => r.Id == second.Id).Select(r => r.Lamps.Select(l => l.Id).ToList());

        Assert.Equal(first.Id, Assert.Single(ofRed));
        Assert.Equal((2, blue.Id, green.Id), (named, Assert.Single(unused), Assert.Single(counted)));
        Assert.Equal(["green", "red"], loaded.Lamps.Select(l => l.Name).Order());
        Assert.Equal([green.Id], Assert.Single(ids));
    }

    [Fact]
    public async Task A_table_of_the_apps_own_is_read_by_its_own_names()
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var mast = await QuayMast.Create([red.Id]);

        var of = await QuayMast.Where(m => m.Lamps.Any(l => l.Id == red.Id)).Select(m => m.Id);
        var free = await QuayLamp.Where(l => !l.QuayMasts.Any()).Select(l => l.Id);

        Assert.Equal((mast.Id, green.Id), (Assert.Single(of), Assert.Single(free)));
    }

    [Fact]
    public async Task Another_tenants_rows_are_read_from_neither_end()
    {
        await using var db = await Start();
        var (here, there) = (Guid.NewGuid(), Guid.NewGuid());
        using (TenantInFlight.Use(there))
        {
            await LightWatch.Create([(await HarbourLight.Create("theirs")).Id]);
        }

        using var _ = TenantInFlight.Use(here);
        await LightWatch.Create([(await HarbourLight.Create("ours")).Id]);

        var lights = await HarbourLight.Where(l => l.LightWatches.Any()).Select(l => l.Name);
        var watches = await LightWatch.Include(w => w.Lights);

        Assert.Equal("ours", Assert.Single(lights));
        Assert.Equal("ours", Assert.Single(Assert.Single(watches).Lights).Name);
    }

    [Fact]
    public async Task A_part_refers_to_many_too_and_its_empty_list_is_said_at_its_row()
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var pier = await SlipPier.Create([[red.Id], [red.Id, green.Id]]);
        var second = pier.Slips[1].Id;

        var made = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SlipPier.Create([[red.Id], []]));
        var none = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SlipPier.Create([]));
        var darkened = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => SlipPier.Darken(pier.Id, second, TestContext.Current.CancellationToken));
        await SlipPier.Light(pier.Id, second, [green.Id], TestContext.Current.CancellationToken);

        Assert.Equal(("Slips[1].Lamps", "Slips"), (Assert.Single(made.Errors.Keys), Assert.Single(none.Errors.Keys)));
        Assert.Matches(@"^Slips\[[01]\]\.Lamps$", Assert.Single(darkened.Errors.Keys));
        Assert.Equal(green.Id, Assert.Single((await db.Load<SlipPier>(pier.Id, TestContext.Current.CancellationToken))!.Slips.Single(j => j.Id == second).Lamps).Id);
    }

    // What a job asks of a class of links: who holds each of these.
    [Fact]
    public async Task Whose_each_of_some_rows_is_reads_as_pairs()
    {
        await using var db = await Start();
        var (red, green, blue) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"), await QuayLamp.Create("blue"));
        var (first, second) = (await QuayMast.Create([red.Id, green.Id]), await QuayMast.Create([blue.Id]));
        List<QuayLampId> asked = [red.Id, blue.Id];

        var pairs = await QuayLamp.Where(asked, (l, ids) => ids.Contains(l.Id)).Select(l => new { l.Id, Mast = l.QuayMasts.Select(m => m.Id).Single() });

        Assert.Equal(
            new Dictionary<QuayLampId, QuayMastId> { [red.Id] = first.Id, [blue.Id] = second.Id },
            pairs.ToDictionary(p => p.Id, p => p.Mast));
    }

    [Fact]
    public async Task An_update_tells_which_of_two_lists_changed()
    {
        await using var db = await Start();
        var (red, green) = (await QuayLamp.Create("red"), await QuayLamp.Create("green"));
        var pier = await LitPier.Create(new() { Name = "North", Lamps = [red.Id], Planks = [new() { Wood = "oak" }] }, TestContext.Current.CancellationToken);
        using var events = Events.Fake();

        await LitPier.Update(pier.Id, new LitPier.UpdateRequest { Spares = [green.Id] }, TestContext.Current.CancellationToken);

        Assert.Equal(["Spares"], events.Raised<LitPierUpdated>().Only().Changed.Members);
    }

    // A context of the app's own that holds the post and the lamp at once: EF Core would sever the reference behind the list's back.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_reference_that_clears_goes_also_where_the_context_tracks_the_list_already(bool another)
    {
        await using var db = await Start();
        var token = TestContext.Current.CancellationToken;
        var (red, green) = (await LooseLamp.Create("red"), await LooseLamp.Create("green"));
        var post = await LampPost.Create(another ? [red.Id, green.Id] : [red.Id], [red.Id]);
        await using var context = Db.CreateContext();
        await context.Set<LampPost>().Include(p => p.Burning).Include(p => p.Spares).LoadAsync(token);
        var lamp = await context.Set<LooseLamp>().SingleAsync(l => l.Id == red.Id, token);

        var refused = await Record.ExceptionAsync(async () =>
        {
            TrackedReferenceRefusal.Remove(context, lamp);
            await context.SaveChangesAsync(token);
        });

        var stored = (await db.Load<LampPost>(post.Id, token))!;
        Assert.Equal(another ? null : typeof(InUse), refused?.GetType());
        Assert.Equal((1, another ? 0 : 1), (stored.Burning.Count, stored.Spares.Count));
        Assert.Equal(another ? 1 : 2, await db.Context.Set<LooseLamp>().CountAsync(token));
    }

    // EF Core's own Remove, which no code of Rask's stands before: refused at the call, the row and its references as they were.
    [Fact]
    public async Task The_apps_own_Remove_of_a_row_a_tracked_list_names_is_refused_at_once()
    {
        await using var db = await Start();
        var token = TestContext.Current.CancellationToken;
        var (red, green) = (await LooseLamp.Create("red"), await LooseLamp.Create("green"));
        var post = await LampPost.Create([red.Id, green.Id], [red.Id]);
        await using var context = Db.CreateContext();
        await context.Set<LampPost>().Include(p => p.Burning).Include(p => p.Spares).LoadAsync(token);
        var lamp = await context.Set<LooseLamp>().SingleAsync(l => l.Id == red.Id, token);

        Assert.Throws<InvalidOperationException>(() => context.Remove(lamp));

        var stored = (await db.Load<LampPost>(post.Id, token))!;
        Assert.Equal((2, 1), (stored.Burning.Count, stored.Spares.Count));
    }

    // It has no class the context could ignore beside it.
    [Fact]
    public void An_aggregate_a_context_ignores_takes_its_table_of_references_with_it()
    {
        using var context = new NoRoundsContext(OptionsLayout.LikeAddDbContext<NoRoundsContext>().UseSqlite("Data Source=:memory:").Options);

        var links = context.Model.GetEntityTypes().Where(t => typeof(ISharedRow).IsAssignableFrom(t.ClrType)).Select(t => t.Name).ToList();

        Assert.DoesNotContain("LightWatchLights", links);
        Assert.Contains("LampRoundLamps", links);
    }

    private sealed class NoRoundsContext(DbContextOptions<NoRoundsContext> options) : RaskDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);
            modelBuilder.Ignore<LightWatch>();
        }
    }

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), cancellationToken: TestContext.Current.CancellationToken);

    private static Task<List<string>> Ids(TestDatabase db) =>
        db.Context.Database.SqlQueryRaw<string>("SELECT \"id\" AS \"Value\" FROM \"MastLamp\"").ToListAsync(TestContext.Current.CancellationToken);

#pragma warning disable EF1002 // the table's name, written by the test
    private static Task<int> Rows(TestDatabase db, string table) =>
        db.Context.Database.SqlQueryRaw<int>($"SELECT COUNT(*) AS \"Value\" FROM \"{table}\"").SingleAsync(TestContext.Current.CancellationToken);
#pragma warning restore EF1002
}
