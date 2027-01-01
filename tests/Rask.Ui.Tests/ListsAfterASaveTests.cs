using Rask.Core;
using Rask.Core.Querying;
using Rask.Testing;
using static UiTests.Companies;

namespace UiTests;

/// <summary>A save leaves a picker's rows old: they are read again as its reader next opens it, and by nobody who doesn't. Counted by what the source was asked.</summary>
public sealed partial class ListsAfterASaveTests : ComponentTest
{
    private readonly Companies _companies = new(200) { Table = typeof(Haulier) };
    private readonly Freight _order = new() { Company = 150 };

    private sealed class Haulier;

    private sealed class Unrelated;

    private static void Save<T>() => QueryChanges.Saved([typeof(T)], QueryChanges.Next(), Clock.Now);

    // What the browser says as the list is opened (rask-hooks/list.ts).
    private static Task Opened(Rendered page) => page.On("[data-rask-list-opens]").Raise("input", "{\"value\":\"1\"}");

    private Rendered Combobox() => Render(() => Ui.Combobox.Bind(() => _order.Company).Items(_companies.Source()));

    [Fact]
    public async Task Rows_saved_to_are_read_again_as_the_list_is_opened_once_and_not_before()
    {
        var page = Combobox();
        Save<Haulier>();
        page.Render();
        var unopened = _companies.Asked.Count;

        await Opened(page);
        await Opened(page);

        Assert.Equal((1, 2), (unopened, _companies.Asked.Count));
    }

    [Fact]
    public async Task With_no_save_of_what_it_reads_opening_it_reads_nothing()
    {
        var page = Combobox();
        Save<Unrelated>();

        await Opened(page);

        Assert.Single(_companies.Asked);
    }

    [Fact]
    public async Task The_new_rows_take_the_place_of_the_old_ones_in_the_same_list()
    {
        var page = Combobox();
        var before = page.Find("[data-rask-list-window]").Attribute("data-rask-list-window")!.Split(' ');
        _companies.Archived.Add(1);
        Save<Haulier>();

        await Opened(page);

        var after = page.Find("[data-rask-list-window]").Attribute("data-rask-list-window")!.Split(' ');
        var rows = page.FindAll("[role=\"option\"]").Select(static row => row.Attribute("data-rask-list-text"));
        Assert.DoesNotContain(NameOf(1), rows);
        Assert.Equal(before[1], after[1]); // the set the browser keeps its place in
    }

    [Fact]
    public async Task While_they_are_read_the_old_ones_stand()
    {
        var page = Combobox();
        Save<Haulier>();
        _companies.Gate = new TaskCompletionSource();

        var opening = Opened(page);
        var standing = page.FindAll("[role=\"option\"]").Count;
        _companies.Gate.SetResult();
        await opening;

        Assert.NotEqual(0, standing);
        Assert.Equal(2, _companies.Asked.Count);
    }
}
