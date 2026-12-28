using Rask.Core;
using Rask.Core.Globalization;
using Rask.Core.Routing;
using Rask.TestSupport;
using Rendered = Rask.Testing.Rendered;

#pragma warning disable RASK014 // the test owns the page it renders; there is no parent to build it

namespace Rask.UiTests.Live;

using static Rask.Markup;

/// <summary>
///     A kit component whose only changed input is a callback: the list was read again, its row is another object at
///     another version, and nothing drawn differs. The next press acts on the row as it was read last.
/// </summary>
public sealed partial class RowActionsRunTheLatestCallbackTests : IDisposable
{
    // An app that configured no languages: with some, a component that writes a text of the catalog reads the reader's
    // and is drawn at every render, which hides what one that keeps its render goes on holding.
    private readonly IDisposable _oneLanguage = RaskCulture.UseInFlow(enabled: false);

    public void Dispose() => _oneLanguage.Dispose();

    private sealed record Supplier(int Id, int Version);

    [Fact]
    public async Task A_row_menus_delete_acts_on_the_row_as_it_was_read_last()
    {
        var supplier = new Supplier(1, 1);
        var deleted = new List<Supplier>();
        var page = Rendered.Render(() =>
        {
            var row = supplier;
            return Ui.Table[Ui.TableRows[Ui.TableRow.Key(row.Id)[Ui.RowActions.Remove(() => deleted.Add(row))]]];
        });

        supplier = new Supplier(1, 2);
        page.Render();
        await page.On("[data-rask-key=\"remove\"][role=\"menuitem\"]").Click();

        Assert.Equal([new Supplier(1, 2)], deleted);
    }

    [Fact]
    public async Task A_row_menus_edit_acts_on_the_row_as_it_was_read_last()
    {
        var supplier = new Supplier(1, 1);
        var edited = new List<Supplier>();
        var page = Rendered.Render(() =>
        {
            var row = supplier;
            return Ui.Table[Ui.TableRows[Ui.TableRow.Key(row.Id)[Ui.RowActions.OnEdit(() => edited.Add(row))]]];
        });

        supplier = new Supplier(1, 2);
        page.Render();
        await page.On("[data-rask-key=\"edit\"][role=\"menuitem\"]").Click();

        Assert.Equal([new Supplier(1, 2)], edited);
    }

    [Fact]
    public void A_delete_no_longer_offered_leaves_the_row_menu()
    {
        var may = true;
        var page = Rendered.Render(() => Ui.Table[Ui.TableRows[Ui.TableRow.Key(1)[
            Ui.RowActions.Edit(new RouteUrl("/suppliers/1/edit")).Remove(may ? () => { } : (Action?)null)
        ]]]);
        var offered = page.Exists("[data-rask-key=\"remove\"]");

        may = false;
        page.Render();

        Assert.True(offered);
        Assert.False(page.Exists("[data-rask-key=\"remove\"]"));
    }

    [Fact]
    public async Task A_sortable_column_with_no_words_of_the_pages_sorts_with_the_callback_of_the_last_render()
    {
        var by = "name";
        var sorted = new List<string>();
        var page = Rendered.Render(() =>
        {
            var now = by;
            return Ui.Table[Ui.TableColumns[Ui.TableColumn.Id("name").Sortable().OnSort(() => sorted.Add(now))]];
        });

        by = "town";
        page.Render();
        await page.On("#name").Click();

        Assert.Equal(["town"], sorted);
    }

    // The wrap around a kit button's callback is one lambda for all of them: what it runs is which callback it is.
    [Fact]
    public async Task A_press_on_a_rows_button_never_runs_another_action_drawn_in_that_row_meanwhile()
    {
        var archive = false;
        var ran = new List<string>();
        using var page = new OlderPage(new StubComponent(() => Ul[Li.Key(1)[
            archive
                ? Ui.Button.OnClick(() => ran.Add("archived"))["Archive"]
                : Ui.Button.OnClick(() => ran.Add("deleted"))["Delete"]
        ]]));

        archive = true;
        page.Rerender();
        var heard = await page.PressedAsync(page.Id("click"));

        Assert.False(heard);
        Assert.Empty(ran);
    }

    [Fact]
    public void A_pagers_links_are_asked_again_when_only_their_function_changed()
    {
        var filter = "open";
        var paginator = new UiPaginator { Page = 1, PerPage = 5, Total = 24 };
        var page = Rendered.Render(() =>
        {
            var now = filter;
            return Ui.Pagination.Paginator(paginator).Href(number => new RouteUrl($"/orders/{now}/{number}"));
        });

        filter = "paid";
        page.Render();

        Assert.True(page.Exists("a[href=\"/orders/paid/2\"]"));
        Assert.False(page.Exists("a[href=\"/orders/open/2\"]"));
    }
}
