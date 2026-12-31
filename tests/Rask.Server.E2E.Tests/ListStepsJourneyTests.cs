using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Querying;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The kit's list steps in a real browser, on one list: a heading orders it and a second press turns it round, a filter in force is a badge a press lets go,
///     two of them are cleared together, a page is turned, a row is deleted after the question, and a day is typed as a reader writes one.
/// </summary>
public sealed class ListStepsJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm";

    [Fact]
    public async Task A_list_is_sorted_filtered_cleared_paged_and_deleted_from_and_a_day_is_typed()
    {
        await using var session = await HookSession.OpenAsync<ListStepsApp>(playwright, path: "/steps-list", journey: nameof(ListStepsJourneyTests));
        await session.HooksLoadedAsync();
        var page = session.Page;

        await session.StepAsync("a heading orders the list and the next press turns it round", async () =>
        {
            await page.Locator("th a", new() { HasText = "Number" }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"\?sort=Number$"));
            await page.Locator("th a", new() { HasText = "Number" }).ClickAsync();

            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"sort=Number&dir=descending$"));
            await Expect(page.Locator("tbody tr").First.Locator("td").First).ToHaveTextAsync("Row 23");
            await Expect(page.Locator("th[aria-sort=descending]")).ToHaveCountAsync(1);
        });
        await session.StepAsync("a filter in force is a badge, and a press lets it go", async () =>
        {
            await page.FillAsync("#name", "Row 1");

            await Expect(page.Locator("[data-slot=filter-chips] a")).ToHaveTextAsync("Name: Row 1");
            await page.Locator("[data-slot=filter-chips] a").ClickAsync();
            await Expect(page.Locator("[data-slot=filter-chips] a")).ToHaveCountAsync(0);
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"sort=Number&dir=descending$"));
        });
        await session.StepAsync("two filters are cleared together and the order stays", async () =>
        {
            await page.FillAsync("#name", "Row");
            await page.FillAsync("#minimum", "4");
            await Expect(page.Locator("[data-slot=filter-chips] a")).ToHaveCountAsync(3);

            await page.Locator("[data-slot=filter-chips] a", new() { HasText = "Clear filters" }).ClickAsync();

            await Expect(page.Locator("[data-slot=filter-chips] a")).ToHaveCountAsync(0);
            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"sort=Number&dir=descending$"));
        });
        await session.StepAsync("a page is turned and the summary says which rows are shown", async () =>
        {
            await page.Locator("[aria-label='Go to next page']").ClickAsync();

            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(@"page=2$"));
            await Expect(page.Locator(".ui-pagination-summary")).ToContainTextAsync("11");
        });
        await session.StepAsync("a row is deleted after the question names it", async () =>
        {
            await page.Locator("[data-slot=dropdown-menu-trigger]").First.ClickAsync();
            await page.Locator("[data-slot=dropdown-menu-item]").First.ClickAsync();

            await Expect(page.Locator(Dialog + " [data-rask-confirm-dialog=message]")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^Delete Row \d+\?$"));
            await page.Locator(Dialog + " [data-rask-confirm-dialog=go]").ClickAsync();
            await Expect(page.Locator("#deleted")).ToHaveTextAsync(new System.Text.RegularExpressions.Regex(@"^deleted=Row \d+$"));
        });
        await session.StepAsync("a day is typed as a reader writes one", async () =>
        {
            await page.FillAsync("input[data-rask-day-typed]", "20270105");
            await page.PressAsync("input[data-rask-day-typed]", "Tab");

            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked=2027-01-05");
        });
    }
}

public sealed partial class ListStepsApp : Component
{
    protected override Component? HeadAssets => [Markup.Title["list steps"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => [Router, Ui.Confirm.Heading("Confirm").No("No").Yes("Yes")];
}

public sealed record StepRow(int Id, string Name, int Number);

/// <summary>A list with its sort, filters and page in the address, drawn with the kit's steps.</summary>
[Route("/steps-list")]
public sealed partial class ListStepsPage : Component
{
    private readonly Pick _pick = new();
    private string _deleted = "";

    [QueryParam] public string? Sort { get; set; }

    [QueryParam] public SortDirection Dir { get; set; }

    [QueryParam] public int? Page { get; set; }

    [QueryParam] public string? Name { get; set; }

    [QueryParam] public int? Minimum { get; set; }

    private Query<RowPage<StepRow>> Rows => Query(() => Read(Name, Minimum, Sort, Dir, Page ?? 1));

    private static Task<RowPage<StepRow>> Read(string? name, int? minimum, string? sort, SortDirection dir, int page)
    {
        var all = Enumerable.Range(1, 23).Select(i => new StepRow(i, $"Row {i}", i * 3))
            .Where(r => (name is null || r.Name.Contains(name, StringComparison.Ordinal)) && (minimum is null || r.Number >= minimum));
        var ordered = (string.Equals(sort, "Number", StringComparison.OrdinalIgnoreCase), dir) switch
        {
            (true, SortDirection.Descending) => all.OrderByDescending(r => r.Number),
            (true, _) => all.OrderBy(r => r.Number),
            (_, SortDirection.Descending) => all.OrderByDescending(r => r.Name),
            _ => all.OrderBy(r => r.Id),
        };
        StepRow[] found = [.. ordered];
        var at = Math.Clamp(page, 1, Math.Max(1, (found.Length + 9) / 10));
        return Task.FromResult(new RowPage<StepRow>([.. found.Skip((at - 1) * 10).Take(10)], found.Length, at, 10));
    }

    protected override Component? Render() => Main.Class("grid gap-4 p-6")[
        Input.Bind(() => Name).Id("name").AriaLabel("Name"),
        Input.Bind(() => Minimum).Id("minimum").AriaLabel("Minimum"),
        Ui.FilterChips[Ui.Badge.Filter(Name)["Name"], Ui.Badge.Filter(Minimum)["Minimum"]],
        Ui.Table[
            Ui.TableHeader[Ui.TableRow[
                Ui.TableHead.SortBy(nameof(StepRow.Name))["Name"],
                Ui.TableHead.SortBy(nameof(StepRow.Number))["Number"],
                Ui.TableHead.Class("w-10")[Markup.Span.Class("sr-only")["Actions"]]]],
            Ui.TableBody.Rows(Rows, Line, empty: "No row yet.")],
        Ui.Pagination.For(Rows),
        P.Id("deleted")[$"deleted={_deleted}"],
        Ui.Field.Bind(() => _pick.Day),
        P.Id("picked")[$"picked={_pick.Day:yyyy-MM-dd}"]];

    private Component Line(StepRow row) => Ui.TableRow.Key(row.Id)[
        Ui.TableCell[row.Name],
        Ui.TableCell[row.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)],
        Ui.TableCell[
            Ui.DropdownMenu[
                Ui.DropdownMenuTrigger[Ui.Button.Ghost.IconSm.Aria("label", "Row menu")[Lucide.Ellipsis]],
                Ui.DropdownMenuContent[Ui.DropdownMenuItem.Key("delete").Delete(() => _deleted = row.Name, row.Name)]]]];

    private sealed class Pick
    {
        public DateOnly? Day { get; set; }
    }
}
