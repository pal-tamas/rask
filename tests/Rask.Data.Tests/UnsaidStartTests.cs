using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;

namespace Rask.Data.Tests;

// A member of a CreateRequest nothing set keeps the aggregate's own initializer where the request cannot start at it — the
// clock, a new id, a computed static, a reference — and a member set to nothing is written so.
public sealed class UnsaidStartTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();

    private bool _open = true;

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_member_a_request_leaves_unset_keeps_an_initializer_the_request_cannot_say()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Catamaran.Create(new Catamaran.CreateRequest { Name = "Triton", Berths = 2 });

        AssertStarts((await database.Load<Catamaran>(made.Id, Token))!);
    }

    [Fact]
    public async Task Each_of_many_requests_keeps_the_initializers_of_what_it_leaves_unset()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Catamaran.Create(
            [new Catamaran.CreateRequest { Name = "Triton", Berths = 2 }, new Catamaran.CreateRequest { Name = "Nereus", Berths = 3, Motto = null }], Token);

        AssertStarts((await database.Load<Catamaran>(made[0].Id, Token))!);
        Assert.Null((await database.Load<Catamaran>(made[1].Id, Token))!.Motto);
    }

    [Fact]
    public async Task What_a_request_is_set_to_is_written_a_null_a_false_and_an_empty_text_among_them()
    {
        await using var database = await StartDatabaseAsync();

        var made = await Catamaran.Create(new Catamaran.CreateRequest
        {
            Name = "Triton",
            Motto = null,
            Maker = "",
            Insured = false,
            Papers = null,
            LaunchedAt = null,
            Trim = null,
            Stores = new(),
            Berths = 0,
        });

        AssertNothing((await database.Load<Catamaran>(made.Id, Token))!);
    }

    [Fact]
    public async Task A_control_that_empties_a_member_writes_it_empty()
    {
        await using var database = await StartDatabaseAsync();
        var request = new Catamaran.CreateRequest { Name = "Triton", Berths = 2 };
        ExpressionAccessor.Parse(() => request.Motto).Setter("Homeward");
        ExpressionAccessor.Parse(() => request.Motto).Setter(null);
        ExpressionAccessor.Parse(() => request.Insured).Setter(false);
        ExpressionAccessor.Parse(() => request.Stores.Water).Setter("50 l");
        ExpressionAccessor.Parse(() => request.Stores.Water).Setter(null);

        var made = await Catamaran.Create(request);

        var stored = (await database.Load<Catamaran>(made.Id, Token))!;
        Assert.Equal((null, false, null), (stored.Motto, stored.Insured, stored.Stores));
        Assert.Equal(("yard", "blue"), (stored.Maker, stored.Trim?.Value));
    }

    [Fact]
    public async Task A_group_filled_in_is_written_over_the_initializer()
    {
        await using var database = await StartDatabaseAsync();
        var request = new Catamaran.CreateRequest { Name = "Triton", Berths = 2 };
        request.Stores.Package = "80 l";

        var made = await Catamaran.Create(request);

        Assert.Equal(CatamaranStores.Create(null, "80 l"), (await database.Load<Catamaran>(made.Id, Token))!.Stores);
    }

    [Fact]
    public async Task A_required_member_left_unset_is_refused_under_its_name_whatever_its_initializer()
    {
        await using var database = await StartDatabaseAsync();
        var request = new Catamaran.CreateRequest { Name = "Triton" };

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Catamaran.Create(request));

        var failure = Assert.Single(refused.Failures);
        Assert.Equal(["Berths"], failure.Fields);
        Assert.Equal(Rules.Required, failure.Message);
    }

    [Fact]
    public async Task A_member_a_json_body_leaves_out_keeps_its_initializer()
    {
        await using var database = await StartDatabaseAsync();
        var request = JsonSerializer.Deserialize<Catamaran.CreateRequest>("""{ "Name": "Triton", "Berths": 2, "Boards": [{ "Length": 3 }] }""")!;

        var made = await Catamaran.Create(request);

        var stored = (await database.Load<Catamaran>(made.Id, Token))!;
        AssertStarts(stored);
        AssertStarts(Assert.Single(stored.Boards));
    }

    [Fact]
    public async Task A_member_a_json_body_names_with_null_is_written_null()
    {
        await using var database = await StartDatabaseAsync();
        var request = JsonSerializer.Deserialize<Catamaran.CreateRequest>(
            """
            {
              "Name": "Triton", "Berths": 0, "Motto": null, "Maker": "", "Insured": false, "Papers": null, "LaunchedAt": null,
              "Trim": null, "Stores": null, "Boards": [{ "Length": 3, "Raised": false, "Maker": null, "Stores": null }]
            }
            """)!;

        var made = await Catamaran.Create(request);

        var stored = (await database.Load<Catamaran>(made.Id, Token))!;
        AssertNothing(stored);
        AssertNothing(Assert.Single(stored.Boards));
    }

    [Theory]
    [InlineData("null", 0)]
    [InlineData("[]", 0)]
    [InlineData("[{ \"Length\": 3 }]", 1)]
    public async Task A_list_of_rows_a_json_body_names_null_is_one_of_none(string boards, int stored)
    {
        await using var database = await StartDatabaseAsync();
        var request = JsonSerializer.Deserialize<Catamaran.CreateRequest>($$"""{ "Name": "Triton", "Berths": 2, "Boards": {{boards}} }""")!;

        var made = await Catamaran.Create(request);

        Assert.Equal(stored, (await database.Load<Catamaran>(made.Id, Token))!.Boards.Count);
    }

    [Fact]
    public async Task A_row_a_json_body_names_null_is_refused_for_what_it_may_not_be_without()
    {
        await using var database = await StartDatabaseAsync();
        var request = JsonSerializer.Deserialize<Catamaran.CreateRequest>("""{ "Name": "Triton", "Berths": 2, "Boards": [null] }""")!;

        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Catamaran.Create(request));

        Assert.Equal(["Boards[0].Length"], Assert.Single(refused.Failures).Fields);
    }

    [Fact]
    public async Task A_row_added_to_a_create_keeps_the_childs_initializers_of_what_it_leaves_unset()
    {
        await using var database = await StartDatabaseAsync();
        var request = new Catamaran.CreateRequest { Name = "Triton", Berths = 2 };
        request.Boards.Add(new() { Length = 3 });
        request.Boards.Add(new() { Length = 4, Raised = false, Maker = null, Stores = new() });

        var made = await Catamaran.Create(request);

        var boards = (await database.Load<Catamaran>(made.Id, Token))!.Boards.OrderBy(static b => b.Length).ToList();
        Assert.Equal([3, 4], boards.Select(static b => b.Length));
        AssertStarts(boards[0]);
        AssertNothing(boards[1]);
    }

    [Fact]
    public async Task A_row_added_to_an_update_keeps_the_childs_initializers_and_a_stored_row_what_it_holds()
    {
        await using var database = await StartDatabaseAsync();
        var create = new Catamaran.CreateRequest { Name = "Triton", Berths = 2 };
        create.Boards.Add(new() { Length = 4, Raised = false, Maker = null, Stores = new() });
        var made = await Catamaran.Create(create);
        var update = await Catamaran.UpdateRequest.Of(made.Id, Token);
        update.Boards.Add(new() { Length = 3 });

        await Catamaran.Update(made.Id, update, Token);

        var boards = (await database.Load<Catamaran>(made.Id, Token))!.Boards.OrderBy(static b => b.Length).ToList();
        Assert.Equal([3, 4], boards.Select(static b => b.Length));
        AssertStarts(boards[0]);
        AssertNothing(boards[1]);
    }

    [Fact]
    public async Task A_reference_a_request_leaves_unset_keeps_its_initializer_and_one_set_to_null_names_none()
    {
        await using var database = await StartDatabaseAsync();
        await Jetty.Named("House", Jetty.HouseId).Save(cancellationToken: Token);

        var unset = await Tender.Create(new Tender.CreateRequest { Name = "Pip" });
        var none = await Tender.Create(new Tender.CreateRequest { Name = "Stray", Home = null });

        Assert.Equal(Jetty.HouseId, (await database.Load<Tender>(unset.Id, Token))!.Home?.Id);
        Assert.Null((await database.Load<Tender>(none.Id, Token))!.Home);
    }

    [Fact]
    public async Task A_gated_member_a_request_leaves_unset_keeps_its_initializer_while_the_gate_is_open()
    {
        await using var database = await StartDatabaseAsync();

        var made = await LitBuoy.Create(new LitBuoy.CreateRequest { Name = "North" });

        var stored = (await database.Load<LitBuoy>(made.Id, Token))!;
        Assert.Equal(("white", "Onward"), (stored.Light, stored.CallSign));
    }

    [Fact]
    public async Task A_new_row_stores_nothing_behind_a_shut_gate_its_initializer_neither()
    {
        await using var database = await StartDatabaseAsync();
        _open = false;

        var unset = await LitBuoy.Create(new LitBuoy.CreateRequest { Name = "North" });
        var set = await LitBuoy.Create(new LitBuoy.CreateRequest { Name = "South", Light = "red", CallSign = "S1" });

        var stored = new[] { (await database.Load<LitBuoy>(unset.Id, Token))!, (await database.Load<LitBuoy>(set.Id, Token))! };
        Assert.All(stored, static b => Assert.Equal((null, null), (b.Light, b.CallSign)));
    }

    // Every member that starts where the request cannot, beside the name and the berths each test gives.
    private static void AssertStarts(Catamaran stored)
    {
        Assert.Equal(("Onward", "yard", true, "blue"), (stored.Motto, stored.Maker, stored.Insured, stored.Trim?.Value));
        Assert.Equal(CatamaranStores.Create("blue", null), stored.Stores);
        Assert.NotNull(stored.Papers);
        Assert.NotEqual(Guid.Empty, stored.Papers);
        Assert.NotNull(stored.LaunchedAt);
        Assert.NotEqual(default, stored.LaunchedAt);
    }

    private static void AssertStarts(Daggerboard stored)
    {
        Assert.Equal((true, "yard"), (stored.Raised, stored.Maker));
        Assert.Equal(CatamaranStores.Create("blue", null), stored.Stores);
    }

    private static void AssertNothing(Catamaran stored)
    {
        Assert.Equal((null, "", false, null, 0), (stored.Motto, stored.Maker, stored.Insured, stored.Trim, stored.Berths));
        Assert.Equal((null, null, null), (stored.Papers, stored.LaunchedAt, stored.Stores));
    }

    private static void AssertNothing(Daggerboard stored) =>
        Assert.Equal((false, null, null), (stored.Raised, stored.Maker, stored.Stores));

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), services: s => s.AddRaskGate<TruckModule>((_, _) => _open));
}
