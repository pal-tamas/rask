using Rask.Core;
using Rask.TestSupport;

#pragma warning disable RASK014 // the test owns the root it re-renders; there is no parent to build it

namespace Rask.OldTests.Live;

using static Rask.Markup;

/// <summary>A list renamed and sorted anew: every row's button, menu and actions run for the record it was drawn for, pressed on the new page or on the one before it.</summary>
public sealed partial class RowsThatChangedPlacesTests
{
    private static readonly Dictionary<string, Func<string, Action<string>, Component>> Every = new(StringComparer.Ordinal)
    {
        ["RowActions' delete"] = static (name, did) => Ui.RowActions.Remove(() => did(name), "Delete", "Delete " + name + "?"),
        ["RowActions' edit"] = static (name, did) => Ui.RowActions.OnEdit(() => did(name)),
        ["RowActions, keyed"] = static (name, did) => Ui.RowActions.Key(name).Remove(() => did(name)),
        ["MenuItem"] = static (name, did) => Ui.Menu[Ui.MenuItem.OnClick(() => did(name))["Delete"]],
        ["MenuItem that asks"] = static (name, did) => Ui.Menu[Ui.MenuItem.OnClick(() => did(name)).Confirm("Delete " + name + "?")["Delete"]],
        ["Dropdown"] = static (name, did) => Ui.Dropdown[Ui.Button["More"], Ui.Menu[Ui.MenuItem.OnClick(() => did(name))["Delete"]]],
        ["Button"] = static (name, did) => Ui.Button.OnClick(() => did(name))["Delete"],
        ["Button that asks"] = static (name, did) => Ui.Button.OnClick(() => did(name)).Confirm("Delete " + name + "?")["Delete"],
        ["Button, keyed"] = static (name, did) => Ui.Button.Key(name).OnClick(() => did(name))["Delete"],
    };

    public static TheoryData<string> Kinds => [.. Every.Keys];

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task A_press_on_the_page_before_runs_for_the_row_it_was_made_on(string kind)
    {
        string[] first = ["Ann", "Bob", "Cid"];
        foreach (var then in new string[][] { ["Bob", "Ann", "Cid"], ["Cid", "Bob", "Ann"], ["Dan", "Ann", "Cid", "Bob"], ["Cid", "Ann"] })
        {
            foreach (var pressed in first)
            {
                var (names, did) = (first, new List<string>());
                using var page = new OlderPage(new StubComponent(() => Table[Tbody[names.Select(name => (Component)Tr.Key(name)[Td[Every[kind](name, did.Add)]])]]));
                var id = page.Ids("click")[Array.IndexOf(first, pressed)];
                names = then;
                page.Rerender();

                await page.PressedAsync(id);

                Assert.Equal(then.Contains(pressed) ? [pressed] : [], did);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public async Task A_press_on_the_new_page_runs_for_the_row_it_stands_in(string kind)
    {
        string[] names = ["Ann", "Bob", "Cid"];
        var did = new List<string>();
        var page = Testing.Rendered.Render(() => Table[Tbody[names.Select(name => (Component)Tr.Key(name).Class("row-" + name)[Td[Every[kind](name, did.Add)]])]]);

        foreach (var then in new string[][] { ["Bob", "Ann", "Cid"], ["Cid", "Bob", "Ann"], ["Dan", "Ann", "Cid", "Bob"], ["Cid", "Ann"] })
        {
            names = then;
            page.Render();
            foreach (var name in then)
            {
                did.Clear();
                await page.Invoke(page.Find($".row-{name} [data-rask-on-click]").Attribute("data-rask-on-click")!);
                Assert.Equal([name], did);
            }
        }
    }
}
