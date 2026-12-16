using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;
using Rask.Wire;

namespace Rask.Data.Tests;

// The generated request of an operation that takes rows for its HasMany and value objects of several values: read from
// what is stored, each row and each member its own, refused under its place, and saved through the entry.
public sealed class RequestMembersTests : IDisposable
{
    private readonly InMemorySqlite _sqlite = new();
    private readonly ManualClock _clock = new(new DateTimeOffset(2026, 11, 24, 9, 0, 0, TimeSpan.Zero));

    public void Dispose() => _sqlite.Dispose();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_row_list_is_read_a_row_per_child_and_saved_as_the_children_it_now_lists()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync(new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)), new ConvoyTruckSpec(null, "BBB-222", ConvoyLoad.Create(20)));
        var request = await Convoy.LineRequest.Of(convoy.Id, Token);

        // The trucks are a HasMany with no InOrder, so no order is promised: each is found by its plate.
        var read = request.Trucks.Select(static t => (t.Plate, t.Load)).OrderBy(static t => t.Plate).ToList();
        request.Trucks.RemoveAll(static t => t.Plate == "AAA-111");
        request.Trucks.Single(static t => t.Plate == "BBB-222").Load = 25;
        request.Trucks.Add(new() { Plate = "CCC-333", Load = 5 });
        await Convoy.Line(convoy.Id, request, Token);
        var stored = (await database.Load<Convoy>(convoy.Id, Token))!;

        Assert.Equal([("AAA-111", 10m), ("BBB-222", 20m)], read);
        Assert.Equal([("BBB-222", 25m), ("CCC-333", 5m)], stored.Trucks.Select(static t => (t.Plate, t.Load)).OrderBy(static t => t.Plate));
        Assert.Equal(convoy.Trucks.Single(static t => t.Plate == "BBB-222").Id, stored.Trucks.Single(static t => t.Plate == "BBB-222").Id);
    }

    [Fact]
    public async Task A_rows_member_left_unset_is_required_under_its_place()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync(new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)));
        var request = await Convoy.LineRequest.Of(convoy.Id, Token);

        request.Trucks.Add(new() { Plate = "CCC-333" });
        request.Trucks[0].Load = 0.5m;
        var failures = await StoreRules(request);

        Assert.Contains("Trucks[0].Load", Fields(failures));
        Assert.Contains("Trucks[1].Load", Fields(failures));
    }

    [Fact]
    public async Task What_the_operation_and_the_childs_own_rules_refuse_is_told_under_the_row()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync(new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)));
        var request = await Convoy.LineRequest.Of(convoy.Id, Token);

        request.Trucks.Add(new() { Plate = Convoy.Banned, Load = 3 });
        var banned = await StoreRules(request);
        request.Trucks[1].Plate = "LONGER-THAN-8";
        var tooLong = await StoreRules(request);

        Assert.Equal(["Trucks[1].Plate"], Fields(banned));
        Assert.Equal(["Trucks[1].Plate"], Fields(tooLong));
    }

    [Fact]
    public async Task A_plain_parameter_is_read_off_the_one_value_value_object_of_its_name_and_a_value_object_off_the_plain_value()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        await Convoy.Charge(convoy.Id, new RowVersion(1), 12.5m, ConvoyToll.Create(3m), Token);

        var request = await Convoy.ChargeRequest.Of(convoy.Id, Token);

        Assert.Equal((12.5m, 3m), (request.Toll, request.Fee));
    }

    [Fact]
    public async Task A_plain_parameter_whose_value_object_holds_nothing_is_read_empty()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();

        var request = await Convoy.ChargeRequest.Of(convoy.Id, Token);

        Assert.Equal((null, null), (request.Toll, request.Fee));
    }

    [Fact]
    public async Task A_value_object_of_several_values_is_read_into_its_group_and_refused_under_its_member()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        await Convoy.Open(convoy.Id, new RowVersion(1), RigOpening.Create(new DateOnly(2026, 3, 1), 7.5m), Token);

        var request = await Convoy.OpenRequest.Of(convoy.Id, Token);
        var read = (request.Opening.Date, request.Opening.Quantity);
        request.Opening.Date = null;
        var refused = await StoreRules(request);

        Assert.Equal((new DateOnly(2026, 3, 1), 7.5m), read);
        Assert.Equal(["Opening.Quantity"], Fields(refused));
    }

    [Fact]
    public async Task A_value_object_that_may_be_absent_is_cleared_by_leaving_its_group_empty()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        await Convoy.Plan(convoy.Id, new RowVersion(1), ConvoyWindow.Create(new DateOnly(2026, 3, 1), 3), Token);

        var request = await Convoy.PlanRequest.Of(convoy.Id, Token);
        var read = (request.Window.From, request.Window.Days);
        request.Window = new();
        await Convoy.Plan(convoy.Id, request, Token);

        Assert.Equal((new DateOnly(2026, 3, 1), (int?)3), read);
        Assert.Null((await database.Load<Convoy>(convoy.Id, Token))!.Window);
    }

    [Fact]
    public async Task A_value_object_that_may_be_absent_but_is_partly_given_says_what_it_lacks_and_what_its_rules_refuse()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        var request = await Convoy.PlanRequest.Of(convoy.Id, Token);

        request.Window.Days = 0;
        var lacking = await StoreRules(request);
        request.Window.From = new DateOnly(2026, 3, 1);
        var refused = await StoreRules(request);

        Assert.Equal(["Window.From"], Fields(lacking));
        Assert.Equal(["Window.Days"], Fields(refused));
    }

    [Fact]
    public async Task A_range_is_refused_under_its_end_and_a_missing_end_as_required()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        var request = await Convoy.MeasureRequest.Of(convoy.Id, Token);

        request.Km.Start = 20;
        var backwards = await StoreRules(request);
        request.Km = new() { Start = 20 };
        var missing = await StoreRules(request);

        Assert.Equal(["Km.End"], Fields(backwards));
        Assert.Equal(["Km.End"], Fields(missing));
        Assert.Equal(Rules.Required, Assert.Single(missing).Message);
    }

    [Fact]
    public async Task A_parameter_nothing_prefills_starts_from_its_declared_default_and_a_null_default_starts_empty()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();

        var request = await Convoy.RestRequest.Of(convoy.Id, Token);

        Assert.Equal(2, request.Days);
        Assert.Null(request.From);
    }

    // The request's rules, as a form asks them as each field is left: its members made, then the operation tried.
    private static async Task<IReadOnlyList<FieldFailure>> StoreRules<TRequest>(TRequest request) where TRequest : class =>
        await RaskValidation.ResolveStoreRules(typeof(TRequest), null)!.Check(request, null, Token);

    private static List<string> Fields(IReadOnlyList<FieldFailure> failures) => [.. failures.SelectMany(static f => f.Fields)];

    private static async Task<Convoy> StoredAsync(params ConvoyTruckSpec[] trucks)
    {
        var convoy = Convoy.Assembled("North", trucks);
        await convoy.Save(cancellationToken: Token);
        return convoy;
    }

    private Task<TestDatabase> StartDatabaseAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_sqlite.ConnectionString), _clock);
}
