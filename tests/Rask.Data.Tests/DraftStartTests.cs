using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

// A create writes what it is given and nothing else: a member the draft leaves out keeps its initializer, and the generated
// CreateRequest starts where the initializer does. An edit that leaves a member out keeps what is stored.
public sealed class DraftStartTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_member_a_draft_leaves_out_keeps_its_initializer()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create(new TrimaranDraft("Triton", Insured: false));

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal(("Triton", false), (stored.Name, stored.Insured));
        AssertStarts(stored);
    }

    [Fact]
    public async Task Each_of_many_drafts_keeps_the_initializers_of_what_it_leaves_out()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create([new TrimaranDraft("Triton", Insured: false), new TrimaranDraft("Nereus", Insured: true)], Token);

        Assert.Equal([("Triton", false), ("Nereus", true)], made.Select(static t => (t.Name, t.Insured)));
        foreach (var trimaran in made)
        {
            AssertStarts((await database.Load<Trimaran>(trimaran.Id, Token))!);
        }
    }

    [Fact]
    public async Task What_a_draft_names_is_written_over_the_initializer_a_null_and_an_empty_list_among_them()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create(new TrimaranLine("Triton", Motto: null, Trim: null, Insured: false, TrimaranRig.Sloop, Berths: 0, Flags: []));

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal((null, null, false, TrimaranRig.Sloop, 0), (stored.Motto, stored.Trim, stored.Insured, stored.Rig, stored.Berths));
        Assert.Empty(stored.Flags);
        Assert.Equal((900L, 1.5m), (stored.Weight.Value, stored.Draught));
    }

    [Fact]
    public async Task A_member_a_request_leaves_out_keeps_its_initializer()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create(new Trimaran.CreateRequest { Name = "Triton" });

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal(("Triton", true), (stored.Name, stored.Insured));
        AssertStarts(stored);
    }

    [Fact]
    public async Task Each_of_many_requests_keeps_the_initializers_of_what_it_leaves_out()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create([new Trimaran.CreateRequest { Name = "Triton" }, new Trimaran.CreateRequest { Name = "Nereus", Berths = 2 }], Token);

        Assert.Equal([6, 2], made.Select(static t => t.Berths));
        AssertStarts((await database.Load<Trimaran>(made[0].Id, Token))!);
    }

    [Fact]
    public async Task What_a_request_is_set_to_is_written_over_the_initializer_a_null_among_them()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Trimaran.Create(new Trimaran.CreateRequest
        {
            Name = "Triton",
            Motto = null,
            Trim = null,
            Insured = false,
            Rig = TrimaranRig.Sloop,
            Berths = 0,
            Draught = null,
            Flags = [],
        });

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal((null, null, false, TrimaranRig.Sloop, 0, null), (stored.Motto, stored.Trim, stored.Insured, stored.Rig, stored.Berths, stored.Draught));
        Assert.Empty(stored.Flags);
    }

    [Fact]
    public async Task A_row_added_to_a_request_starts_where_the_child_does()
    {
        await using var database = await StartDatabaseAsync();
        var request = new Trimaran.CreateRequest { Name = "Triton" };
        request.Outriggers.Add(new() { Litres = 40 });
        request.Outriggers.Add(new() { Litres = 60, Watertight = false, Maker = null });

        var made = await Trimaran.Create(request);

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal(
            [(40, true, "yard"), (60, false, null)],
            stored.Outriggers.OrderBy(static o => o.Litres).Select(static o => (o.Litres, o.Watertight, o.Maker)));
    }

    [Fact]
    public async Task An_edit_keeps_what_is_stored_of_a_member_it_leaves_out_not_the_initializer()
    {
        await using var database = await StartDatabaseAsync();
        var made = await Trimaran.Create(new TrimaranLine("Triton", Motto: null, Trim: "red", Insured: false, TrimaranRig.Sloop, Berths: 3, Flags: ["Z"]));

        await Trimaran.Refit(made.Id, made.Version, new TrimaranRefit(4), Token);

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal(
            ("Triton", null, "red", false, TrimaranRig.Sloop, 4),
            (stored.Name, stored.Motto, stored.Trim?.Value, stored.Insured, stored.Rig, stored.Berths));
        Assert.Equal(["Z"], stored.Flags);
    }

    [Fact]
    public async Task An_update_request_read_off_the_aggregate_holds_what_is_stored_not_the_initializer()
    {
        await using var database = await StartDatabaseAsync();
        var made = await Trimaran.Create(new TrimaranLine("Triton", Motto: null, Trim: null, Insured: false, TrimaranRig.Sloop, Berths: 3, Flags: []));
        var request = await Trimaran.UpdateRequest.Of(made.Id, Token);
        request.Berths = 4;

        await Trimaran.Update(made.Id, request, Token);

        var stored = (await database.Load<Trimaran>(made.Id, Token))!;
        Assert.Equal((null, null, false, TrimaranRig.Sloop, 4), (stored.Motto, stored.Trim, stored.Insured, stored.Rig, stored.Berths));
        Assert.Empty(stored.Flags);
    }

    // Every member that starts somewhere, beside the name and the insurance each test gives.
    private static void AssertStarts(Trimaran stored)
    {
        Assert.Equal(("Onward", "blue", 900L, HullSize.Create(12, 8)), (stored.Motto, stored.Trim?.Value, stored.Weight.Value, stored.Size));
        Assert.Equal((TrimaranRig.Ketch, 6, 1.5m, null), (stored.Rig, stored.Berths, stored.Draught, stored.Crew));
        Assert.Equal(["Q", "H"], stored.Flags);
        Assert.Empty(stored.Outriggers);
    }

    private Task<TestDatabase> StartDatabaseAsync() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
