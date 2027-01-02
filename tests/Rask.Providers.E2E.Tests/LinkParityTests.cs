using Microsoft.EntityFrameworkCore;
using Rask.Providers.E2E.Tests.LinkRows;
using Rask.Providers.E2E.Tests.Links;

namespace Rask.Providers.E2E.Tests;

/// <summary>
///     References to many rows on every provider, in tables an app made for a class of its own: rows with an id kept as text or
///     numbered by the database, one owner a target, and rows keyed by the two ids.
/// </summary>
public abstract class LinkParityTests(ProviderLeg leg) : ParityTests<LinkContext>(leg)
{
    private static readonly Guid Here = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000a1");
    private static readonly Guid There = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000b2");

    private protected override LinkContext Open() => Leg.Open<LinkContext>(static o => new LinkContext(o));

    [Fact]
    public async Task Rows_with_an_id_of_their_own_keep_it_and_a_new_one_gets_one()
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        var (stored, kept) = await OnTheSurface(async () =>
        {
            var (red, green, blue) = (await Lamp.Create("red"), await Lamp.Create("green"), await Lamp.Create("blue"));
            var mast = await Mast.Create(new() { Lamps = [red.Id, green.Id] }, Ct);
            var made = await Rows();

            await Mast.Update(mast.Id, new() { Lamps = [green.Id, blue.Id] }, Ct);
            return (made, await Mast.UpdateRequest.Of(mast.Id, Ct));
        });

        var rows = await Rows();
        Assert.Equal((2, 2, 2), (stored.Count, kept.Lamps.Count, rows.Count));
        Assert.Single(rows.Intersect(stored));
        Assert.All(rows, static id => Assert.True(Guid.TryParse(id, out _), id));
    }

    // Another system wrote them: in capitals, or by a scheme of its own. A row is found by what stands there.
    [Theory]
    [InlineData("upper(\"id\")")]
    [InlineData("concat('row-', \"lampId\")")]
    public async Task A_row_id_kept_as_text_is_the_text_it_is(string text)
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        var stored = await OnTheSurface(async () =>
        {
            var (red, green, blue) = (await Lamp.Create("red"), await Lamp.Create("green"), await Lamp.Create("blue"));
            var mast = await Mast.Create(new() { Lamps = [red.Id, green.Id] }, Ct);
            await using (var db = Open())
            {
#pragma warning disable EF1002, EF1003 // the table's name and the expression, written by the test
                await db.Database.ExecuteSqlRawAsync($"UPDATE {MastLamps(db)} SET \"id\" = {text}", Ct);
#pragma warning restore EF1002, EF1003
            }

            var made = await Rows();
            await Mast.Update(mast.Id, new() { Lamps = [green.Id, blue.Id] }, Ct);
            return made;
        });

        var rows = await Rows();
        Assert.Equal(2, rows.Count);
        Assert.Single(rows.Intersect(stored, StringComparer.Ordinal));
        Assert.Single(rows, static id => Guid.TryParse(id, out _) && id == id.ToLowerInvariant());
    }

    [Fact]
    public async Task Rows_with_a_uuid_in_the_servers_own_column_keep_it_and_a_new_one_gets_one()
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        var stored = await OnTheSurface(async () =>
        {
            var (a, b, c) = (await NumberedBollard.Create("a"), await NumberedBollard.Create("b"), await NumberedBollard.Create("c"));
            var boat = await NumberedBoat.Create(new() { Borrowed = [a.Id, b.Id] }, Ct);
            var made = await Uuids();

            await NumberedBoat.Update(boat.Id, new() { Borrowed = [b.Id, c.Id] }, Ct);
            return made;
        });

        var rows = await Uuids();
        Assert.Equal((2, 1), (rows.Count, rows.Intersect(stored).Count()));
    }

    [Fact]
    public async Task Rows_the_database_numbers_and_rows_of_two_numbers_change_with_their_owner()
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        await OnTheSurface(async () =>
        {
            var (a, b, c) = (await NumberedBollard.Create("a"), await NumberedBollard.Create("b"), await NumberedBollard.Create("c"));
            var boat = await NumberedBoat.Create(new() { Bollards = [a.Id, b.Id], Spares = [c.Id] }, Ct);

            await NumberedBoat.Update(boat.Id, new() { Bollards = [b.Id, c.Id], Spares = [a.Id, c.Id] }, Ct);

            var stored = await NumberedBoat.UpdateRequest.Of(boat.Id, Ct);
            Assert.Equal([b.Id, c.Id], stored.Bollards.Order());
            Assert.Equal([a.Id, c.Id], stored.Spares.Order());
            return 0;
        });
    }

    [Fact]
    public async Task A_second_owner_an_empty_list_and_another_tenants_id_are_refused_under_the_list()
    {
        RequireServer();
        await OnTheSurface(async () =>
        {
            Lamp theirs;
            using (TenantInFlight.Use(There))
            {
                theirs = await Lamp.Create("theirs");
            }

            using var tenant = TenantInFlight.Use(Here);
            var red = await Lamp.Create("red");
            var mast = await Mast.Create(new() { Lamps = [red.Id] }, Ct);

            var taken = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Mast.Create(new() { Lamps = [red.Id] }, Ct));
            var foreign = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => NightRound.Create(new() { Lamps = [theirs.Id] }, Ct));
            var empty = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Mast.Darken(mast.Id, Ct));

            Assert.Equal([MastLampRow.Taken], taken.Errors["Lamps"]);
            Assert.Equal("Lamps", Assert.Single(foreign.Errors.Keys));
            Assert.Equal([Rules.Required], empty.Errors["Lamps"]);
            return 0;
        });
    }

    // Each has looked, and found the lamp free: on a server both stand at their INSERT before either writes. SQLite takes one save at a time,
    // so there the second one's look finds the first.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Two_saves_at_once_over_one_row_leave_one_owner_and_the_loser_reads_why_under_its_list(bool intoAMastThatStands)
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        var (red, blue) = await OnTheSurface(async () => (await Lamp.Create("red"), await Lamp.Create("blue")));
        var standing = intoAMastThatStands ? await OnTheSurface(() => Mast.Create(new() { Lamps = [blue.Id] }, Ct)) : null;
        await using var kind = Open();
        var together = kind.Database.IsSqlite() ? null : new SavesTogether("MastLamp");
        Db.Configure(() => Leg.Open<LinkContext>(o => new LinkContext(
            together is null ? o : new DbContextOptionsBuilder<LinkContext>(o).AddInterceptors(together).Options)));

        Exception?[] ends;
        try
        {
            ends = await Task.WhenAll(
                Record.ExceptionAsync(() => Mast.Create(new() { Lamps = [red.Id] }, Ct)).AsTask(),
                Record.ExceptionAsync(() => standing is null
                    ? Mast.Create(new() { Lamps = [red.Id] }, Ct)
                    : Mast.Update(standing.Id, new() { Lamps = [blue.Id, red.Id] }, Ct)).AsTask());
        }
        finally
        {
            Db.Reset();
        }

        Assert.Single(ends, static end => end is null);
        var loser = Assert.IsAssignableFrom<UnprocessableContent>(ends.Single(static end => end is not null));
        Assert.Equal([MastLampRow.Taken], loser.Errors["Lamps"]);
        Assert.True(together is null or { There: >= 2 }, "a save was refused before it came to its INSERT");
        Assert.Equal(standing is null ? 1 : 2, (await Rows()).Count);
    }

    [Fact]
    public async Task A_delete_clears_one_list_and_is_refused_by_the_other()
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        await OnTheSurface(async () =>
        {
            var (red, green) = (await Lamp.Create("red"), await Lamp.Create("green"));
            await NightRound.Create(new() { Lamps = [red.Id, green.Id] }, Ct);
            await Mast.Create(new() { Lamps = [green.Id] }, Ct);

            await Lamp.Delete(red.Id, Ct);
            await Assert.ThrowsAnyAsync<Conflict>(() => Lamp.Delete(green.Id, Ct));
            return 0;
        });

        await using var db = Open();
        var round = await db.Set<NightRound>().Include(r => r.Lamps).SingleAsync(Ct);
        Assert.Single(round.Lamps);
        Assert.Equal(1, await db.Set<Lamp>().CountAsync(Ct));
    }

    [Fact]
    public async Task What_is_referred_to_is_asked_through_from_both_ends_in_the_apps_own_tables()
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(() => Leg.Open<RaskReadDbContext>(static o => new RaskReadDbContext(o)));

        var (red, green) = (await Lamp.Create("red"), await Lamp.Create("green"));
        var mast = await Mast.Create(new() { Lamps = [red.Id] }, Ct);

        var of = await Mast.Where(m => m.Lamps.Any(l => l.Name == "red")).Select(m => m.Id);
        var free = await Lamp.Where(l => !l.Masts.Any()).Select(l => l.Id);
        var loaded = await Mast.Include(m => m.Lamps).Single(Ct);

        Assert.Equal((mast.Id, green.Id, "red"), (Assert.Single(of), Assert.Single(free), Assert.Single(loaded.Lamps).Name));
    }

    [Fact]
    public async Task The_one_owner_of_a_row_is_compared_and_loaded()
    {
        RequireServer();
        using var tenant = TenantInFlight.Use(Here);
        using var write = Db.Use(Open);
        using var read = ReadDb.Use(() => Leg.Open<RaskReadDbContext>(static o => new RaskReadDbContext(o)));

        var (red, green) = (await Lamp.Create("red"), await Lamp.Create("green"));
        var mast = await Mast.Create(new() { Lamps = [red.Id] }, Ct);

        var its = await Lamp.Where(l => l.Mast == mast.Id).Select(l => l.Name);
        var others = await Lamp.Where(l => l.Mast != mast.Id).Select(l => l.Name);
        var free = await Lamp.Where(l => l.Mast == null).Select(l => l.Name);
        var ids = await Lamp.OrderBy(l => l.Name).Select(l => (MastId?)l.Mast!.Id);
        var loaded = (await Lamp.Include(l => l.Mast)).ToDictionary(l => l.Id, l => l.Mast?.Id);

        Assert.Equal(("red", "green", "green"), (Assert.Single(its), Assert.Single(others), Assert.Single(free)));
        Assert.Equal([null, mast.Id], ids);
        Assert.Equal(new Dictionary<LampId, MastId?> { [red.Id] = mast.Id, [green.Id] = null }, loaded);
    }

    private static string MastLamps(LinkContext db) => db.Database.IsNpgsql() ? "\"rask_links\".\"MastLamp\"" : "\"MastLamp\"";

    // As the server holds them: a column that is not of its own uuid type is no Guid to read.
    private async Task<List<Guid>> Uuids()
    {
        await using var db = Open();
        var table = db.Database.IsNpgsql() ? "\"rask_links\".borrowed_bollards" : "borrowed_bollards";
#pragma warning disable EF1002, EF1003 // the table's name, written by the test
        return await db.Database.SqlQueryRaw<Guid>("SELECT id AS \"Value\" FROM " + table).ToListAsync(Ct);
#pragma warning restore EF1002, EF1003
    }

    private async Task<List<string>> Rows()
    {
        await using var db = Open();
        var table = MastLamps(db);
#pragma warning disable EF1002, EF1003 // the table's name, written by the test
        return await db.Database.SqlQueryRaw<string>("SELECT id AS \"Value\" FROM " + table).ToListAsync(Ct);
#pragma warning restore EF1002, EF1003
    }
}

[Collection(SqlServerCollection.Name)]
public sealed class SqliteLinkParityTests() : LinkParityTests(ProviderLeg.Sqlite("links"));

[Collection(SqlServerCollection.Name)]
public sealed class SqlServerLinkParityTests() : LinkParityTests(ProviderLeg.SqlServer("rask_e2e_links"));

[Collection(PostgresCollection.Name)]
public sealed class PostgresLinkParityTests() : LinkParityTests(ProviderLeg.Postgres(LinkContext.Schema));
