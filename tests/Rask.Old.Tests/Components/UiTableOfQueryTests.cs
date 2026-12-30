#pragma warning disable RASK014 // test-defined Component subclasses have no generated factories
using System.Text.RegularExpressions;
using Rask.Core;

namespace Rask.OldTests.Components;

using static Rask.Markup;

/// <summary>
///     <c>Ui.Table.Of(query)</c>: skeleton rows while the query first loads, the query's own rows once it has
///     answered, and the empty row when it found nothing — the headings throughout.
/// </summary>
/// <remarks>
///     What the browser does at a later press (the rows on screen turn into skeleton rows until the answer is on the
///     page) is <c>rask-hooks/skeleton.ts</c>'s, measured frame by frame in <c>TableSkeletonTests</c> (Server E2E).
/// </remarks>
public sealed partial class UiTableOfQueryTests
{
    private static readonly string[] Names = ["Lindsey", "Hanna", "Kianna"];

    [Fact]
    public void A_first_load_shows_the_headings_and_a_skeleton_row_per_row_of_the_page()
    {
        var (query, _) = Pending();

        var html = Invoices(query, total: 40).ToHtml();

        Assert.Contains("data-rask-skeleton=\"loading\"", html, StringComparison.Ordinal);
        Assert.Contains("<thead data-ui-columns>", html, StringComparison.Ordinal);
        Assert.Equal(5, Rows(html));
        Assert.Equal(5 * 3, Regex.Count(html, "data-ui-skeleton-line"));
    }

    [Fact]
    public void A_bleeding_table_drawn_from_a_query_keeps_both_its_marks()
    {
        var (query, _) = Pending();

        var html = Ui.Table.Bleed().Of(query)[Ui.TableColumns[Ui.TableColumn["Name"]], Ui.TableRows].ToHtml();

        Assert.Contains("data-ui-table-bleed", html, StringComparison.Ordinal);
        Assert.Contains("data-rask-skeleton=\"loading\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_first_load_on_the_last_page_shows_only_the_rows_left()
    {
        var (query, _) = Pending();

        var html = Invoices(query, total: 12, page: 3).ToHtml();

        Assert.Equal(2, Rows(html));
    }

    [Fact]
    public async Task An_answered_query_shows_its_own_rows_and_says_it_is_not_loading()
    {
        var (query, answer) = Pending();
        answer.SetResult(Names);
        await Settle(query);

        var html = Invoices(query, total: 40).ToHtml();

        Assert.Contains("data-rask-skeleton=\"\"", html, StringComparison.Ordinal);
        Assert.Equal(3, Rows(html));
        Assert.DoesNotContain("data-ui-skeleton-line", html, StringComparison.Ordinal);
        Assert.Contains(">Hanna</td>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_query_that_found_nothing_says_so_in_one_row_across_every_column()
    {
        var (query, answer) = Pending();
        answer.SetResult([]);
        await Settle(query);

        var html = Invoices(query, total: 0).ToHtml();

        Assert.Contains("<thead data-ui-columns>", html, StringComparison.Ordinal);
        Assert.Equal(1, Rows(html));
        Assert.Matches("<td [^>]*colspan=\"3\"[^>]*><div [^>]*role=\"status\"[^>]*>No results.</div></td>", html);
    }

    [Fact]
    public async Task A_later_load_that_keeps_the_previous_rows_shows_them_and_says_it_is_loading()
    {
        var answers = new Dictionary<int, TaskCompletionSource<string[]>>
        {
            [1] = new(),
            [2] = new(),
        };
        var reader = new TableOfQueryReader(asked => answers[asked].Task);
        var query = reader.Rows;
        _ = query.Data;
        answers[1].SetResult(Names);
        await Settle(query);
        _ = Invoices(query, total: 40).ToHtml();
        reader.Page = 2;
        _ = query.Data;

        var html = Invoices(query, total: 40).ToHtml();

        Assert.Contains("data-rask-skeleton=\"loading\"", html, StringComparison.Ordinal);
        Assert.Contains(">Kianna</td>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-ui-skeleton-line", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rows_that_came_wait_as_skeleton_rows_for_the_other_query_the_table_waits_for()
    {
        var (rows, answer) = Pending();
        answer.SetResult(Names);
        await Settle(rows);
        var columns = new TaskCompletionSource<string[]>();
        var shown = new TableOfQueryReader(_ => columns.Task).Rows;
        _ = shown.Data;

        var html = Ui.Table.Of(rows, shown)[Ui.TableColumns[Ui.TableColumn["Customer"]], Ui.TableRows[Cells(rows)]].ToHtml();

        Assert.Contains("data-rask-skeleton=\"loading\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain(">Hanna</td>", html, StringComparison.Ordinal);
        Assert.Equal(15, Rows(html));
    }

    [Fact]
    public async Task With_every_query_in_the_rows_are_the_first_ones()
    {
        var (rows, answer) = Pending();
        answer.SetResult(Names);
        var columns = new TaskCompletionSource<string[]>();
        var shown = new TableOfQueryReader(_ => columns.Task).Rows;
        var package = new TaskCompletionSource<string[]>();
        var more = new TableOfQueryReader(_ => package.Task).Rows;
        columns.SetResult(["Customer"]);
        package.SetResult([]);
        await Settle(rows);
        await Settle(shown);
        await Settle(more);

        var html = Ui.Table.Of(rows, shown, more)[Ui.TableColumns[Ui.TableColumn["Customer"]], Ui.TableRows[Cells(rows)]].ToHtml();

        Assert.Contains("data-rask-skeleton=\"\"", html, StringComparison.Ordinal);
        Assert.Equal(3, Rows(html));
        Assert.Contains(">Hanna</td>", html, StringComparison.Ordinal);
    }

    private static IEnumerable<global::Rask.Core.Component> Cells(Query<string[]> query) =>
        (query.Data ?? []).Select(name => Ui.TableRow.Key(name)[Ui.TableCell[name]]);

    [Fact]
    public void A_table_without_a_query_carries_no_skeleton_mark()
    {
        var html = Ui.Table[Ui.TableRows[Ui.TableRow[Ui.TableCell["Lindsey"]]]].ToHtml();

        Assert.DoesNotContain("data-rask-skeleton", html, StringComparison.Ordinal);
    }

    private static global::Rask.Core.Component Invoices(Query<string[]> query, int total, int page = 1) =>
        Ui.Table.Of(query).Paginate(Ui.Pagination.Paginator(new UiPaginator { Page = page, PerPage = 5, Total = total }))[
            Ui.TableColumns[Ui.TableColumn["Customer"], Ui.TableColumn["Date"], Ui.TableColumn["Amount"]],
            Ui.TableRows[
                (query.Data ?? []).Select(name => Ui.TableRow.Key(name)[Ui.TableCell[name], Ui.TableCell["Today"], Ui.TableCell["$1"]])
            ]
        ];

    private static int Rows(string html) => Regex.Count(html[html.IndexOf("<tbody", StringComparison.Ordinal)..], "<tr[ >]");

    private static (Query<string[]> Query, TaskCompletionSource<string[]> Answer) Pending()
    {
        var answer = new TaskCompletionSource<string[]>();
        var query = new TableOfQueryReader(_ => answer.Task).Rows;
        _ = query.Data;
        return (query, answer);
    }

    private static async Task Settle<T>(Query<T> query) => await query;
}

/// <summary>Reads a page of rows: a query keyed by the page it reads, as a component's is.</summary>
internal sealed partial class TableOfQueryReader(Func<int, Task<string[]>> read) : global::Rask.Core.Component
{
    public int Page { get; set; } = 1;

    public Query<string[]> Rows => Query(_ => read(Page));

    protected override global::Rask.Core.Component? Render() => null;
}
