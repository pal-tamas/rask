using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Data;
using Rask.Values;
using Rendered = Rask.Testing.Rendered;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>A hydrant's id.</summary>
public readonly partial record struct HydrantId(Guid Value);

/// <summary>A main's id.</summary>
public readonly partial record struct WaterMainId(Guid Value);

/// <summary>A main's name.</summary>
public sealed partial record WaterMainName(string Value) : Text(Value, MaxLength: 40);

/// <summary>A hydrant a main may feed.</summary>
public sealed class Hydrant : Aggregate<HydrantId>
{
    private Hydrant() { }

    /// <summary>Its name.</summary>
    public string Name { get; private set; } = "";

    internal static Hydrant Named(string name) => new() { Name = name };
}

/// <summary>A water main, which feeds one hydrant at least.</summary>
public sealed partial class WaterMain : Aggregate<WaterMainId>
{
    private WaterMain() { }

    /// <summary>Its name.</summary>
    public WaterMainName Name { get; private set; }

    /// <summary>What it feeds.</summary>
    public HasMany<FedHydrant> Hydrants { get; } = [];

    /// <summary>A new main.</summary>
    public static Task<WaterMain> Create(WaterMainName name, IReadOnlyList<HydrantId> hydrants) => Create<WaterMain>(() =>
    {
        var main = new WaterMain();
        main.Update(name, hydrants);
        return main;
    });

    /// <summary>Its name and what it feeds.</summary>
    public void Update(WaterMainName name, IReadOnlyList<HydrantId> hydrants)
    {
        if (hydrants.Count == 0)
        {
            throw UnprocessableContent.Of(Problem.At(hydrants, Rules.Required));
        }

        Name = name;
        Hydrants.RemoveAll(fed => !hydrants.Contains(fed.Hydrant.Id));
        Hydrants.Add(hydrants.Where(id => !Hydrants.Any(fed => fed.Hydrant.Id == id)).Select(FedHydrant.Of));
    }
}

/// <summary>A hydrant a main feeds.</summary>
public sealed class FedHydrant : Entity<int>
{
    /// <summary>The hydrant.</summary>
    public BelongsTo<Hydrant> Hydrant { get; private set; }

    internal static FedHydrant Of(HydrantId hydrant) => new() { Hydrant = hydrant };
}

/// <summary>A new main's form, its hydrants picked as pills bound to the request's own list.</summary>
public sealed partial class WaterMainPage(IReadOnlyList<Ui.Choice<HydrantId>> hydrants) : Component
{
    /// <summary>The request the form is over.</summary>
    internal WaterMain.CreateRequest Model { get; } = new();

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Form.Model(Model).OnSubmit(r => WaterMain.Create(r))[r => [
            Ui.Input.Bind(() => r.Name).Id("name").Label("Name"),
            Ui.Pillbox.Bind(() => r.Hydrants).Id("hydrants").Label("Hydrants").Choices(hydrants),
            Ui.Button.Submit["Save"]
        ]];
}

/// <summary>A ring of hydrants, one at least by its type alone: nothing in its steps says so.</summary>
public sealed partial class HydrantRing : Aggregate<HydrantRingId>
{
    private HydrantRing() { }

    /// <summary>Its name.</summary>
    public WaterMainName Name { get; private set; }

    /// <summary>What it joins.</summary>
    public BelongsToOneOrMany<Hydrant> Hydrants { get; } = [];

    /// <summary>A new ring.</summary>
    public static Task<HydrantRing> Create(WaterMainName name, IReadOnlyList<HydrantId> hydrants) => Create<HydrantRing>(() =>
    {
        var ring = new HydrantRing { Name = name };
        ring.Hydrants.Set(hydrants);
        return ring;
    });
}

/// <summary>A new ring's form.</summary>
public sealed partial class HydrantRingPage(IReadOnlyList<Ui.Choice<HydrantId>> hydrants) : Component
{
    /// <summary>The request the form is over.</summary>
    internal HydrantRing.CreateRequest Model { get; } = new();

    /// <inheritdoc />
    protected override Component? Render() =>
        Ui.Form.Model(Model).OnSubmit(r => HydrantRing.Create(r))[r => [
            Ui.Input.Bind(() => r.Name).Id("name").Label("Name"),
            Ui.Pillbox.Bind(() => r.Hydrants).Id("hydrants").Label("Hydrants").Choices(hydrants),
            Ui.Button.Submit["Save"]
        ]];
}

/// <summary>
///     Pickers that must be filled, each told by the form with nothing written on the control: several rows bound to the ids
///     an entry takes, and one row held without <c>?</c> in a list a page wrote by hand.
/// </summary>
public sealed class RequestPickersTests : IDisposable
{
    private readonly InMemorySqlite _store = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <inheritdoc />
    public void Dispose() => _store.Dispose();

    // That one is wanted is the entry's own rule, asked once it can be run: with no name yet there is nothing to run it on.
    [Fact]
    public async Task An_empty_pillbox_is_said_under_it_once_the_entry_can_be_tried_and_a_pick_is_saved()
    {
        await using var database = await StartAsync();
        var (north, south) = (Hydrant.Named("North"), Hydrant.Named("South"));
        await north.Save(cancellationToken: Token);
        await south.Save(cancellationToken: Token);
        var pageOf = new WaterMainPage([new(north.Id, "North"), new(south.Id, "South")]);
        var page = Rendered.Render(pageOf);

        await page.On("form").Submit();
        var unnamed = Said(page);
        await page.On("#name").Change("High street");
        await page.On("form").Submit();
        var refused = Said(page);
        await HeldList.Switch(page, "South");
        await page.On("form").Submit();

        Assert.Equal(["This field is required."], unnamed);
        Assert.Equal(["This field is required."], refused);
        Assert.Empty(Said(page));
        var saved = await database.Context.Set<WaterMain>().Include(static main => main.Hydrants).SingleAsync(Token);
        Assert.Equal([south.Id], saved.Hydrants.Select(static fed => fed.Hydrant.Id));
    }

    // The list's type says one is wanted, so the first submit does, beside the name.
    [Fact]
    public async Task A_list_that_holds_one_at_least_is_said_at_the_first_submit_with_the_other_fields()
    {
        await using var database = await StartAsync();
        var north = Hydrant.Named("North");
        await north.Save(cancellationToken: Token);
        var page = Rendered.Render(new HydrantRingPage([new(north.Id, "North")]));

        var marked = page.FindAll("[aria-required=\"true\"]").Count;
        await page.On("form").Submit();
        var first = Said(page);
        await page.On("#name").Change("Old town");
        await HeldList.Switch(page, "North");
        await page.On("form").Submit();

        Assert.Equal(["This field is required.", "This field is required."], first);
        Assert.Equal(2, marked);
        Assert.Empty(Said(page));
        var saved = await database.Context.Set<HydrantRing>().Include(static ring => ring.Hydrants).SingleAsync(Token);
        Assert.Equal(north.Id, Assert.Single(saved.Hydrants).Id);
    }

    // `Shelves[1]` is no control of the form's: the list is, and says it.
    [Fact]
    public async Task An_id_deleted_since_it_was_picked_is_said_under_the_pillbox()
    {
        await using var database = await StartAsync();
        var gone = HydrantId.Create();
        var pageOf = new WaterMainPage([new(gone, "Gone")]);
        var page = Rendered.Render(pageOf);

        await page.On("#name").Change("High street");
        await HeldList.Switch(page, "Gone");
        await page.On("form").Submit();

        Assert.Equal(["No such hydrant."], Said(page));
        Assert.Equal(0, await database.Context.Set<WaterMain>().CountAsync(Token));
    }

    [Fact]
    public async Task A_picker_in_a_row_of_a_hand_written_form_is_required_by_its_type_alone()
    {
        var rows = new List<Fed> { new(), new() };
        var form = new Feeding(rows);
        var saves = 0;
        var hydrant = HydrantId.Create();
        var page = Rendered.Render(() => Ui.Form.Model(form).OnSubmit(_ => { saves++; return Task.CompletedTask; })[r => [
            .. r.Rows.Select((row, i) => Div.Key(i).Id("row-" + i)[
                Ui.Select.Key("hydrant-" + i).Bind(() => row.Hydrant).Choices([new Ui.Choice<HydrantId>(hydrant, "North")]).Label("Hydrant")]),
            Ui.Button.Submit["Save"]
        ]]);

        var asOpened = Said(page);
        await page.On("form").Submit();
        var refused = Said(page);
        await HeldList.PickIn(page, "#row-0", "North");
        await HeldList.PickIn(page, "#row-1", "North");
        await page.On("form").Submit();

        Assert.Empty(asOpened);
        Assert.Equal(["This field is required.", "This field is required."], refused);
        Assert.Contains("aria-required=\"true\"", page.Html, StringComparison.Ordinal);
        Assert.All(rows, row => Assert.Equal(hydrant, row.Hydrant));
        Assert.Equal(1, saves);
    }

    private sealed record Feeding(List<Fed> Rows);

    private sealed class Fed
    {
        public HydrantId Hydrant { get; set; }
    }

    private static string[] Said(Rendered page) =>
        [.. page.FindAll("[data-ui-error]").Select(static error => error.TextContent.Trim()).Where(static text => text.Length > 0)];

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Token);
}
