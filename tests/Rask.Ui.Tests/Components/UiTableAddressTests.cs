using Rask.Core;
using Rask.Core.Routing;
using Rendered = Rask.Testing.Rendered;

namespace Rask.UiTests.Components;

using static Rask.Markup;

/// <summary>A list of suppliers sorted by either column, two to a page, kept in its address.</summary>
[Route("/ui-table-address/suppliers")]
public sealed partial class AddressedSuppliersPage(RouteState route) : Component
{
    [QueryParam] public SupplierSort Sort { get; set; }

    [QueryParam] public SortDirection Dir { get; set; }

    [QueryParam("page")] public int? Number { get; set; }

    [QueryParam("q")] public string? Search { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var found = AddressedSuppliers.Names.Where(name => Search is null || name.Contains(Search, StringComparison.OrdinalIgnoreCase)).ToList();
        var sorted = Sort == SupplierSort.Vat ? found.OrderBy(AddressedSuppliers.Vat) : found.OrderBy(name => name, StringComparer.Ordinal);
        var page = (Dir == SortDirection.Descending ? sorted.Reverse() : sorted).Skip(((Number ?? 1) - 1) * 2).Take(2);

        return Main[
            P.Id("at")[string.Join('&', route.Query.OrderBy(q => q.Key, StringComparer.Ordinal).Select(q => q.Key + "=" + q.Value))],
            Ui.Table.SortIn(Sort, Dir).PageIn("page", found.Count, perPage: 2).Empty("No suppliers yet.", "No supplier matches.")[
                Ui.TableColumns[
                    Ui.TableColumn.Id("name-heading").Sortable(SupplierSort.Name)["Name"],
                    Ui.TableColumn.Id("vat-heading").Sortable(SupplierSort.Vat)["VAT"]
                ],
                Ui.TableRows[
                    page.Select(name => Ui.TableRow.Key(name)[
                        Ui.TableCell[name],
                        Ui.TableCell[Button.OnClick(() => Delete(name))["Delete " + name]]
                    ])
                ]
            ]
        ];
    }

    // What an app's delete does: the row goes, and the list is read again (here, the page renders again).
    private void Delete(string name)
    {
        AddressedSuppliers.Names.Remove(name);
        StateHasChanged();
    }
}

/// <summary>A page that binds nothing from its address and holds a list that reads it: the docs page's shape.</summary>
[Route("/ui-table-address/hosted")]
public sealed partial class AddressedHostPage : Component
{
    /// <inheritdoc />
    protected override Component? Render() => Main[AddressedList];
}

/// <summary>
///     A list that reads its sort from the address itself, as a component that is not the routed page must: a key left
///     out is the enum's first member.
/// </summary>
public sealed partial class AddressedList(RouteState route) : Component
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var sort = Enum.TryParse<SupplierSort>(route.Query["sort"].ToString(), ignoreCase: true, out var by) ? by : SupplierSort.Name;
        var dir = Enum.TryParse<SortDirection>(route.Query["dir"].ToString(), ignoreCase: true, out var way) ? way : SortDirection.Ascending;
        return Ui.Table.SortIn(sort, dir).PageIn("page", 5, perPage: 2)[
            Ui.TableColumns[
                Ui.TableColumn.Id("hosted-name").Sortable(SupplierSort.Name)["Name"],
                Ui.TableColumn.Id("hosted-vat").Sortable(SupplierSort.Vat)["VAT"]
            ],
            Ui.TableRows[Ui.TableRow.Key(route.Query.Count)[Ui.TableCell["Ada"]]]
        ];
    }
}

/// <summary>The suppliers list's sortable columns.</summary>
public enum SupplierSort
{
    Name,
    Vat,
}

/// <summary>A list of vehicle groups sorted by their name alone, its direction kept in the address.</summary>
[Route("/ui-table-address/groups")]
public sealed partial class AddressedGroupsPage : Component
{
    [QueryParam] public SortDirection Dir { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            P.Id("at")[Dir is SortDirection.Ascending ? "" : "dir=" + Dir],
            Ui.Table.SortIn(Dir)[
                Ui.TableColumns[Ui.TableColumn.Id("group-heading").Sortable()["Group"]],
                Ui.TableRows[Ui.TableRow[Ui.TableCell["Vans"]]]
            ]
        ];
}

/// <summary>
///     A list of countries that sorts with its own <c>OnSort</c>, its order kept in the address, its filter a status, and
///     its editor a dialog drawn after it.
/// </summary>
[Route("/ui-table-address/countries")]
public sealed partial class AddressedCountriesPage : Component
{
    [QueryParam("sort")] public string? Order { get; set; }

    [QueryParam] public string? Status { get; set; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Main[
            Ui.Table.Empty("No countries yet.", "No country matches.")[
                Ui.TableColumns[
                    Ui.TableColumn.Key("name").Sortable().OnSort(() => Go.With("sort", "name"))["Name"],
                    Ui.TableColumn.Key("code").Sortable().OnSort(() => Go.With("sort", "code"))["Code"]
                ],
                Ui.TableRows[AddressedSuppliers.Names.Where(name => Status is null).Select(name => Ui.TableRow.Key(name)[Ui.TableCell[name], Ui.TableCell[name]])]
            ]
        ];
}

/// <summary>A new country, in a flyout over the countries list at its own address.</summary>
[Route("/ui-table-address/countries/create"), Over<AddressedCountriesPage>]
public sealed partial class AddressedCountryCreatePage : Component
{
    /// <inheritdoc />
    protected override Component? Render() => Ui.Dialog.Flyout()[P["New country"]];
}

/// <summary>What the suppliers page lists: a test's own rows, put back before each test.</summary>
internal static class AddressedSuppliers
{
    internal static List<string> Names { get; } = [];

    internal static string Vat(string name) => new([.. name.Reverse()]);
}

/// <summary>
///     <c>Ui.Table.SortIn(…).PageIn(…).Empty(…)</c>: a list page's sort and page kept in the address, the step back past
///     its end, and its two empty rows.
/// </summary>
public sealed partial class UiTableAddressTests
{
    // The rows each test starts from: five, so three pages of two.
    public UiTableAddressTests()
    {
        AddressedSuppliers.Names.Clear();
        AddressedSuppliers.Names.AddRange(["Ada", "Bob", "Cyd", "Dee", "Eve"]);
    }

    [Fact]
    public void A_sortable_heading_shows_the_column_and_the_direction_the_address_holds()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers?sort=vat&dir=descending");

        var vat = Heading(page.Html, "vat-heading");
        var name = Heading(page.Html, "name-heading");

        Assert.Contains("d=\"M4.22 6.22", vat, StringComparison.Ordinal);
        Assert.DoesNotContain("opacity-0", vat, StringComparison.Ordinal);
        Assert.Contains("opacity-0", name, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_the_heading_the_address_sorts_by_tells_a_screen_reader_which_way()
    {
        var descending = Rendered.Visit("/ui-table-address/suppliers?sort=vat&dir=descending");

        var ascending = Rendered.Visit("/ui-table-address/suppliers?sort=vat");
        var unasked = Rendered.Visit("/ui-table-address/suppliers");

        Assert.Contains("aria-sort=\"descending\"", Heading(descending.Html, "vat-heading"), StringComparison.Ordinal);
        Assert.DoesNotContain("aria-sort", Heading(descending.Html, "name-heading"), StringComparison.Ordinal);
        Assert.Contains("aria-sort=\"ascending\"", Heading(ascending.Html, "vat-heading"), StringComparison.Ordinal);
        Assert.DoesNotContain("aria-sort", Heading(ascending.Html, "name-heading"), StringComparison.Ordinal);
        Assert.Contains("aria-sort=\"ascending\"", Heading(unasked.Html, "name-heading"), StringComparison.Ordinal);
        Assert.DoesNotContain("aria-sort", Heading(unasked.Html, "vat-heading"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_press_moves_aria_sort_with_the_sort()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers");

        await page.On("#vat-heading").Click();
        var moved = page.Html;
        await page.On("#vat-heading").Click();

        Assert.Contains("aria-sort=\"ascending\"", Heading(moved, "vat-heading"), StringComparison.Ordinal);
        Assert.DoesNotContain("aria-sort", Heading(moved, "name-heading"), StringComparison.Ordinal);
        Assert.Contains("aria-sort=\"descending\"", Heading(page.Html, "vat-heading"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_sorted_by_one_column_says_its_direction_as_it_turns()
    {
        var page = Rendered.Visit("/ui-table-address/groups");

        var first = Heading(page.Html, "group-heading");
        await page.On("#group-heading").Click();

        Assert.Contains("aria-sort=\"ascending\"", first, StringComparison.Ordinal);
        Assert.Contains("aria-sort=\"descending\"", Heading(page.Html, "group-heading"), StringComparison.Ordinal);
    }

    [Fact]
    public void With_nothing_in_the_address_the_first_sortable_heading_is_sorted_ascending()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers");

        var name = Heading(page.Html, "name-heading");

        Assert.Contains("d=\"M11.78 9.78", name, StringComparison.Ordinal);
        Assert.DoesNotContain("opacity-0", name, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_press_on_another_heading_sorts_by_it_ascending_from_the_first_page()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers?dir=descending&page=2&tab=all");

        await page.On("#vat-heading").Click();

        Assert.Equal("sort=vat&tab=all", page.TextOf("#at"));
    }

    [Fact]
    public async Task A_press_on_the_sorted_heading_turns_it_round_and_back()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers?sort=vat");

        await page.On("#vat-heading").Click();
        var turned = page.TextOf("#at");
        await page.On("#vat-heading").Click();

        Assert.Equal("dir=descending&sort=vat", turned);
        Assert.Equal("sort=vat", page.TextOf("#at"));
    }

    [Fact]
    public async Task The_column_sorted_unless_asked_is_named_by_leaving_the_key_out()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers?sort=vat&dir=descending");

        await page.On("#name-heading").Click();

        Assert.Equal("", page.TextOf("#at"));
    }

    [Fact]
    public async Task A_list_sorted_by_one_column_keeps_only_its_direction()
    {
        var page = Rendered.Visit("/ui-table-address/groups");

        await page.On("#group-heading").Click();
        var turned = page.TextOf("#at");
        await page.On("#group-heading").Click();

        Assert.Equal("dir=Descending", turned);
        Assert.Equal("", page.TextOf("#at"));
    }

    [Fact]
    public void The_pager_links_every_page_with_the_rest_of_the_address_kept()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers?sort=vat&page=2");

        var html = page.Html;

        Assert.Contains("Showing 3 to 4 of 5 results", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/ui-table-address/suppliers?sort=vat&amp;page=3\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"/ui-table-address/suppliers?sort=vat\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_a_sort_the_pager_links_carry_the_sort()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers");

        await page.On("#vat-heading").Click();
        await page.On("#vat-heading").Click();

        Assert.Contains("href=\"/ui-table-address/suppliers?sort=vat&amp;dir=descending&amp;page=2\"", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/ui-table-address/suppliers?page=2\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_a_sort_the_pager_links_of_a_list_inside_a_page_carry_the_sort()
    {
        var page = Rendered.Visit("/ui-table-address/hosted");

        await page.On("#hosted-vat").Click();
        await page.On("#hosted-vat").Click();

        Assert.Contains("href=\"/ui-table-address/hosted?sort=vat&amp;dir=descending&amp;page=2\"", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("href=\"/ui-table-address/hosted?page=2\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_sort_makes_a_new_pager_and_a_page_turn_keeps_it()
    {
        var address = new UiTableAddress { PageKey = "page", Total = 40 };
        RouteState At(string query) => new() { Path = "/orders", Query = QueryString.Parse(query) };

        var first = address.Pager(At("?page=2"))!.Key;
        var turned = address.Pager(At("?page=3"))!.Key;
        var sorted = address.Pager(At("?sort=vat&dir=descending&page=2"))!.Key;

        // A pager's links are no prop it compares: a session that kept the old pager kept its links, without the sort.
        Assert.NotNull(first);
        Assert.Equal(first, turned);
        Assert.NotEqual(first, sorted);
    }

    [Fact]
    public void A_list_that_fits_on_one_page_still_draws_its_pager_as_Flux_does()
    {
        AddressedSuppliers.Names.RemoveRange(2, 3);

        var page = Rendered.Visit("/ui-table-address/suppliers");

        Assert.Contains("Showing 1 to 2 of 2 results", page.Html, StringComparison.Ordinal);
        Assert.Contains("aria-current=\"page\">1</div>", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_list_draws_no_pager_under_its_one_row()
    {
        AddressedSuppliers.Names.Clear();

        var page = Rendered.Visit("/ui-table-address/suppliers");

        Assert.DoesNotContain("Showing", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_the_last_row_of_the_last_page_steps_back_a_page()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers?page=3");

        await page.Click("Delete Eve");

        Assert.Equal("page=2", page.TextOf("#at"));
        Assert.Contains("Delete Dee", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_address_past_the_end_lands_on_the_first_page_when_one_is_all_there_is()
    {
        AddressedSuppliers.Names.RemoveRange(1, 4);

        var page = Rendered.Visit("/ui-table-address/suppliers?sort=vat&page=9");

        Assert.Equal("sort=vat", page.TextOf("#at"));
        Assert.Contains("Delete Ada", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_list_says_nothing_is_in_it_yet_whatever_its_sort()
    {
        AddressedSuppliers.Names.Clear();

        var page = Rendered.Visit("/ui-table-address/suppliers?sort=vat&dir=descending");

        Assert.Matches("<td [^>]*colspan=\"2\"[^>]*><div [^>]*role=\"status\"[^>]*>No suppliers yet.</div></td>", page.Html);
    }

    [Fact]
    public void An_empty_list_narrowed_by_the_address_says_nothing_matches()
    {
        var page = Rendered.Visit("/ui-table-address/suppliers?q=zz");

        var html = page.Html;

        Assert.Contains("role=\"status\">No supplier matches.</div></td>", html, StringComparison.Ordinal);
        Assert.DoesNotContain("No suppliers yet.", html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_list_under_a_flyout_over_it_says_nothing_is_in_it_yet()
    {
        AddressedSuppliers.Names.Clear();

        var page = Rendered.Visit("/ui-table-address/countries/create");

        Assert.Contains("role=\"status\">No countries yet.</div></td>", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("No country matches.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_list_under_a_flyout_over_it_with_a_filter_set_says_nothing_matches()
    {
        AddressedSuppliers.Names.Clear();

        var page = Rendered.Visit("/ui-table-address/countries/create?status=closed");

        Assert.Contains("role=\"status\">No country matches.</div></td>", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("No countries yet.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_list_whose_page_keeps_its_own_sort_in_the_address_says_nothing_is_in_it_yet()
    {
        AddressedSuppliers.Names.Clear();

        var page = Rendered.Visit("/ui-table-address/countries?sort=code");

        Assert.Contains("role=\"status\">No countries yet.</div></td>", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("No country matches.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void An_empty_list_reads_no_filter_in_a_rask_key_of_the_address()
    {
        AddressedSuppliers.Names.Clear();

        var page = Rendered.Visit("/ui-table-address/suppliers?rask-tab=two");

        Assert.Contains("role=\"status\">No suppliers yet.</div></td>", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("No supplier matches.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public void A_table_whose_rows_are_the_pages_own_says_what_it_was_given_when_it_has_none()
    {
        var table = Ui.Table.Empty("No orders yet.")[Ui.TableColumns[Ui.TableColumn["Order"]], Ui.TableRows];

        var html = table.ToHtml();

        Assert.Matches("<td [^>]*colspan=\"1\"[^>]*><div [^>]*role=\"status\"[^>]*>No orders yet.</div></td>", html);
    }

    [Fact]
    public void A_list_sorted_by_any_column_needs_its_column_on_each_sortable_heading()
    {
        var (sort, dir) = (SupplierSort.Name, SortDirection.Ascending);
        var table = Ui.Table.SortIn(sort, dir)[Ui.TableColumns[Ui.TableColumn.Sortable()["Order"]], Ui.TableRows];

        var thrown = Assert.ThrowsAny<Exception>(() => table.ToHtml());

        Assert.Contains("Ui.TableColumn.Sortable(SupplierSort.Name)", thrown.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_of_the_default_paginator_holds_fifteen_rows()
    {
        var paginator = new UiPaginator();

        var perPage = paginator.PerPage;

        Assert.Equal(15, UiPaginator.DefaultPerPage);
        Assert.Equal(UiPaginator.DefaultPerPage, perPage);
    }

    // The markup of the heading with this id, from its <th> to the end of it.
    private static string Heading(string html, string id)
    {
        var start = html.IndexOf("id=\"" + id + "\"", StringComparison.Ordinal);
        return html[start..html.IndexOf("</th>", start, StringComparison.Ordinal)];
    }
}
