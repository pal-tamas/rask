using System.ComponentModel.DataAnnotations;
using Parcels;
using Rask.Core.Querying;
using Rask.Core.Routing;
using Rask.Site.Kit;
using Rask.Testing;

namespace UiTests;

public enum PaymentSort
{
    Email,
    Amount,
}

public sealed record Payment(int Id, [property: Display(Name = "E-mail")] string Email, decimal Amount, DateOnly? Paid = null);

/// <summary>A list of a thousand payments as an app lists them: the order and the page in the address, the rows read one page at a time.</summary>
[Route("/payments")]
public sealed partial class PaymentsPage(RouteState route) : Component
{
    [QueryParam] public PaymentSort Sort { get; set; }

    [QueryParam] public SortDirection Dir { get; set; }

    [QueryParam] public int? Page { get; set; }

    [QueryParam] public int Size { get; set; } = 25;

    [QueryParam] public string? Email { get; set; }

    private Query<RowPage<Payment>> Rows => Query(() => Read(Email, Sort, Dir, Page ?? 1, Size));

    private static Task<RowPage<Payment>> Read(string? email, PaymentSort sort, SortDirection dir, int page, int size)
    {
        var all = Enumerable.Range(1, 1000).Select(i => new Payment(i, $"p{i:0000}@example.com", (i * 7) % 1000)).Where(p => email is null || p.Email.Contains(email, StringComparison.Ordinal));
        var ordered = (sort, dir) switch
        {
            (PaymentSort.Amount, SortDirection.Descending) => all.OrderByDescending(p => p.Amount),
            (PaymentSort.Amount, _) => all.OrderBy(p => p.Amount),
            (_, SortDirection.Descending) => all.OrderByDescending(p => p.Id),
            _ => all.OrderBy(p => p.Id),
        };
        Payment[] found = [.. ordered];
        var at = Math.Clamp(page, 1, Math.Max(1, (found.Length + size - 1) / size));
        return Task.FromResult(new RowPage<Payment>([.. found.Skip((at - 1) * size).Take(size)], found.Length, at, size));
    }

    protected override Component? Render() =>
        Main[P.Id("at")[string.Join('&', route.Query.Select(static said => said.Key + "=" + said.Value))], DataTable.Of(Rows).SortIn(Sort, Dir).PageIn(Page, Size).Empty("No payment yet.").NoMatch("No payment matches.")[t => [
            t.Column(p => p.Email).Sortable(PaymentSort.Email),
            t.Column(p => p.Amount).Sortable(PaymentSort.Amount)
        ]]];
}

public sealed partial class DataTableTests : ComponentTest
{
    private static readonly Payment[] Five =
        [new(1, "ken@example.com", 316), new(2, "Abe@example.com", 242), new(3, "monserrat@example.com", 837), new(4, "silas@example.com", 874), new(5, "carmella@example.com", 721)];

    private readonly HashSet<int> _chosen = [];

    private static string[] Cells(Rendered page, int column) => [.. page.FindAll("tbody td").Chunk(page.FindAll("th").Count).Select(row => row[column].TextContent)];

    [Fact]
    public void A_member_is_its_heading_and_its_text_and_a_number_stands_at_the_end()
    {
        var page = Render(() => DataTable.Of(Five)[t => [t.Column(p => p.Email), t.Column(p => p.Amount).Header("Sum"), t.Column(p => p.Paid)]]);

        var heads = page.FindAll("th").Select(static head => head.TextContent).ToArray();

        Assert.Equal(["E-mail", "Sum", "Paid"], heads);
        Assert.Equal("316", Cells(page, 1)[0]);
        Assert.Equal("–", Cells(page, 2)[0]);
        Assert.Contains("text-end", page.FindAll("th")[1].Attribute("class"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_press_on_a_heading_sorts_as_people_do_and_the_next_one_turns_it()
    {
        var page = Render(() => DataTable.Of(Five)[t => [t.Column(p => p.Email).Sortable(), t.Column(p => p.Amount)]]);

        await page.On("th button").Click();
        var up = Cells(page, 0);
        await page.On("th button").Click();

        Assert.Equal("Abe@example.com", up[0]);
        Assert.Equal("carmella@example.com", up[1]);
        Assert.Equal("silas@example.com", Cells(page, 0)[0]);
        Assert.Equal("descending", page.Find("th[aria-sort]").Attribute("aria-sort"));
    }

    [Fact]
    public async Task Rows_at_hand_are_paged_and_a_page_past_the_end_is_the_last()
    {
        var rows = Enumerable.Range(1, 23).Select(static i => new Payment(i, $"p{i}", i)).ToList();
        var page = Render(() => Div[Ui.Button.Id("fewer").OnClick(() => rows.RemoveRange(5, 18))["Fewer"], DataTable.Of(rows)[t => [t.Column(p => p.Id)]]]);

        await page.On("[aria-label=\"Go to last page\"]").Click();
        var last = Cells(page, 0);
        await page.On("#fewer").Click();

        Assert.Equal(["21", "22", "23"], last);
        Assert.Equal(["1", "2", "3", "4", "5"], Cells(page, 0));
        Assert.NotNull(page.Find("[aria-label=\"Go to next page\"]").Attribute("disabled"));
    }

    [Fact]
    public async Task Rows_are_chosen_one_by_one_and_all_together()
    {
        var page = Render(() => DataTable.Of(Five)[t => [t.Select(_chosen, p => p.Id), t.Column(p => p.Email)]]);

        await page.On("tbody tr:has-text(\"Abe\") input").Change("true");
        var one = page.Find(".py-4").TextContent;
        await page.On("[aria-label=\"Select all\"]").Change("true");

        Assert.Contains("1 of 5 row(s) selected.", one, StringComparison.Ordinal);
        Assert.Equal([1, 2, 3, 4, 5], _chosen.Order());
        Assert.Equal(5, page.FindAll("tr[data-state=\"selected\"]").Count);
        Assert.Empty(page.FindAll("th[aria-sort]"));
    }

    [Fact]
    public void The_box_over_the_rows_is_half_ticked_while_some_of_them_are_chosen()
    {
        _chosen.Add(2);
        var page = Render(() => DataTable.Of(Five)[t => [t.Select(_chosen, p => p.Id), t.Column(p => p.Email)]]);

        var box = page.Find("thead input");

        Assert.Equal("true", box.Attribute("data-rask-indeterminate"));
        Assert.Null(box.Attribute("checked"));
    }

    [Fact]
    public async Task A_row_unfolds_what_is_drawn_only_then_and_folds_again()
    {
        var drawn = new List<int>();
        var page = Render(() => DataTable.Of(Five).Unfold(p =>
        {
            drawn.Add(p.Id);
            return $"Paid by {p.Email}";
        })[t => [t.Column(p => p.Email)]]);

        await page.On("tbody tr:has-text(\"Abe\") button").Click();
        var under = page.FindAll("tbody tr")[2];
        var button = page.Find("tbody tr:has-text(\"Abe\") button");
        var open = (Expanded: button.Attribute("aria-expanded"), Controls: button.Attribute("aria-controls"));
        await page.On("tbody tr:has-text(\"Abe\") button").Click();

        Assert.Equal("Paid by Abe@example.com", under.TextContent);
        Assert.Equal(("true", under.Attribute("id")), open);
        Assert.Equal([2], drawn.Distinct());
        Assert.Equal(5, page.FindAll("tbody tr").Count);
    }

    [Fact]
    public async Task A_column_is_hidden_from_the_menu_and_the_ones_without_a_name_are_not_in_it()
    {
        var page = Render(() => DataTable.Of(Five).Toolbar(DataTableViewOptions)[t => [
            t.Select(_chosen, p => p.Id), t.Column(p => p.Email), t.Column(p => p.Amount), t.Actions(p => [Ui.DropdownMenuItem["Copy " + p.Id]])]]);
        var named = page.FindAll("[role=\"menuitemcheckbox\"]").Select(static item => item.TextContent.Trim()).ToArray();

        await page.On("[role=\"menuitemcheckbox\"]:has-text(\"Amount\")").Click();

        Assert.Equal(["E-mail", "Amount"], named);
        Assert.DoesNotContain("Amount", page.FindAll("th").Select(static head => head.TextContent));
        Assert.Equal(15, page.FindAll("tbody td").Count);
    }

    [Fact]
    public void No_row_says_so_across_every_column()
    {
        var page = Render(() => DataTable.Of(Array.Empty<Payment>()).Empty("Nobody paid.")[t => [t.Column(p => p.Email), t.Column(p => p.Amount)]]);

        var cell = page.Find("tbody td");

        Assert.Equal("Nobody paid.", cell.TextContent);
        Assert.Equal("2", cell.Attribute("colspan"));
        Assert.Empty(page.FindAll(".py-4"));
    }

    [Fact]
    public async Task The_address_keeps_the_order_and_the_page_of_a_list_the_database_sorts()
    {
        var page = Visit("/payments?page=3");
        var third = Cells(page, 0)[0];
        var next = page.Find("[aria-label=\"Go to next page\"]").Attribute("href");

        await page.On("th button:has-text(\"Amount\")").Click();
        await page.Settled();

        Assert.Equal("p0051@example.com", third);
        Assert.Equal("/payments?page=4", next);
        Assert.Equal("sort=amount", page.Find("#at").TextContent);
        Assert.Equal("ascending", page.FindAll("th")[1].Attribute("aria-sort"));
        Assert.Contains("Page 1 of 40", page.Find(".py-4").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_page_past_the_end_shows_the_last_and_steps_on_from_there()
    {
        var page = Visit("/payments?page=99");

        var back = page.Find("[aria-label=\"Go to previous page\"]").Attribute("href");

        Assert.Equal("/payments?page=39", back);
        Assert.Equal(25, page.FindAll("tbody tr").Count);
    }

    [Theory]
    [InlineData("/payments?email=nobody&sort=amount", "No payment matches.")]
    public void A_list_the_address_narrows_to_nothing_says_no_match(string url, string words)
    {
        var page = Visit(url);

        Assert.Equal(words, page.Find("tbody td").TextContent);
    }

    [Fact]
    public async Task The_reader_chooses_how_many_rows_a_page_shows()
    {
        var page = Visit("/payments?page=3");

        await page.On("#rows-per-page-list-5").Click();
        await page.Settled();

        Assert.Equal("size=50", page.Find("#at").TextContent);
        Assert.Equal(50, page.FindAll("tbody tr").Count);
    }
}
