using Rask.Testing;

namespace Rask.UiTests.Components;

using static Rask.UiTests.Markup;

/// <summary>
///     <see cref="UiTable" /> and its parts: the elements they render, where a call site's attributes land,
///     and what each prop writes.
/// </summary>
/// <remarks>
///     How it LOOKS is <c>Flux/Parity/TableParity</c>'s, measured against Flux's own page. These hold the
///     markup contract a stylesheet cannot see.
/// </remarks>
public partial class UiTableTests
{
    private static global::Rask.Core.Component Orders() =>
        Ui.Table[
            Ui.TableColumns[Ui.TableColumn["Customer"], Ui.TableColumn["Amount"]],
            Ui.TableRows[Ui.TableRow[Ui.TableCell["Lindsey"], Ui.TableCell["$49.00"]]]
        ];

    [Fact]
    public void A_table_is_a_box_holding_a_scroll_area_holding_the_table()
    {
        var html = Orders().ToHtml();

        Assert.StartsWith("<div class=\"flex flex-col *:data-ui-pagination:shrink-0\"><div class=\"relative block overflow-auto\" data-rask-reveal-focus=\"\"><table ", html, StringComparison.Ordinal);
        Assert.EndsWith("</table></div></div>", html, StringComparison.Ordinal);
    }

    // An owner-approved departure from Flux (2026-10-14): Flux's frame is static, so a checkbox's hidden input or a
    // hidden heading in a cell escapes it and the whole page scrolls sideways on a phone.
    [Fact]
    public void The_scroll_area_holds_what_its_cells_place_absolutely()
    {
        var html = Ui.Table[
            Ui.TableColumns[Ui.TableColumn[Span.Class("sr-only")["Actions"]]],
            Ui.TableRows[Ui.TableRow[Ui.TableCell[Ui.Checkbox.Label("Pick")]]]
        ].ToHtml();

        Assert.Contains("<div class=\"relative block overflow-auto\" data-rask-reveal-focus=\"\"><table ", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_part_is_its_table_element_and_carries_its_marker()
    {
        var html = Orders().ToHtml();

        Assert.Contains("<table class=\"", html, StringComparison.Ordinal);
        Assert.Matches("<table [^>]*data-ui-table", html);
        Assert.Matches("<thead data-ui-columns><tr><th [^>]*data-ui-column", html);
        Assert.Matches("<tbody data-ui-rows><tr data-ui-row><td [^>]*data-ui-cell", html);
    }

    [Fact]
    public void A_heading_wraps_its_label_and_a_cell_does_not()
    {
        var html = Orders().ToHtml();

        Assert.Contains(@"<div class=""flex in-[.group\/center-align]:justify-center in-[.group\/end-align]:justify-end"">Customer</div></th>", html, StringComparison.Ordinal);
        Assert.Contains(">Lindsey</td>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Element_steps_land_on_the_table_and_the_box_takes_its_own_classes()
    {
        var html = Ui.Table.Id("orders").Class("mb-0").Data("testid", "orders").Aria(("label", "Orders")).ContainerClass("max-h-80").ToHtml();

        var box = html[..html.IndexOf("<div class=\"relative block overflow-auto\"", StringComparison.Ordinal)];
        var table = html[html.IndexOf("<table", StringComparison.Ordinal)..];

        Assert.Equal("<div class=\"flex flex-col *:data-ui-pagination:shrink-0 max-h-80\">", box);
        Assert.StartsWith("<table id=\"orders\" class=\"", table, StringComparison.Ordinal);
        Assert.Matches(" mb-0\" data-ui-table data-testid=\"orders\" aria-label=\"Orders\">", table);
    }

    [Fact]
    public void Element_steps_reach_every_part()
    {
        var html = Ui.Table[
            Ui.TableColumns.Id("head")[Ui.TableColumn.Id("col").Class("w-40")["Customer"]],
            Ui.TableRows.Id("body")[Ui.TableRow.Id("row")[Ui.TableCell.Id("cell").Class("py-0")["Lindsey"]]]
        ].ToHtml();

        Assert.Contains("<thead id=\"head\" ", html, StringComparison.Ordinal);
        Assert.Contains("<th id=\"col\" class=\"w-40\"", html, StringComparison.Ordinal);
        Assert.Contains("<tbody id=\"body\" ", html, StringComparison.Ordinal);
        Assert.Contains("<tr id=\"row\" ", html, StringComparison.Ordinal);
        Assert.Contains("<td id=\"cell\" class=\"py-0\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cell_writes_no_padding_of_its_own_so_its_padding_class_is_the_only_one()
    {
        var html = Ui.TableCell.Class("py-0").ToHtml();

        Assert.Equal("<td class=\"py-0\" data-ui-cell></td>", html);
    }

    [Fact]
    public void A_bleeding_table_marks_its_box_and_pulls_it_out_by_the_gutter()
    {
        var plain = Ui.Table.ToHtml();

        var bleeding = Ui.Table.Bleed().ToHtml();

        Assert.DoesNotContain("data-ui-table-bleed", plain, StringComparison.Ordinal);
        Assert.Matches("^<div class=\"flex flex-col \\*:data-ui-pagination:shrink-0 -mx-\\[var\\(--ui-bleed,1.5rem\\)\\][^\"]*\" data-ui-table-bleed=\"\">", bleeding);
    }

    [Fact]
    public void A_bleeding_table_moves_its_edge_columns_itself_so_no_cell_carries_a_bleed_rule()
    {
        var row = Ui.TableRow[Ui.TableCell["A"], Ui.TableCell["B"]];

        var plain = Ui.Table[Ui.TableRows[row]].ToHtml();
        var bleeding = Ui.Table.Bleed()[Ui.TableRows[row]].ToHtml();

        Assert.DoesNotContain("--ui-bleed", plain, StringComparison.Ordinal);
        Assert.EndsWith(
            " [&_[data-ui-column]:first-child]:ps-[var(--ui-bleed,1.5rem)] [&_[data-ui-cell]:first-child]:ps-[var(--ui-bleed,1.5rem)] "
            + "[&_[data-ui-column]:last-child]:pe-[var(--ui-bleed,1.5rem)] [&_[data-ui-cell]:last-child]:pe-[var(--ui-bleed,1.5rem)]",
            Classes(bleeding, "<table "),
            StringComparison.Ordinal);
        Assert.DoesNotMatch("<td class=\"[^\"]*bleed", bleeding);
    }

    // The owner, 2026-11-02: what every cell and heading shares is the kit sheet's, once (ui.css), not each cell's.
    [Fact]
    public void A_plain_cell_writes_no_class_its_look_is_the_sheets()
    {
        var html = Ui.TableCell["$49.00"].ToHtml();

        Assert.Equal("<td data-ui-cell>$49.00</td>", html);
    }

    // TA's fold-out rows wrote `.Attributes(("colspan", "3"))` in seven places (#1283).
    [Fact]
    public void ColSpan_writes_the_cells_colspan_after_its_global_attributes_as_a_td_does()
    {
        var cell = Ui.TableCell.ColSpan(3).Class("bg-zinc-50").Cut("Pistol 2")["Hoses and meters"];

        var html = cell.ToHtml();

        Assert.Equal("<td class=\"truncate bg-zinc-50\" title=\"Pistol 2\" data-ui-cell colspan=\"3\">Hoses and meters</td>", html);
    }

    [Fact]
    public void A_folded_out_row_spans_the_columns_of_the_row_above_it()
    {
        var rows = Ui.TableRows[
            Ui.TableRow.Key("pump-1")[Ui.TableCell["Pump 1"], Ui.TableCell["Diesel"], Ui.TableCell.End["49 l"]],
            Ui.TableRow.Key("pump-1-detail")[Ui.TableCell.ColSpan(3)["Pistol 1, Pistol 2"]]
        ];

        var html = rows.ToHtml();

        Assert.Contains("<tr data-ui-row data-rask-key=\"pump-1-detail\"><td data-ui-cell colspan=\"3\">Pistol 1, Pistol 2</td></tr>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plain_heading_writes_no_class_its_look_is_the_sheets()
    {
        var html = Ui.TableColumn["Customer"].ToHtml();

        Assert.StartsWith("<th data-ui-column><div class=", html, StringComparison.Ordinal);
    }

    // Eszaf's list of 9,730 rows of thirteen cells was 31.6 MB when every cell wrote Flux's ~200-character list (2,962 a row).
    [Fact]
    public void A_row_of_thirteen_plain_cells_writes_no_class_and_stays_under_six_hundred_characters()
    {
        var html = Ui.TableRow[Enumerable.Range(0, 13).Select(i => Ui.TableCell.Key(i)["x"])].ToHtml();

        Assert.DoesNotContain("class=", html, StringComparison.Ordinal);
        Assert.InRange(html.Length, 1, 599);
    }

    [Fact]
    public void A_table_writes_Fluxs_class_list_as_Flux_writes_it()
    {
        var html = Ui.Table.ToHtml();

        var classes = Classes(html, "<table ");

        Assert.Equal(
            "[:where(&)]:min-w-full table-fixed border-separate border-spacing-0 isolate text-zinc-800 whitespace-nowrap "
            + "[&_dialog]:whitespace-normal [&_[popover]]:whitespace-normal",
            classes);
    }

    [Fact]
    public void A_call_sites_class_follows_the_kits_list_whole()
    {
        var plain = Classes(Ui.TableCell.Class("  truncate ")["$49.00"].ToHtml(), "<td ");

        var end = Classes(Ui.TableCell.End.Class("  truncate ")["$49.00"].ToHtml(), "<td ");

        Assert.Equal("truncate", plain);
        Assert.Equal("text-end [&>*]:ms-auto truncate", end);
    }

    [Fact]
    public void The_pager_sits_in_the_box_after_the_scroll_area()
    {
        var html = Ui.Table.Paginate(Nav.Id("pager")).ToHtml();

        Assert.EndsWith("</div><nav id=\"pager\"></nav></div>", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sticky_heading_row_holds_to_the_top_above_sticky_cells()
    {
        var html = Ui.TableColumns.Sticky().Class("bg-white").ToHtml();

        Assert.Contains("<thead class=\"sticky top-0 z-20 bg-white\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sticky_column_and_cell_hold_to_their_edge_as_Fluxs_do()
    {
        const string stuck = "z-10 first:sticky first:left-0 last:sticky last:right-0 first:after:w-8 first:after:absolute "
            + "first:after:inset-y-0 first:after:right-0 first:after:translate-x-full first:after:pointer-events-none last:after:w-8 "
            + "last:after:absolute last:after:inset-y-0 last:after:left-0 last:after:-translate-x-full last:after:pointer-events-none "
            + "in-data-scrolled-right:first:after:inset-shadow-[8px_0px_8px_-8px_rgba(0,0,0,0.05)] "
            + "in-data-scrolled-left:last:after:inset-shadow-[-8px_0px_8px_-8px_rgba(0,0,0,0.05)]";

        var column = Classes(Ui.TableColumn.Sticky().Class("bg-white")["ID"].ToHtml(), "<th ");
        var cell = Classes(Ui.TableCell.Sticky().Class("bg-white")["428"].ToHtml(), "<td ");

        Assert.Equal(stuck + " bg-white", column);
        Assert.Equal(stuck + " bg-white", cell);
        Assert.DoesNotContain("sticky", Ui.TableCell["428"].ToHtml(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_table_with_a_sticky_heading_asks_the_runtime_to_mark_its_scrolled_edges()
    {
        var sticky = Ui.Table[Ui.TableColumns[Ui.TableColumn.Sticky()["ID"], Ui.TableColumn["Customer"]]].ToHtml();
        var rowMenu = Ui.Table[Ui.TableColumns[Ui.TableColumn["Customer"], Ui.TableColumn.Width(Ui.ColumnWidth.RowMenu)]].ToHtml();

        var plain = Ui.Table[Ui.TableColumns[Ui.TableColumn["ID"], Ui.TableColumn["Customer"]]].ToHtml();

        Assert.Matches("<div class=\"relative block overflow-auto\" data-rask-reveal-focus=\"\" data-rask-scroll-edges=\"\"><table ", sticky);
        Assert.Matches("<div class=\"relative block overflow-auto\" data-rask-reveal-focus=\"\" data-rask-scroll-edges=\"\"><table ", rowMenu);
        Assert.DoesNotContain("data-rask-scroll-edges", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("data-rask-scroll-edges", Ui.Table.ToHtml(), StringComparison.Ordinal);
    }

    [Fact]
    public void Every_tables_scroll_area_brings_a_control_the_keyboard_reaches_whole_into_view()
    {
        var plain = Ui.Table[Ui.TableColumns[Ui.TableColumn["ID"], Ui.TableColumn["Customer"]]].ToHtml();
        var sticky = Ui.Table[Ui.TableColumns[Ui.TableColumn.Sticky()["ID"]]].ToHtml();

        var marked = new[] { plain, sticky, Ui.Table.ToHtml() };

        Assert.All(marked, html => Assert.Contains("overflow-auto\" data-rask-reveal-focus=\"\"", html, StringComparison.Ordinal));
    }

    [Fact]
    public void A_strong_cell_takes_the_heading_colour_and_weight()
    {
        var plain = Ui.TableCell["$49.00"].ToHtml();

        var strong = Classes(Ui.TableCell.Variant(Ui.TableCellVariant.Strong)["$49.00"].ToHtml(), "<td ");

        Assert.DoesNotContain("class=", plain, StringComparison.Ordinal);
        Assert.Equal("font-medium text-zinc-800 dark:text-white", strong);
    }

    [Fact]
    public void Alignment_moves_a_cells_text_and_names_a_headings_group()
    {
        var end = Classes(Ui.TableCell.End.Variant(Ui.TableCellVariant.Strong)["$49.00"].ToHtml(), "<td ");
        var center = Classes(Ui.TableCell.Center["$49.00"].ToHtml(), "<td ");

        var column = Ui.TableColumn.Center["Amount"].ToHtml();

        Assert.Equal("text-end [&>*]:ms-auto font-medium text-zinc-800 dark:text-white", end);
        Assert.Equal("text-center", center);
        Assert.Equal("group/center-align", Classes(column, "<th "));
    }

    [Fact]
    public void A_sortable_heading_is_a_button_with_a_hidden_chevron_until_it_is_sorted()
    {
        var html = Ui.TableColumn.Sortable()["Date"].ToHtml();

        Assert.Matches("<th class=\"[^\"]*group/sortable[^\"]*\"", html);
        Assert.Matches("<button [^>]*data-ui-table-sortable=\"\" type=\"button\"><div>Date</div>", html);
        Assert.Matches("<div [^>]*class=\"opacity-0 group-hover/sortable:opacity-100\"[^>]*><svg ", html);
    }

    [Fact]
    public void A_sortable_heading_waits_on_its_own_sort_and_a_plain_one_asks_for_nothing()
    {
        var sortable = Ui.TableColumn.Sortable().OnSort(() => { })["Date"].ToHtml();
        var plain = Ui.TableColumn["Customer"].ToHtml();

        // Bare: the cell carries the click, so it is the control the runtime marks.
        Assert.Matches("<th [^>]*data-ui-column data-rask-loading[ >]", sortable);
        Assert.DoesNotContain("data-rask-loading", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sheet_dims_the_rows_by_the_marks_the_table_and_its_pager_carry()
    {
        var sheet = File.ReadAllText(Path.Combine(RepoRoot.FullPath, "src", "Rask.Ui", "Styles", "ui.css"));
        var pager = Ui.Pagination.Paginator(new UiPaginator { Page = 1, PerPage = 5, Total = 24 }).OnPage(_ => { });

        var html = Ui.Table.Paginate(pager)[
            Ui.TableColumns[Ui.TableColumn.Sortable().OnSort(() => { })["Date"]],
            Ui.TableRows[Ui.TableRow[Ui.TableCell["Jul 29"]]]
        ].ToHtml();

        // A sortable heading inside the table, the pager right after what holds it, and the table's own mark — on a
        // table that is not drawn from a query, which shows skeleton rows instead.
        Assert.Contains(
            ":is([data-ui-table]:is([data-loading], :has([data-ui-column][data-loading])) [data-ui-rows],", sheet, StringComparison.Ordinal);
        Assert.Contains(
            ":is(:has(> [data-ui-table]), :has(> * > [data-ui-table])):has(+ [data-ui-pagination][data-loading]) [data-ui-rows]):not([data-rask-skeleton] *) {",
            sheet,
            StringComparison.Ordinal);
        Assert.Matches("<table [^>]*data-ui-table[^>]*>.*<tbody data-ui-rows>.*</table></div><div [^>]*data-ui-pagination ", html);
    }

    [Fact]
    public void A_sortable_heading_at_the_end_draws_its_chevron_before_the_label()
    {
        var atStart = Ui.TableColumn.Sortable()["Amount"].ToHtml();

        var atEnd = Ui.TableColumn.End.Sortable()["Amount"].ToHtml();

        const string button = "flex items-center gap-1 -my-1 -ms-2 -me-2 px-2 py-1 [text-align:inherit] [text-indent:inherit] "
            + @"[text-shadow:inherit] [text-transform:inherit] [word-spacing:inherit] in-[.group\/end-align]:flex-row-reverse "
            + @"in-[.group\/end-align]:pe-0 in-[.group\/end-align]:-ms-8";
        Assert.Contains("<button class=\"" + button + "\"", atStart, StringComparison.Ordinal);
        Assert.Contains("<button class=\"" + button + "\"", atEnd, StringComparison.Ordinal);
        Assert.StartsWith("group/end-align group/sortable ", Classes(atEnd, "<th "), StringComparison.Ordinal);
        Assert.Contains("type=\"button\"><div>Amount</div><div class=", atEnd, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sorted_heading_shows_which_way_it_runs()
    {
        var ascending = Ui.TableColumn.Sortable().Sorted()["Date"].ToHtml();

        var descending = Ui.TableColumn.Sortable().Sorted().Direction(Ui.TableColumnDirection.Desc)["Date"].ToHtml();

        Assert.Contains("d=\"M11.78 9.78", ascending, StringComparison.Ordinal);
        Assert.Contains("d=\"M4.22 6.22", descending, StringComparison.Ordinal);
        Assert.DoesNotContain("opacity-0", ascending + descending, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sorted_heading_tells_a_screen_reader_which_way_it_runs()
    {
        var ascending = Ui.TableColumn.Sortable().Sorted()["Date"].ToHtml();

        var descending = Ui.TableColumn.Sortable().Sorted().Direction(Ui.TableColumnDirection.Desc)["Date"].ToHtml();
        var stated = Ui.TableColumn.Sortable().Sorted().Direction(Ui.TableColumnDirection.Asc)["Date"].ToHtml();

        Assert.Matches("^<th [^>]*aria-sort=\"ascending\"", ascending);
        Assert.Matches("^<th [^>]*aria-sort=\"descending\"", descending);
        Assert.Matches("^<th [^>]*aria-sort=\"ascending\"", stated);
    }

    [Fact]
    public void A_heading_the_rows_are_not_sorted_by_says_nothing_of_the_sort()
    {
        var sortable = Ui.TableColumn.Sortable()["Date"].ToHtml();
        var unsorted = Ui.TableColumn.Sortable().Sorted(false).Direction(Ui.TableColumnDirection.Desc)["Date"].ToHtml();

        var plain = Ui.TableColumn.Sorted().Direction(Ui.TableColumnDirection.Desc)["Date"].ToHtml();

        Assert.DoesNotContain("aria-sort", sortable, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-sort", unsorted, StringComparison.Ordinal);
        Assert.DoesNotContain("aria-sort", plain, StringComparison.Ordinal);
    }

    [Fact]
    public void A_call_sites_own_aria_sort_wins_and_is_kept_between_renders()
    {
        var column = Ui.TableColumn.Sortable().Sorted().AriaSort(Rask.Core.AriaSort.Other);

        var first = column["Date"].ToHtml();
        var second = column.ToHtml();

        Assert.Matches("^<th [^>]*aria-sort=\"other\"", first);
        Assert.Equal(first, second);
        Assert.Equal(Rask.Core.AriaSort.Other, column.AriaSort);
    }

    [Fact]
    public void A_sorted_heading_with_a_sort_handler_says_its_direction_and_keeps_its_click()
    {
        var page = Page.Render(Ui.Table[Ui.TableColumns[
            Ui.TableColumn.Sortable().Sorted().Direction(Ui.TableColumnDirection.Desc).OnSort(() => { })["Date"]
        ]]);

        var heading = System.Text.RegularExpressions.Regex.Match(page.Html, "<th [^>]*>").Value;

        Assert.Contains("aria-sort=\"descending\"", heading, StringComparison.Ordinal);
        Assert.Contains("data-rask-on-click", heading, StringComparison.Ordinal);
    }

    [Fact]
    public void The_chevron_is_decoration_a_screen_reader_skips()
    {
        var html = Ui.TableColumn.Sortable().Sorted()["Date"].ToHtml();

        Assert.Matches("<svg [^>]*aria-hidden=\"true\"[^>]*viewBox=\"0 0 16 16\"", html);
    }

    [Fact]
    public void A_heading_that_is_not_sortable_draws_no_button_even_when_told_it_is_sorted()
    {
        var html = Ui.TableColumn.Sorted().Direction(Ui.TableColumnDirection.Desc).OnSort(() => { })["Date"].ToHtml();

        Assert.DoesNotContain("<button", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<svg", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Clicking_a_sortable_heading_fires_its_sort()
    {
        var sorts = 0;
        var page = Page.Render(Ui.Table[Ui.TableColumns[Ui.TableColumn.Sortable().OnSort(() => sorts++)["Date"]]]);

        await page.On("th").Click();

        Assert.Equal(1, sorts);
    }

    [Fact]
    public async Task A_heading_with_a_click_of_its_own_runs_it_and_then_sorts()
    {
        var log = new List<string>();
        var page = Page.Render(Ui.Table[Ui.TableColumns[
            Ui.TableColumn.Sortable().OnClick(() => log.Add("click")).OnSort(() => log.Add("sort"))["Date"]
        ]]);

        await page.On("th").Click();

        Assert.Equal(["click", "sort"], log);
    }

    [Fact]
    public void A_heading_that_is_not_sortable_wires_no_click_for_its_sort()
    {
        var page = Page.Render(Ui.Table[Ui.TableColumns[Ui.TableColumn.OnSort(() => { })["Date"]]]);

        Assert.DoesNotContain("data-rask-on-click", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_row_keeps_its_key()
    {
        var html = Ui.TableRow.Key("order-428")[Ui.TableCell["428"]].ToHtml();

        Assert.Contains("data-rask-key=\"order-428\"", html, StringComparison.Ordinal);
    }

    // The class list of the first element the markup opens with <paramref name="tag" />, as the browser reads it.
    private static string Classes(string html, string tag) =>
        System.Net.WebUtility.HtmlDecode(System.Text.RegularExpressions.Regex.Match(html[html.IndexOf(tag, StringComparison.Ordinal)..], "class=\"([^\"]*)\"").Groups[1].Value);
}
