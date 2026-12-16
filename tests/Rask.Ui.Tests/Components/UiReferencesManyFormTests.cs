using Microsoft.EntityFrameworkCore;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Data;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>A berth's id, typed as an app's are.</summary>
public readonly partial record struct UiBerthId(int Value);

/// <summary>A berth a roster can put its crew on.</summary>
public sealed partial class UiBerth : Aggregate<UiBerthId>
{
    private UiBerth() { }

    /// <summary>The berth's name.</summary>
    public string Name { get; private set; } = "";

    public static Task<UiBerth> Create(CreateRequest r) => Create<UiBerth>(r);
}

/// <summary>A roster holding the berths it covers as a set of their ids.</summary>
public sealed partial class UiRoster : Aggregate<int>
{
    private UiRoster() { }

    /// <summary>The roster's name.</summary>
    public string Name { get; private set; } = "";

    /// <summary>The berths it covers.</summary>
    public ReferencesMany<UiBerth> Berths { get; } = [];

    public static Task<UiRoster> Create(CreateRequest r) => Create<UiRoster>(r);

    public void Update(UpdateRequest r) => base.Update(r);
}

/// <summary>The roster list, its editor's form picking the berths in a multiple select.</summary>
[Route("/ui-references-many/rosters")]
public sealed partial class ReferencesManyRostersPage : Component
{
    /// <summary>The berths the select offers, as the test stored them.</summary>
    public static IReadOnlyList<(UiBerthId Id, string Name)> Offered { get; set; } = [];

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            UiRoster.Editor()[f => [
                Input.Bind(() => f.Name).Id("name"),
                Div.Id("berths")[
                    Ui.Select.Bind(() => f.Berths).Listbox.Multiple()[
                        Offered.Select(berth => Ui.SelectOption.Key(berth.Name).Value(berth.Id)[berth.Name])
                    ]
                ],
            ]]
        ];
}

/// <summary>
///     A <c>ReferencesMany</c> through its generated form: the form holds the set as the list of the target's typed ids, a
///     multiple select binds it, and the save writes what was picked — a new roster's whole set, a stored one's difference.
/// </summary>
[Collection(AggregateEditorCollection.Name)]
public sealed class UiReferencesManyFormTests : IDisposable
{
    private const string List = "/ui-references-many/rosters";

    private readonly InMemorySqlite _store = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        ReferencesManyRostersPage.Offered = [];
        _store.Dispose();
    }

    [Fact]
    public async Task A_new_roster_saves_the_berths_picked_in_the_multiple_select()
    {
        await using var database = await StartAsync();
        var (north, _, east) = await BerthsAsync();
        var page = Rendered.Visit(List + "/new");

        await page.On("#name").Change("Night watch");
        await HeldList.PickAll(page, "North", "East");
        await page.On("form").Submit();

        Assert.Equal([north, east], await HeldAsync(database, "Night watch"));
    }

    [Fact]
    public async Task A_stored_roster_shows_its_berths_picked_and_saves_what_is_switched()
    {
        await using var database = await StartAsync();
        var (north, south, east) = await BerthsAsync();
        var roster = await UiRoster.Create("Day watch", berths: [north, south], cancellationToken: Ct);
        var page = Rendered.Visit($"{List}/{roster.Id}/edit");

        var shown = page.FindAll("#berths [data-ui-option][data-selected]").Select(static row => row.TextContent.Trim()).ToList();
        await HeldList.Switch(page, "South");
        await HeldList.Switch(page, "East");
        await page.On("form").Submit();

        Assert.Equal(["North", "South"], shown);
        Assert.Equal([north, east], await HeldAsync(database, "Day watch"));
    }

    private Task<TestDatabase> StartAsync() =>
        TestDatabase.Start(o => o.UseSqlite(_store.ConnectionString), cancellationToken: Ct);

    private static async Task<(UiBerthId North, UiBerthId South, UiBerthId East)> BerthsAsync()
    {
        var north = (await UiBerth.Create("North", Ct)).Id;
        var south = (await UiBerth.Create("South", Ct)).Id;
        var east = (await UiBerth.Create("East", Ct)).Id;
        ReferencesManyRostersPage.Offered = [(north, "North"), (south, "South"), (east, "East")];
        return (north, south, east);
    }

    private static async Task<List<UiBerthId>> HeldAsync(TestDatabase database, string name)
    {
        database.Context.ChangeTracker.Clear();
        var roster = await database.Context.Set<UiRoster>().Include("__BerthsRows").SingleAsync(r => r.Name == name, Ct);
        return [.. roster.Berths.Select(static held => (UiBerthId)held.Key!).OrderBy(static id => id.Value)];
    }
}
