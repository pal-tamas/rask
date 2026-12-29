using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace Rask.Data.Tests;

/// <summary>
///     A list of ids an entry is handed is one member of its request, as a list of links is: read off the rows that hold them,
///     handed back as the reader left it, and refused under itself.
/// </summary>
public sealed class IdListRequestTests : IDisposable
{
    private static readonly Guid Acme = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000a1");
    private static readonly Guid Globex = new("7b2e1d4f-3c8a-4f0b-9d2c-0000000000b2");

    private readonly InMemorySqlite _sqlite = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _sqlite.Dispose();

    [Fact]
    public async Task A_request_read_off_the_aggregate_holds_the_ids_it_keeps_and_saved_untouched_leaves_its_rows_alone()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (north, south) = (await Fitted("north"), await Fitted("south"));
        var made = await Boiler.Create(new() { Name = "One", Spigots = [north, south] }, Token);
        var rows = await RowsOf(database, made.Id);

        var request = await Boiler.UpdateRequest.Of(made.Id, Token);
        List<SpigotId> held = request.Spigots;
        request.Name = "Renamed";
        await Boiler.Update(made.Id, request, Token);

        Assert.Equal(Sorted([north, south]), Sorted(held));
        Assert.Equal(rows, await RowsOf(database, made.Id));
        Assert.Equal("Renamed", (await database.Load<Boiler>(made.Id, Token))!.Name);
    }

    [Fact]
    public async Task One_taken_off_and_one_put_on_changes_those_rows_and_none_is_refused_under_the_list()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (north, south, east) = (await Fitted("north"), await Fitted("south"), await Fitted("east"));
        var made = await Boiler.Create(new() { Name = "One", Spigots = [north, south] }, Token);
        var before = await RowsOf(database, made.Id);

        var request = await Boiler.UpdateRequest.Of(made.Id, Token);
        request.Spigots = [south, east];
        await Boiler.Update(made.Id, request, Token);
        var after = await RowsOf(database, made.Id);
        request = await Boiler.UpdateRequest.Of(made.Id, Token);
        request.Spigots.Clear();
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Boiler.Update(made.Id, request, Token));

        Assert.Equal(Sorted([south, east]), Sorted(after.Select(static row => row.Spigot)));
        Assert.Contains(before.Single(row => row.Spigot == south), after);
        Assert.Equal(["Spigots"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(after, await RowsOf(database, made.Id));
    }

    [Fact]
    public async Task The_step_is_handed_the_ids_as_they_stand_in_their_order_and_one_picked_twice_twice()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (north, south) = (await Fitted("north"), await Fitted("south"));

        var made = await Boiler.Create(new() { Name = "One", Spigots = [south, north, south] }, Token);

        Assert.Equal([south, north, south], made.Handed);
        Assert.Equal(2, (await RowsOf(database, made.Id)).Count);
    }

    [Fact]
    public async Task An_id_of_no_row_and_one_of_another_tenants_are_refused_alike_and_nothing_is_saved()
    {
        await using var database = await Start();
        SpigotId theirs;
        using (TenantInFlight.Use(Globex))
        {
            theirs = await Fitted("theirs");
        }

        using var tenant = TenantInFlight.Use(Acme);
        var north = await Fitted("north");

        var nobodys = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Boiler.Create(new() { Name = "One", Spigots = [north, SpigotId.Create()] }, Token));
        var another = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Boiler.Create(new() { Name = "One", Spigots = [north, theirs] }, Token));

        Assert.Equal(["No such spigot."], nobodys.Errors["Spigots[1]"]);
        Assert.Equal(["No such spigot."], another.Errors["Spigots[1]"]);
        Assert.Equal(0, await database.Context.Set<Boiler>().CountAsync(Token));
    }

    [Fact]
    public async Task A_list_named_for_the_ids_is_read_off_their_collection_and_one_the_aggregate_holds_nothing_alike_for_starts_empty()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (north, south) = (await Fitted("north"), await Fitted("south"));
        var made = await Boiler.Create(new() { Name = "One", Spigots = [north, south] }, Token);

        var keep = await Boiler.KeepRequest.Of(made.Id, Token);
        var trying = await Boiler.TryRequest.Of(made.Id, Token);
        keep.SpigotIds.Remove(south);
        await Boiler.Keep(made.Id, keep, Token);

        Assert.Empty(trying.Spares);
        Assert.Equal([north], (await RowsOf(database, made.Id)).Select(static row => row.Spigot));
    }

    [Fact]
    public async Task A_JSON_body_names_the_ids_as_values_and_a_null_list_is_one_of_none()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var north = await Fitted("north");
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var request = JsonSerializer.Deserialize<Boiler.CreateRequest>($$"""{"name":"One","spigots":["{{north.Value}}"]}""", web)!;
        var none = JsonSerializer.Deserialize<Boiler.CreateRequest>("""{"name":"One","spigots":null}""", web)!;
        var made = await Boiler.Create(request, Token);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Boiler.Create(none, Token));

        Assert.Equal([north], (await RowsOf(database, made.Id)).Select(static row => row.Spigot));
        Assert.Equal(["Spigots"], Assert.Single(refused.Failures).Fields);
    }

    private static IEnumerable<Guid> Sorted(IEnumerable<SpigotId> ids) => ids.Select(static id => id.Value).Order();

    private static async Task<SpigotId> Fitted(string name)
    {
        var spigot = Spigot.Fitted(name);
        await spigot.Save(cancellationToken: Token);
        return spigot.Id;
    }

    private static async Task<List<(int Id, SpigotId Spigot)>> RowsOf(TestDatabase database, BoilerId boiler) =>
        [.. (await database.Load<Boiler>(boiler, Token))!.Spigots.Select(static fed => (fed.Id, fed.Spigot.Id)).OrderBy(static row => row.Item1)];

    private Task<TestDatabase> Start() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
