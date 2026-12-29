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
        var made = await Cistern.Create(new() { Name = "One", Nozzles = [north, south] }, Token);
        var rows = await RowsOf(database, made.Id);

        var request = await Cistern.UpdateRequest.Of(made.Id, Token);
        List<NozzleId> held = request.Nozzles;
        request.Name = "Renamed";
        await Cistern.Update(made.Id, request, Token);

        Assert.Equal(Sorted([north, south]), Sorted(held));
        Assert.Equal(rows, await RowsOf(database, made.Id));
        Assert.Equal("Renamed", (await database.Load<Cistern>(made.Id, Token))!.Name);
    }

    [Fact]
    public async Task One_taken_off_and_one_put_on_changes_those_rows_and_none_is_refused_under_the_list()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (north, south, east) = (await Fitted("north"), await Fitted("south"), await Fitted("east"));
        var made = await Cistern.Create(new() { Name = "One", Nozzles = [north, south] }, Token);
        var before = await RowsOf(database, made.Id);

        var request = await Cistern.UpdateRequest.Of(made.Id, Token);
        request.Nozzles = [south, east];
        await Cistern.Update(made.Id, request, Token);
        var after = await RowsOf(database, made.Id);
        request = await Cistern.UpdateRequest.Of(made.Id, Token);
        request.Nozzles.Clear();
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Cistern.Update(made.Id, request, Token));

        Assert.Equal(Sorted([south, east]), Sorted(after.Select(static row => row.Nozzle)));
        Assert.Contains(before.Single(row => row.Nozzle == south), after);
        Assert.Equal(["Nozzles"], Assert.Single(refused.Failures).Fields);
        Assert.Equal(after, await RowsOf(database, made.Id));
    }

    [Fact]
    public async Task The_step_is_handed_the_ids_as_they_stand_in_their_order_and_one_picked_twice_twice()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (north, south) = (await Fitted("north"), await Fitted("south"));

        var made = await Cistern.Create(new() { Name = "One", Nozzles = [south, north, south] }, Token);

        Assert.Equal([south, north, south], made.Handed);
        Assert.Equal(2, (await RowsOf(database, made.Id)).Count);
    }

    [Fact]
    public async Task An_id_of_no_row_and_one_of_another_tenants_are_refused_alike_and_nothing_is_saved()
    {
        await using var database = await Start();
        NozzleId theirs;
        using (TenantInFlight.Use(Globex))
        {
            theirs = await Fitted("theirs");
        }

        using var tenant = TenantInFlight.Use(Acme);
        var north = await Fitted("north");

        var nobodys = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Cistern.Create(new() { Name = "One", Nozzles = [north, NozzleId.Create()] }, Token));
        var another = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Cistern.Create(new() { Name = "One", Nozzles = [north, theirs] }, Token));

        Assert.Equal(["No such nozzle."], nobodys.Errors["Nozzles[1]"]);
        Assert.Equal(["No such nozzle."], another.Errors["Nozzles[1]"]);
        Assert.Equal(0, await database.Context.Set<Cistern>().CountAsync(Token));
    }

    [Fact]
    public async Task A_list_named_for_the_ids_is_read_off_their_collection_and_one_the_aggregate_holds_nothing_alike_for_starts_empty()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var (north, south) = (await Fitted("north"), await Fitted("south"));
        var made = await Cistern.Create(new() { Name = "One", Nozzles = [north, south] }, Token);

        var keep = await Cistern.KeepRequest.Of(made.Id, Token);
        var trying = await Cistern.TryRequest.Of(made.Id, Token);
        keep.NozzleIds.Remove(south);
        await Cistern.Keep(made.Id, keep, Token);

        Assert.Empty(trying.Spares);
        Assert.Equal([north], (await RowsOf(database, made.Id)).Select(static row => row.Nozzle));
    }

    [Fact]
    public async Task A_JSON_body_names_the_ids_as_values_and_a_null_list_is_one_of_none()
    {
        await using var database = await Start();
        using var tenant = TenantInFlight.Use(Acme);
        var north = await Fitted("north");
        var web = new JsonSerializerOptions(JsonSerializerDefaults.Web);

        var request = JsonSerializer.Deserialize<Cistern.CreateRequest>($$"""{"name":"One","nozzles":["{{north.Value}}"]}""", web)!;
        var none = JsonSerializer.Deserialize<Cistern.CreateRequest>("""{"name":"One","nozzles":null}""", web)!;
        var made = await Cistern.Create(request, Token);
        var refused = await Assert.ThrowsAnyAsync<UnprocessableContent>(() => Cistern.Create(none, Token));

        Assert.Equal([north], (await RowsOf(database, made.Id)).Select(static row => row.Nozzle));
        Assert.Equal(["Nozzles"], Assert.Single(refused.Failures).Fields);
    }

    private static IEnumerable<Guid> Sorted(IEnumerable<NozzleId> ids) => ids.Select(static id => id.Value).Order();

    private static async Task<NozzleId> Fitted(string name)
    {
        var nozzle = Nozzle.Fitted(name);
        await nozzle.Save(cancellationToken: Token);
        return nozzle.Id;
    }

    private static async Task<List<(int Id, NozzleId Nozzle)>> RowsOf(TestDatabase database, CisternId cistern) =>
        [.. (await database.Load<Cistern>(cistern, Token))!.Nozzles.Select(static fed => (fed.Id, fed.Nozzle.Id)).OrderBy(static row => row.Item1)];

    private Task<TestDatabase> Start() => TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString));
}
