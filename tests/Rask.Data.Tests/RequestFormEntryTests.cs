#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using Microsoft.EntityFrameworkCore;
using Rask.Core.Forms;
using Rask.Wire;

namespace Rask.Data.Tests;

using static Rask.Markup;

// The request of an operation that takes rows for its HasMany and value objects of several values, as its form holds it: read
// from what is stored, each row and each member a field, refused under its place, and saved through the entry.
public sealed class RequestFormEntryTests : IDisposable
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

        // The trucks are a HasMany with no InOrder, so no order is promised: each is found by its plate.
        var input = await Convoy.LineRequest.Of(convoy.Id, Token);
        var read = input.Trucks.Select(static t => (t.Plate, t.Load)).OrderBy(static t => t.Plate).ToList();
        input.Trucks.RemoveAll(static t => t.Plate == "AAA-111");
        input.Trucks.Single(static t => t.Plate == "BBB-222").Load = 25;
        input.Trucks.Add(new() { Plate = "CCC-333", Load = 5 });
        await Convoy.Line(convoy.Id, input, Token);
        var stored = (await database.Load<Convoy>(convoy.Id, Token))!;

        Assert.Equal([("AAA-111", 10m), ("BBB-222", 20m)], read);
        Assert.Equal([("BBB-222", 25m), ("CCC-333", 5m)], stored.Trucks.Select(static t => (t.Plate, t.Load)).OrderBy(static t => t.Plate));
        Assert.Equal(convoy.Trucks.Single(static t => t.Plate == "BBB-222").Id, stored.Trucks.Single(static t => t.Plate == "BBB-222").Id);
    }

    [Fact]
    public async Task A_rows_field_left_empty_is_required_under_its_place()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync(new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)));
        var input = await Convoy.LineRequest.Of(convoy.Id, Token);

        input.Trucks.Add(new() { Plate = "CCC-333" });
        input.Trucks[0].Load = 0.5m;
        var failures = await StoreRules<Convoy.LineRequest>(input);

        Assert.Contains("Trucks[0].Load", Fields(failures));
        Assert.Contains("Trucks[1].Load", Fields(failures));
    }

    // TA, 2026-12-28: a row added and deleted again kept its "required", and no save went through, with nothing to read.
    [Fact]
    public async Task A_row_added_to_a_form_and_removed_again_does_not_refuse_its_save()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync(new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)));
        var page = Rask.Testing.Rendered.Render(new LineForm(convoy.Id));
        await page.Settled();
        await page.Click("Add");
        await page.On("form").Submit("""{"form":{}}""");
        var refused = page.Html;
        await page.Click("Remove 1");
        await page.On("#load-0").Change("12");

        await page.On("form").Submit("""{"form":{}}""");

        Assert.Contains(Rules.Required, refused, StringComparison.Ordinal);
        Assert.Equal([12m], (await database.Load<Convoy>(convoy.Id, Token))!.Trucks.Select(static t => t.Load));
    }

    [Fact]
    public async Task A_saved_form_holds_what_it_saved_so_a_second_save_adds_its_new_row_no_second_time()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync(new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)));
        var page = Rask.Testing.Rendered.Render(new LineForm(convoy.Id));
        await page.Settled();
        await page.Click("Add");
        await page.On("#plate-1").Change("BBB-222");
        await page.On("#load-1").Change("5");

        await page.On("form").Submit();
        await page.Settled();
        await page.On("#load-1").Change("6");
        await page.On("form").Submit();

        Assert.Equal([10m, 6m], (await database.Load<Convoy>(convoy.Id, Token))!.Trucks.Select(static t => t.Load));
    }

    // The convoy's trucks as rows to add and remove.
    private sealed class LineForm(Guid id) : Rask.Core.Component
    {
        private Rask.Core.Query<Convoy.LineRequest> Request => Query(() => Convoy.LineRequest.Of(id));

        protected override Rask.Core.Component? Render() =>
            Form.Model(Request).OnSubmit(r => Convoy.Line(id, r))[r => [
                Div[r.Trucks.Select((t, at) => Div.Key(t)[
                    Input.Bind(() => t.Plate).Id($"plate-{at}"), Input.Bind(() => t.Load).Id($"load-{at}"),
                    Button.Type(Rask.Core.ButtonType.Button).OnClick(() => r.Trucks.Remove(t))[$"Remove {at}"]])],
                Button.Type(Rask.Core.ButtonType.Button).OnClick(() => r.Trucks.Add(new()))["Add"]]];
    }

    [Fact]
    public async Task What_the_operation_and_the_childs_own_rules_refuse_is_told_under_the_row()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync(new ConvoyTruckSpec(null, "AAA-111", ConvoyLoad.Create(10)));
        var input = await Convoy.LineRequest.Of(convoy.Id, Token);

        input.Trucks.Add(new() { Plate = Convoy.Banned, Load = 3 });
        var banned = await StoreRules<Convoy.LineRequest>(input);
        input.Trucks[1].Plate = "LONGER-THAN-8";
        var tooLong = await StoreRules<Convoy.LineRequest>(input);

        Assert.Equal(["Trucks[1].Plate"], Fields(banned));
        Assert.Equal(["Trucks[1].Plate"], Fields(tooLong));
    }

    [Fact]
    public async Task A_plain_parameter_is_read_off_the_one_value_value_object_of_its_name_and_a_value_object_off_the_plain_value()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        await Convoy.Charge(convoy.Id, new RowVersion(1), 12.5m, ConvoyToll.Create(3m), Token);

        var input = await Convoy.ChargeRequest.Of(convoy.Id, Token);

        Assert.Equal((12.5m, 3m), (input.Toll, input.Fee));
    }

    [Fact]
    public async Task A_plain_parameter_whose_value_object_holds_nothing_is_read_empty()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();

        var input = await Convoy.ChargeRequest.Of(convoy.Id, Token);

        Assert.Equal((null, null), (input.Toll, input.Fee));
    }

    [Fact]
    public async Task A_value_object_of_several_values_is_read_into_its_group_and_refused_under_its_member()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        await Convoy.Open(convoy.Id, new RowVersion(1), RigOpening.Create(new DateOnly(2026, 3, 1), 7.5m), Token);

        var input = await Convoy.OpenRequest.Of(convoy.Id, Token);
        var read = (input.Opening.Date, input.Opening.Quantity);
        input.Opening.Date = null;
        var refused = await StoreRules<Convoy.OpenRequest>(input);

        Assert.Equal((new DateOnly(2026, 3, 1), 7.5m), read);
        Assert.Equal(["Opening.Quantity"], Fields(refused));
    }

    [Fact]
    public async Task A_value_object_that_may_be_absent_is_cleared_by_leaving_its_group_empty()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        await Convoy.Plan(convoy.Id, new RowVersion(1), ConvoyWindow.Create(new DateOnly(2026, 3, 1), 3), Token);

        var input = await Convoy.PlanRequest.Of(convoy.Id, Token);
        var read = (input.Window.From, input.Window.Days);
        input.Window = null;
        await Convoy.Plan(convoy.Id, input, Token);

        Assert.Equal((new DateOnly(2026, 3, 1), 3), read);
        Assert.Null((await database.Load<Convoy>(convoy.Id, Token))!.Window);
    }

    [Fact]
    public async Task A_value_object_that_may_be_absent_but_is_partly_given_says_what_it_lacks_and_what_its_rules_refuse()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        var input = await Convoy.PlanRequest.Of(convoy.Id, Token);

        input.Window.Days = 0;
        var lacking = await StoreRules<Convoy.PlanRequest>(input);
        input.Window.From = new DateOnly(2026, 3, 1);
        var refused = await StoreRules<Convoy.PlanRequest>(input);

        Assert.Equal(["Window.From"], Fields(lacking));
        Assert.Equal(["Window.Days"], Fields(refused));
    }

    [Fact]
    public async Task A_range_is_refused_under_its_end_and_a_missing_end_as_required()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();
        var input = await Convoy.MeasureRequest.Of(convoy.Id, Token);

        input.Km.Start = 20;
        var backwards = await StoreRules<Convoy.MeasureRequest>(input);
        input.Km = new() { Start = 20 };
        var missing = await StoreRules<Convoy.MeasureRequest>(input);

        Assert.Equal(["Km.End"], Fields(backwards));
        Assert.Equal(["Km.End"], Fields(missing));
        Assert.Equal(Rules.Required, Assert.Single(missing).Message);
    }

    [Fact]
    public async Task A_parameter_nothing_prefills_starts_from_its_declared_default_and_a_null_default_starts_empty()
    {
        await using var database = await StartDatabaseAsync();
        var convoy = await StoredAsync();

        var input = await Convoy.RestRequest.Of(convoy.Id, Token);

        Assert.Equal(2, input.Days);
        Assert.Null(input.From);
    }

    private static async Task<IReadOnlyList<FieldFailure>> StoreRules<TInput>(TInput input) where TInput : class =>
        await RaskValidation.ResolveStoreRules(typeof(TInput), null)!.Check(input, null, Token);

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
