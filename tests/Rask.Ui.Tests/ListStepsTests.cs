using Rask.Core.Querying;
using Rask.Core.Routing;
using Rask.Testing;

namespace UiTests;

public sealed class RequiredDays
{
    public DateOnly Day { get; set; }

    public Rask.Values.DateRange Period { get; set; }
}

public sealed record Billing(int Id, string Name, int Number);

/// <summary>A list as an app writes it with the kit's steps: sort headings, rows of a query, filters in force, a page of rows.</summary>
[Route("/ui-tests/billing")]
public sealed partial class BillingPage : Component
{
    internal static int Failures;

    [QueryParam] public string? Name { get; set; }

    [QueryParam] public int? Minimum { get; set; }

    [QueryParam] public int? Page { get; set; }

    [QueryParam] public string? Sort { get; set; }

    private Query<RowPage<Billing>> Rows => Query(() => Read(Name, Page));

    private static Task<RowPage<Billing>> Read(string? name, int? page)
    {
        if (Failures > 0)
        {
            throw new InvalidOperationException("down");
        }

        Billing[] all = [.. Enumerable.Range(1, 23).Select(i => new Billing(i, $"Row {i}", i * 3)).Where(b => name is null || b.Name.Contains(name, StringComparison.Ordinal))];
        var at = Math.Clamp(page ?? 1000, 1, Math.Max(1, (all.Length + 9) / 10));
        return Task.FromResult(new RowPage<Billing>([.. all.Skip((at - 1) * 10).Take(10)], all.Length, at, 10));
    }

    protected override Component? Render() => Div[
        Ui.FilterChips[Ui.Badge.Filter(Name)["Name"], Ui.Badge.Filter(Minimum)["Minimum"]],
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[
                Ui.TableHead.SortBy(nameof(Billing.Name))["Name"],
                Ui.TableHead.SortBy(nameof(Billing.Number)).Default(SortDirection.Descending)["Number"],
                Ui.TableHead["Actions"]]],
            Ui.TableBody.Rows(Rows, Line, empty: "No invoice yet.")],
        Ui.Pagination.For(Rows)];

    private static Component Line(Billing row) => Ui.TableRow.Key(row.Id)[Ui.TableCell[row.Name], Ui.TableCell[row.Number.ToString()], Ui.TableCell[""]];
}

/// <summary>A filter that is in force by what the page starts with: a box ticked while the address names nothing.</summary>
[Route("/ui-tests/leaves")]
public sealed partial class LeavesPage : Component
{
    [QueryParam] public string? Name { get; set; }

    protected override Component? Render() => Ui.FilterChips[Ui.Badge.Filter(true, "zero").Leaves(("zero", "false"))["Zero stock"], Ui.Badge.Filter(Name)["Name"]];
}

/// <summary>A body that draws a query's rows and is then written more in: refused.</summary>
public sealed partial class BillingAfterPage : Component
{
    private Query<List<int>> Numbers => Query(() => Task.FromResult(new List<int> { 1 }));

    protected override Component? Render() => Ui.Table[Ui.TableBody.Rows(Numbers, n => Ui.TableRow.Key(n)[Ui.TableCell["x"]])[Ui.TableRow]];
}

public sealed partial class ListStepsTests : ComponentTest
{
    [Fact]
    public async Task A_heading_says_how_the_list_is_ordered_and_a_press_goes_to_the_other_way()
    {
        var page = Rendered.Visit("/ui-tests/billing");
        await page.Settled();

        var heads = page.FindAll("th");

        Assert.Equal("none", heads[0].Attribute("aria-sort"));
        Assert.Equal("descending", heads[1].Attribute("aria-sort"));
        Assert.Equal("/ui-tests/billing?sort=Name", page.FindAll("th a")[0].Attribute("href"));
        Assert.Equal("/ui-tests/billing?dir=ascending", page.FindAll("th a")[1].Attribute("href"));
    }

    [Fact]
    public void A_default_on_a_heading_that_sorts_nothing_says_so()
    {
        var refused = Assert.Throws<InvalidOperationException>(() => Ui.TableHead.Default());

        Assert.Contains("SortBy", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rows_are_the_ones_of_the_page_and_the_summary_and_links_come_from_the_page_read()
    {
        var page = Rendered.Visit("/ui-tests/billing");
        await page.Settled();

        var last = page.FindAll("a[aria-label]");

        Assert.Equal(3, page.FindAll("tbody tr").Count);
        Assert.Equal("Row 21", page.FindAll("tbody td")[0].TextContent);
        Assert.Contains("21", page.Find(".ui-pagination-summary").TextContent, StringComparison.Ordinal);
        Assert.Equal(["/ui-tests/billing?page=1", "/ui-tests/billing?page=2"], last.Select(static a => a.Attribute("href")).Take(2));
    }

    [Fact]
    public async Task No_row_says_nothing_matches_where_a_filter_is_in_force_and_the_pages_words_otherwise()
    {
        var filtered = Rendered.Visit("/ui-tests/billing?name=zzz");
        await filtered.Settled();
        var plain = Rendered.Visit("/ui-tests/billing?sort=Name");
        await plain.Settled();

        Assert.Equal("Nothing matches the filters.", filtered.Find("tbody td").TextContent);
        Assert.Equal("3", filtered.Find("tbody td").Attribute("colspan"));
        Assert.Contains("Row", plain.FindAll("tbody td")[0].TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_that_could_not_be_read_says_so_and_offers_to_read_again()
    {
        BillingPage.Failures = 1;
        try
        {
            var page = Rendered.Visit("/ui-tests/billing");
            await page.Settled();

            Assert.Equal("alert", page.Find("tbody td").Attribute("role"));
            Assert.Contains("could not be read", page.Find("tbody td").TextContent, StringComparison.Ordinal);
            Assert.Contains("Try again", page.Find("tbody button").TextContent, StringComparison.Ordinal);
        }
        finally
        {
            BillingPage.Failures = 0;
        }
    }

    [Fact]
    public void Something_written_after_the_rows_is_refused_and_a_sum_goes_in_the_footer()
    {
        var refused = Assert.ThrowsAny<Exception>(() => Render(() => new BillingAfterPage()));

        Assert.Contains("Ui.TableFooter", refused.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filter_in_force_is_a_link_that_lets_it_go_and_only_two_are_cleared_together()
    {
        var one = Rendered.Visit("/ui-tests/billing?name=Row&sort=Name&page=2");
        await one.Settled();
        var two = Rendered.Visit("/ui-tests/billing?sort=Name&name=Row&minimum=4&page=2");
        await two.Settled();

        var badges = two.FindAll("[data-slot=\"filter-chips\"] a");

        Assert.Equal("/ui-tests/billing?sort=Name", one.Find("[data-slot=\"filter-chips\"] a").Attribute("href"));
        Assert.Single(one.FindAll("[data-slot=\"filter-chips\"] a"));
        Assert.Equal(3, badges.Count);
        Assert.Equal("/ui-tests/billing?sort=Name", badges[2].Attribute("href"));
        Assert.Contains("Name: Row", badges[0].TextContent, StringComparison.Ordinal);
        Assert.Equal("Clear filters", badges[2].TextContent.Trim());
    }

    [Fact]
    public void A_badge_says_how_something_stands_in_shadcns_colours()
    {
        var page = Render(() => Div[Ui.Badge.Good["Filed"], Ui.Badge.Warning["Late"], Ui.Badge.Bad["Refused"]]);

        Assert.Equal(["ui-badge-tone-good", "ui-badge-tone-warning", "ui-badge-tone-bad"], page.FindAll("[data-slot=\"badge\"]").Select(static b => b.Attribute("class")!.Split(' ').Last()));
    }

    [Fact]
    public void A_row_that_deletes_asks_with_the_name_as_text_and_looks_destructive()
    {
        var page = Render(() => Ui.DropdownMenuItem.Key("one").Delete(() => { }, "<b>Acme</b> Ltd"));

        var item = page.Find("[data-slot=\"dropdown-menu-item\"]");

        Assert.Equal("<b>Acme</b> Ltd".Insert(0, "Delete ") + "?", item.Attribute("data-rask-confirm"));
        Assert.Equal("destructive", item.Attribute("data-variant"));
        Assert.Contains("Delete", item.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_day_is_a_typed_field_with_a_calendar_and_a_period_a_calendar_of_two_months_with_presets()
    {
        var model = new Parcel();

        var page = Render(() => Div[Ui.Field.Bind(() => model.Day), Ui.Field.Bind(() => model.Stay)]);

        Assert.NotNull(page.Find("input[data-rask-day-typed]"));
        Assert.Contains("Calendar", page.Html, StringComparison.Ordinal);
        Assert.Contains("Last month", page.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("type=\"date\"", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_day_typed_as_its_reader_writes_it_is_read_and_one_that_is_not_a_day_is_said_under_the_field()
    {
        var model = new Parcel();
        var page = Render(() => Form.Model(model).OnSubmit(static () => { })[Ui.Field.Bind(() => model.Day)]);

        await page.On("input[data-rask-day-typed]").Raise("change", "{\"value\":\"20270105\"}");
        var typed = model.Day;
        await page.On("input[data-rask-day-typed]").Raise("change", "{\"value\":\"not a day\"}");

        Assert.Equal(new DateOnly(2027, 1, 5), typed);
        Assert.Contains("Enter a valid date.", page.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_filter_in_force_with_no_key_in_the_address_is_let_go_by_writing_what_it_leaves()
    {
        var page = Rendered.Visit("/ui-tests/leaves?name=a");
        await page.Settled();

        var links = page.FindAll("[data-slot=\"filter-chips\"] a");

        Assert.Equal("/ui-tests/leaves?name=a&zero=false", links[0].Attribute("href"));
        Assert.Equal("/ui-tests/leaves?zero=false", links[2].Attribute("href"));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_required_member_left_empty_is_refused_under_its_field_and_nothing_is_saved(int member)
    {
        var saved = false;
        var model = new RequiredDays();
        var page = Render(() => Form.Model(model).OnSubmit(() => saved = true)[
            member switch { 1 => Ui.Field.Bind(() => model.Day), _ => Ui.Field.Bind(() => model.Period) },
            Ui.Button.Submit["Save"]]);

        await page.On("form").Submit();

        Assert.False(saved);
        Assert.True(page.FindAll("[data-slot=\"field-error\"]").Count == 1, page.Html);
    }

    [Theory]
    [InlineData("blur")]
    [InlineData("focusout")]
    [InlineData("input")]
    public async Task What_is_no_day_typed_into_an_empty_day_is_still_said_after_what_follows_it(string then)
    {
        var model = new Parcel();
        var page = Render(() => Form.Model(model).OnSubmit(static () => { })[Ui.Field.Bind(() => model.Day)]);

        await page.On("input[data-rask-day-typed]").Raise("change", "{\"value\":\"zzz\"}");
        var first = page.Html.Contains("Enter a valid date.", StringComparison.Ordinal);
        await page.On("input[data-rask-day-typed]").Raise(then, "{\"value\":\"zzz\"}");

        Assert.True(first, "straight after the change: " + page.Html);
        Assert.True(page.Html.Contains("Enter a valid date.", StringComparison.Ordinal), "after " + then + ": " + page.Html);
    }
}
