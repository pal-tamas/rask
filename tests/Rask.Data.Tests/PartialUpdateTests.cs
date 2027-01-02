using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// An UpdateRequest says what changes: a member nothing set keeps what is stored — a value, a reference, the children, a member
// of a stored child — and one set to nothing is cleared.
public sealed class PartialUpdateTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_update_that_says_nothing_of_the_children_keeps_them()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();

        await Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Name = "Pandora", Paint = "red", Masts = 3 }, Token);

        Assert.Equal(["canvas", "flax"], (await StoredAsync(database, made.Id)).Sails.Select(static s => s.Cloth).Order());
    }

    [Fact]
    public async Task An_empty_list_lets_every_child_go()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();

        await Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Sails = [] }, Token);

        var stored = await StoredAsync(database, made.Id);
        Assert.Empty(stored.Sails);
        Assert.Equal("Hebe", stored.Name);
    }

    [Fact]
    public async Task A_member_nothing_set_keeps_what_is_stored_whatever_its_type()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();

        var saved = await Barkentine.Update(made.Id, made.Version, new Barkentine.UpdateRequest { Name = "Pandora" }, Token);

        var stored = await StoredAsync(database, made.Id);
        Assert.Equal(2, saved.Version.Value);
        Assert.Equal(("Pandora", "blue", 3, true, "Onward"), (stored.Name, stored.Paint.Value, stored.Masts, stored.Laden, stored.Motto));
        Assert.Equal((HullSize.Create(30, 8), made.Home?.Id), (stored.Size, stored.Home?.Id));
    }

    [Fact]
    public async Task A_member_set_to_nothing_is_cleared()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();

        await Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Motto = null, Size = new(), Home = null, Laden = false }, Token);

        var stored = await StoredAsync(database, made.Id);
        Assert.Equal((null, null, null, false), (stored.Motto, stored.Size, stored.Home, stored.Laden));
        Assert.Equal(("Hebe", 3), (stored.Name, stored.Masts));
    }

    [Fact]
    public async Task A_required_member_set_to_nothing_is_refused_under_its_name()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Paint = null }, Token));

        Assert.Equal(["Paint"], Assert.Single(refused.Failures).Fields);
        Assert.Equal("blue", (await StoredAsync(database, made.Id)).Paint.Value);
    }

    [Fact]
    public async Task A_row_that_names_a_child_keeps_the_members_it_leaves_unset_and_a_row_that_names_none_is_a_new_one()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();
        var canvas = made.Sails.Single(static s => s.Cloth == "canvas");

        await Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Sails = [new() { Id = canvas.Id, Area = 90 }, new() { Cloth = "silk", Area = 5 }] }, Token);

        var sails = (await StoredAsync(database, made.Id)).Sails.OrderByDescending(static s => s.Area).ToList();
        Assert.Equal((canvas.Id, "canvas", 90, false, "Lapthorn"), (sails[0].Id, sails[0].Cloth, sails[0].Area, sails[0].Set, sails[0].Maker));
        Assert.Equal(("silk", 5, true, null, 2), (sails[1].Cloth, sails[1].Area, sails[1].Set, sails[1].Maker, sails.Count));
    }

    [Fact]
    public async Task A_new_row_left_without_a_required_member_is_refused_under_its_place()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() =>
            Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Sails = [new() { Id = made.Sails[0].Id }, new() { Cloth = "silk" }] }, Token));

        Assert.Equal(["Sails[1].Area"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task A_json_body_that_leaves_a_member_out_keeps_it_and_one_that_names_it_null_clears_it()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();
        var request = JsonSerializer.Deserialize<Barkentine.UpdateRequest>("""{ "Masts": 4, "Motto": null }""")!;

        await Barkentine.Update(made.Id, request, Token);

        var stored = await StoredAsync(database, made.Id);
        Assert.Equal(("Hebe", 4, null, 2), (stored.Name, stored.Masts, stored.Motto, stored.Sails.Count));
    }

    [Fact]
    public async Task The_opener_reads_what_is_stored_for_a_member_nothing_set()
    {
        await using var database = await StartDatabaseAsync();
        var made = await MadeAsync();

        await Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Motto = "Homeward" }, Token);
        var refused = await Assert.ThrowsAnyAsync<Conflict>(() => Barkentine.Update(made.Id, new Barkentine.UpdateRequest { Masts = 0 }, Token));

        Assert.Equal(Barkentine.Mastless, refused.Sentence);
        Assert.Equal("Homeward", (await StoredAsync(database, made.Id)).Motto);
    }

    // The request is the caller's: what is kept is read into a copy, or the second aggregate would be given the first's name.
    [Fact]
    public async Task One_request_updates_two_aggregates_each_keeping_its_own()
    {
        await using var database = await StartDatabaseAsync();
        var hebe = await MadeAsync();
        var pandora = await MadeAsync("Pandora");
        var request = new Barkentine.UpdateRequest { Motto = "Homeward" };

        await Barkentine.Update(hebe.Id, request, Token);
        await Barkentine.Update(pandora.Id, request, Token);

        Assert.Equal(("Hebe", "Homeward"), ((await StoredAsync(database, hebe.Id)).Name, (await StoredAsync(database, hebe.Id)).Motto));
        Assert.Equal(("Pandora", "Homeward"), ((await StoredAsync(database, pandora.Id)).Name, (await StoredAsync(database, pandora.Id)).Motto));
    }

    private static async Task<Barkentine> MadeAsync(string name = "Hebe")
    {
        var home = await Roadstead.Create(new Roadstead.CreateRequest { Name = "Spithead" });
        return await Barkentine.Create(new Barkentine.CreateRequest
        {
            Name = name,
            Paint = "blue",
            Masts = 3,
            Laden = true,
            Motto = "Onward",
            Size = new() { Length = 30, Beam = 8 },
            Home = home.Id,
            Sails = [new() { Cloth = "canvas", Area = 80, Set = false, Maker = "Lapthorn" }, new() { Cloth = "flax", Area = 20 }],
        });
    }

    private static async Task<Barkentine> StoredAsync(TestDatabase database, Guid id) => (await database.Load<Barkentine>(id, Token))!;

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
