using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Rask.Data.Tests.Quays;

namespace Rask.Data.Tests;

/// <summary>References to parts of another aggregate — a mast's lamps, which are a depot's — in all a reference to an aggregate does.</summary>
public sealed class BelongsToManyPartTests : IDisposable
{
    private static readonly Guid Here = Guid.NewGuid();

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task Parts_are_referred_to_and_read_from_both_ends()
    {
        await using var db = await Start();
        var depot = await LampDepot.Create(["red", "green", "blue"]);
        var (red, green) = (Of(depot, "red"), Of(depot, "green"));

        var mast = await DepotMast.Create(new() { Name = "north", Lamps = [red, green] }, Token);
        await DepotMast.Update(mast.Id, new() { Lamps = [green] }, Token);

        var of = await DepotMast.Where(m => m.Lamps.Any(l => l.Name == "green")).Select(m => m.Name);
        var free = await DepotLamp.Where(l => !l.DepotMasts.Any()).Select(l => l.Name);
        var ofDepot = await DepotMast.Where(m => m.Lamps.Any(l => l.LampDepot.Id == depot.Id)).Count(Token);
        Assert.Equal(("north", 1), (Assert.Single(of), ofDepot));
        Assert.Equal(["blue", "red"], free.Order());
    }

    [Fact]
    public async Task An_id_of_no_part_of_another_tenants_or_already_held_is_refused_under_the_list()
    {
        await using var db = await Start();
        LampDepot theirs;
        using (TenantInFlight.Use(Guid.NewGuid()))
        {
            theirs = await LampDepot.Create(["theirs"]);
        }

        var red = Of(await LampDepot.Create(["red"]), "red");
        await DepotMast.Create(new() { Name = "north", Lamps = [red] }, Token);

        var none = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => DepotMast.Create(new() { Name = "a", Lamps = [DepotLampId.Create()] }, Token));
        var foreign = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => DepotMast.Create(new() { Name = "b", Lamps = [Of(theirs, "theirs")] }, Token));
        var taken = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => DepotMast.Create(new() { Name = "c", Lamps = [red] }, Token));

        Assert.Equal(["Lamps", "Lamps", "Lamps"], new[] { none, foreign, taken }.Select(r => Assert.Single(r.Errors.Keys)));
    }

    [Fact]
    public async Task A_part_that_is_referred_to_stays_when_it_is_taken_out_and_when_its_aggregate_is_deleted()
    {
        await using var db = await Start();
        var depot = await LampDepot.Create(["red", "green"]);
        await DepotMast.Create(new() { Name = "north", Lamps = [Of(depot, "red")] }, Token);

        var scrapped = await Assert.ThrowsAnyAsync<Conflict>(() => LampDepot.Scrap(depot.Id, Of(depot, "red"), Token));
        var tried = await LampDepot.DryRunDelete(depot.Id, Token);
        var deleted = await Assert.ThrowsAnyAsync<Conflict>(() => LampDepot.Delete(depot.Id, Token));
        await LampDepot.Scrap(depot.Id, Of(depot, "green"), Token);

        Assert.Equal("The depot lamp cannot be deleted: a depot mast refers to it. Delete or change that depot mast first.", scrapped.Message);
        Assert.Equal(deleted.Message, Assert.Single(tried).Message);
        Assert.Equal("red", Assert.Single((await db.Load<LampDepot>(depot.Id, Token))!.Lamps).Name);
    }

    // The queries an app asked its class of links, on the part itself.
    [Fact]
    public async Task The_one_owner_of_a_part_is_read_filtered_by_and_loaded()
    {
        await using var db = await Start();
        var depot = await LampDepot.Create(["red", "green", "blue"]);
        var (red, green, blue) = (Of(depot, "red"), Of(depot, "green"), Of(depot, "blue"));
        var north = await DepotMast.Create(new() { Name = "north", Lamps = [red, green] }, Token);

        List<DepotMastId> masts = [north.Id, DepotMastId.Create()];
        var both = await DepotLamp.Any(l => l.Id == red && l.Mast!.Id == north.Id, Token);
        var among = await DepotLamp.Any(l => l.Id == blue && masts.Contains(l.Mast!.Id), Token) || !await DepotLamp.Any(l => l.Id == red && masts.Contains(l.Mast!.Id), Token);
        var ofOwner = await DepotLamp.Where(l => l.Mast!.Id == north.Id).Select(l => l.Id);
        List<DepotLampId> asked = [red, blue];
        var owners = (await DepotLamp.Where(l => asked.Contains(l.Id) && l.Mast != null).Select(l => new { l.Id, Mast = l.Mast!.Id })).ToDictionary(l => l.Id, l => l.Mast);
        var free = await DepotLamp.Where(l => l.Mast == null).Select(l => l.Name);
        var others = await DepotLamp.Where(l => l.Mast!.Id != north.Id).Select(l => l.Name);
        var maybe = Assert.Single(await DepotLamp.Where(l => l.Id == blue).Select(l => (DepotMastId?)l.Mast!.Id));
        var name = Assert.Single(await DepotLamp.Where(l => l.Id == blue).Select(l => l.Mast!.Name));
        var loaded = await DepotLamp.Include(l => l.Mast).OrderBy(l => l.Name);

        var named = await DepotLamp.Where(l => l.Mast == north.Id).Select(l => l.Name);
        var notNamed = await DepotLamp.Where(l => l.Mast != north.Id).Select(l => l.Name);
        var each = (await DepotLamp.Include(l => l.Mast).Where(l => asked.Contains(l.Id))).ToDictionary(l => l.Id, l => l.Mast?.Id);

        Assert.Equal((true, false), (both, among));
        Assert.Equal(["green", "red"], named.Order());
        Assert.Equal("blue", Assert.Single(notNamed));
        Assert.Equal(new Dictionary<DepotLampId, DepotMastId?> { [red] = north.Id, [blue] = null }, each);
        Assert.Equal(new[] { red, green }.ToHashSet(), ofOwner.ToHashSet());
        Assert.Equal((red, north.Id), (Assert.Single(owners).Key, owners[red]));
        Assert.Equal(("blue", "blue"), (Assert.Single(free), Assert.Single(others)));
        Assert.Null(maybe);
        Assert.Null(name);
        Assert.Equal([null, "north", "north"], loaded.Select(l => l.Mast?.Name));
    }

    // Reading the one mast of every lamp to compare it would go through them all.
    [Fact]
    public async Task The_parts_of_one_owner_are_found_from_the_owner()
    {
        var log = new List<string>();
        await using var db = await TestDatabase.Start(
            o => o.UseSqlite(_sqlite.ConnectionString).LogTo(log.Add, [RelationalEventId.CommandExecuted]), tenant: Here, cancellationToken: Token);
        var mast = DepotMastId.Create();
        log.Clear();

        await DepotLamp.Where(l => l.Mast!.Id == mast).Select(l => l.Id);

        Assert.DoesNotContain("LIMIT 1", Assert.Single(log), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_part_that_goes_is_taken_off_each_list_that_lets_it_go_but_not_as_its_last()
    {
        await using var db = await Start();
        var depot = await LampDepot.Create(["red", "green"]);
        var (red, green) = (Of(depot, "red"), Of(depot, "green"));
        var round = await DepotRound.Create(new() { Lamps = [red, green] }, Token);

        await LampDepot.Scrap(depot.Id, green, Token);
        var last = await Assert.ThrowsAnyAsync<Conflict>(() => LampDepot.Scrap(depot.Id, red, Token));
        var whole = await Assert.ThrowsAnyAsync<Conflict>(() => LampDepot.Delete(depot.Id, Token));

        Assert.Equal(red, Assert.Single((await db.Load<DepotRound>(round.Id, Token))!.Lamps).Id);
        Assert.Equal("The depot lamp cannot be deleted: a depot round refers to it. Delete or change that depot round first.", last.Message);
        Assert.Equal(last.Message, whole.Message);
    }

    private static DepotLampId Of(LampDepot depot, string lamp) => depot.Lamps.Single(l => l.Name == lamp).Id;

    private Task<TestDatabase> Start() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), tenant: Here, cancellationToken: Token);
}
