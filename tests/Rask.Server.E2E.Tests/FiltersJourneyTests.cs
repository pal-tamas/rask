using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A list's filters as a reader uses them: the panel opened by its button, a pick and a typed search applied as
///     they are made, each said by a badge above the list, one taken off by its cross and the rest by "Clear all" —
///     and the address saying all of it, the list's own sort kept throughout.
/// </summary>
/// <remarks>
///     Two journeys. The first walks the panel, a cross and "Clear all" on one load, then on a load of a filtered
///     address watches the rows turn to skeleton rows in the task of a pick and of a cross. The second holds the
///     socket's replies so a cross is pressed on a page the server has already rendered past. What an address alone
///     decides — the badges a shared address opens on, a filter change taking the page out of the address and a pager
///     back to its first page — is the server's render, proven in <c>UiFiltersTests</c> and <c>UiFiltersFirstPageTests</c>.
/// </remarks>
public sealed partial class FiltersJourneyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Panel = "dialog[data-ui-flyout]";

    // Whether the table's rows were skeleton rows in the task of the reader's press, after every listener of the page's.
    private const string WatchThePress =
        """
        () => {
            window.__skeletonAtPress = false;
            const skeleton = () => !!document.querySelector('[data-rask-skeleton][data-skeleton], [data-rask-skeleton] [data-skeleton]');
            const pressed = () => { window.__skeletonAtPress = window.__skeletonAtPress || skeleton(); };
            window.addEventListener('click', pressed);
            window.addEventListener('change', pressed);
        }
        """;

    private static async Task<bool> SkeletonAtPressAsync(IPage page, Func<Task> press)
    {
        await page.EvaluateAsync(WatchThePress);
        await press();
        return await page.EvaluateAsync<bool>("() => window.__skeletonAtPress");
    }

    private static ILocator Badge(IPage page, string words) =>
        page.Locator("[data-ui-filters-badges] [data-ui-badge]").Filter(new() { HasTextString = words });

    // A pick reads the rows again, and the page renders once more when they arrive. A search typed meanwhile on a line
    // slower than that render is read from the page before it, and the field's handler — made again with what the
    // field's render worked out, which it never reads — was judged stale and the search went nowhere (#1430).
    [Fact]
    public async Task A_search_typed_on_a_slow_line_while_the_rows_are_read_again_reaches_the_address()
    {
        await using var session = await HookSession.OpenAsync<FiltersJourneyApp>(playwright, path: "/filters-journey?sort=name",
            services: services => services.AddSingleton(FiltersJourneyRows.AfterAWhile), beforeLoad: SlowUplink.Install,
            journey: nameof(FiltersJourneyTests) + ".SlowLine");
        var page = session.Page;
        await session.HooksLoadedAsync();

        await session.StepAsync("a search typed while the picked driver's rows arrive reaches the address on a slow line", async () =>
        {
            await page.ClickAsync("[data-ui-filters] [data-ui-modal-trigger] button");
            await page.Locator(Panel + " [data-ui-select-button]").ClickAsync();
            await page.Locator(Panel + " [data-ui-option]").Filter(new() { HasTextString = "Bob Ross" }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new Regex(@"driver=bob"));
            // Later than the render the rows' arrival makes (400 ms after the pick), within the two pages an event outlives.
            await SlowUplink.SlowAsync(page, 300);
            await page.FillAsync(Panel + " #f-search", "tea");

            await Expect(page).ToHaveURLAsync(new Regex(@"q=tea"));
            await Expect(page.Locator("#rows")).ToHaveTextAsync("bob · tea · name");
        });
    }

    [Fact]
    public async Task A_reader_filters_the_list_takes_one_filter_off_and_clears_the_rest_while_the_sort_stays()
    {
        await using var session = await HookSession.OpenAsync<FiltersJourneyApp>(playwright, path: "/filters-journey?sort=name", services: services =>
        {
            services.AddSingleton(FiltersJourneyRows.AfterAWhile);
        }, journey: nameof(FiltersJourneyTests));
        var page = session.Page;

        await session.StepAsync("the panel opened by its button applies a pick and a typed search as they are made", async () =>
        {
            await Expect(page.Locator(Panel + " [data-ui-select-button]")).ToHaveCountAsync(0);

            await page.ClickAsync("[data-ui-filters] [data-ui-modal-trigger] button");
            await page.Locator(Panel + " [data-ui-select-button]").ClickAsync();
            await page.Locator(Panel + " [data-ui-option]").Filter(new() { HasTextString = "Bob Ross" }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new Regex(@"driver=bob"));
            await page.FillAsync(Panel + " #f-search", "tea");
            await Expect(page).ToHaveURLAsync(new Regex(@"q=tea"));
            await page.Locator(Panel + " button").Filter(new() { HasTextString = "Close" }).ClickAsync();

            await Expect(page.Locator(Panel)).Not.ToHaveAttributeAsync("open", "");
            await Expect(Badge(page, "Driver: Bob Ross")).ToBeVisibleAsync();
            await Expect(Badge(page, "Search: tea")).ToBeVisibleAsync();
            await Expect(page.Locator("#rows")).ToHaveTextAsync("bob · tea · name");
            await Expect(page.Locator("[data-ui-filters] [data-ui-modal-trigger] button span span")).ToHaveTextAsync("2");
        });

        await session.StepAsync("a badge's cross takes its filter off and keeps the search and the sort", async () =>
        {
            await page.ClickAsync("[aria-label='Remove filter Driver']");

            await Expect(Badge(page, "Driver: Bob Ross")).ToHaveCountAsync(0);
            Assert.Contains("q=tea", page.Url, StringComparison.Ordinal);
            Assert.Contains("sort=name", page.Url, StringComparison.Ordinal);
            Assert.DoesNotContain("driver=", page.Url, StringComparison.Ordinal);
        });

        await session.StepAsync("Clear all takes the rest off and keeps the sort", async () =>
        {
            await page.ClickAsync("[data-ui-filters] [data-ui-modal-trigger] button");
            await page.Locator(Panel + " [data-ui-select-button]").ClickAsync();
            await page.Locator(Panel + " [data-ui-option]").Filter(new() { HasTextString = "Ada Lovelace" }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new Regex(@"driver=ada"));
            await page.Locator(Panel + " button").Filter(new() { HasTextString = "Close" }).ClickAsync();
            await page.Locator("[data-ui-filters-badges] button").Filter(new() { HasTextString = "Clear all" }).ClickAsync();

            await Expect(page).ToHaveURLAsync(new Regex(@"/filters-journey\?sort=name$"));
            await Expect(page.Locator("[data-ui-filters-badges]")).ToHaveCountAsync(0);
            await Expect(page.Locator("#rows")).ToHaveTextAsync("anyone · · name");
        });

        await session.StepAsync("a pick and a badge taken off turn the rows into skeleton rows in the task of the press", async () =>
        {
            await page.GotoAsync(session.BaseUrl + "/filters-journey?driver=ada&sort=name");
            await Expect(page.Locator("[data-rask-skeleton] table tbody tr").First).ToContainTextAsync("order for ada");
            var table = await page.Locator("[data-rask-skeleton] table").GetAttributeAsync("id");
            await page.ClickAsync("[data-ui-filters] [data-ui-modal-trigger] button");
            await page.Locator(Panel + " [data-ui-select-button]").ClickAsync();
            var fields = await page.Locator(Panel + " .space-y-6 > .space-y-6").GetAttributeAsync("aria-controls");

            var atPick = await SkeletonAtPressAsync(page, () => page.Locator(Panel + " [data-ui-option]").Filter(new() { HasTextString = "Bob Ross" }).ClickAsync());
            await Expect(page.Locator("[data-rask-skeleton] table tbody tr").First).ToContainTextAsync("order for bob");
            await page.Locator(Panel + " button").Filter(new() { HasTextString = "Close" }).ClickAsync();
            var atCross = await SkeletonAtPressAsync(page, () => page.ClickAsync("[aria-label='Remove filter Driver']"));
            await Expect(page.Locator("[data-rask-skeleton] table tbody tr").First).ToContainTextAsync("order for anyone");

            Assert.True(atPick, "the rows were not skeleton rows in the task of the pick");
            Assert.True(atCross, "the rows were not skeleton rows in the task of the badge's cross");
            Assert.NotNull(table);
            Assert.Equal(table, fields);
        });
    }

    // The press on a badge's cross leaves before the page has answered the panel's closing, so it is read from the
    // page that still had the panel's fields in it — and reaches a server that has since rendered that closing and
    // then the rows that arrived: two pages later. The rows arrive when the test lets them, once the replies are
    // held: on a clock they could land before the hold, and then no held reply would ever carry them.
    [Fact]
    public async Task A_cross_pressed_before_the_page_answered_the_panel_closing_still_takes_its_filter_off()
    {
        var rows = FiltersJourneyRows.WhenLetGo();
        SocketHello? hello = null;
        await using var session = await HookSession.OpenAsync<FiltersJourneyApp>(playwright, path: "/filters-journey?sort=name", services: services =>
        {
            services.AddSingleton(rows);
        }, beforeLoad: page =>
        {
            hello = SocketHello.Watch(page);
            return HeldReplies.Install(page);
        }, journey: nameof(FiltersJourneyTests) + "-held");
        var page = session.Page;

        await session.StepAsync("a pick and a typed search filter the list", async () =>
        {
            await hello!.SentAsync();
            await page.ClickAsync("[data-ui-filters] [data-ui-modal-trigger] button");
            await page.Locator(Panel + " [data-ui-select-button]").ClickAsync();
            await page.Locator(Panel + " [data-ui-option]").Filter(new() { HasTextString = "Bob Ross" }).ClickAsync();
            await Expect(page).ToHaveURLAsync(new Regex(@"driver=bob"));
            await page.FillAsync(Panel + " #f-search", "tea");
            await Expect(page).ToHaveURLAsync(new Regex(@"q=tea"));
            await Expect(page.Locator("#rows")).ToHaveTextAsync("bob · tea · name");
        });

        await session.StepAsync("a cross pressed before the page answered the panel's closing still takes its filter off", async () =>
        {
            await HeldReplies.HoldAsync(page);
            await page.Locator(Panel + " button").Filter(new() { HasTextString = "Close" }).ClickAsync();
            await Expect(page.Locator(Panel)).Not.ToHaveAttributeAsync("open", "");
            await HeldReplies.UntilAnyHeldAsync(page);
            rows.LetGo();
            await HeldReplies.UntilHeldAsync(page, "order for bob 1");
            await page.ClickAsync("[aria-label='Remove filter Driver']");
            await HeldReplies.ReleaseAsync(page);

            await Expect(Badge(page, "Driver: Bob Ross")).ToHaveCountAsync(0);
            await Expect(page).ToHaveURLAsync(new Regex(@"/filters-journey\?sort=name&q=tea$"));
        });
    }
}

/// <summary>The app: its router, and nothing else.</summary>
public sealed partial class FiltersJourneyApp : Component
{
    protected override Component? HeadAssets => [Markup.Title["filters"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

/// <summary>An orders list filtered by its address: a driver, a period and a search, and a sort that is no filter.</summary>
[Route("/filters-journey")]
public sealed partial class FiltersJourneyPage(FiltersJourneyRows rows) : Component
{
    [QueryParam] public string? Driver { get; set; }

    [QueryParam] public UiDateRange? Period { get; set; }

    [QueryParam("q")] public string? Search { get; set; }

    [QueryParam] public string? Sort { get; set; }

    [QueryParam] public int? Page { get; set; }

    protected override Component? Render()
    {
        var filters = Ui.Filters[
            Ui.Select.Bind(() => Driver).Label("Driver").Listbox.Clearable().Placeholder("Anyone")[
                Ui.SelectOption.Value("ada")["Ada Lovelace"],
                Ui.SelectOption.Value("bob")["Bob Ross"]
            ],
            Ui.DatePicker.Range.Bind(() => Period).Label("Period").Locale("en-US").Clearable(),
            Ui.Input.Bind(() => Search).Label("Search")
        ];

        return Main.Class("p-6 space-y-4")[
            filters,
            filters.Badges,
            P.Id("rows")[string.Join(" · ", Driver ?? "anyone", Search ?? string.Empty, Sort ?? string.Empty)],
            P.Id("count")[filters.Active.ToString(CultureInfo.InvariantCulture)],
            Ui.Table.Of(Orders).Class("w-full").Paginate(
                Ui.Pagination.Paginator(new UiPaginator { Page = Page ?? 1, PerPage = 3, Total = 15 }).Href(page => Link(page)))[
                Ui.TableColumns[Ui.TableColumn["Order"]],
                Ui.TableRows[(Orders.Data ?? []).Select(order => Ui.TableRow.Key(order)[Ui.TableCell[order]])]
            ]
        ];
    }

    // Each page's address, as the app writes it: the first with no page in it.
    private RouteUrl Link(int page)
    {
        KeyValuePair<string, string?>[] query =
        [
            new("driver", Driver),
            new("q", Search),
            new("page", page == 1 ? null : page.ToString(CultureInfo.InvariantCulture)),
            new("sort", Sort),
        ];

        return "/filters-journey?" + string.Join('&', query.Where(pair => pair.Value is not null).Select(pair => pair.Key + "=" + Uri.EscapeDataString(pair.Value!)));
    }

    // The rows, read again — slowly enough to be seen — whenever the address changes what they are filtered by.
    private Query<string[]> Orders => Query(async ct =>
    {
        // Keyed by the driver and the search, as the app's read is, though these rows only say the driver.
        var (driver, _) = (Driver, Search);
        await rows.Arrive(ct);
        return Enumerable.Range(1, 3).Select(n => $"order for {driver ?? "anyone"} {n}").ToArray();
    });
}

/// <summary>When the orders page's rows arrive: a little after they are asked for, or when a test lets them.</summary>
public sealed class FiltersJourneyRows
{
    private readonly TaskCompletionSource? _letGo;

    private FiltersJourneyRows(TaskCompletionSource? letGo) => _letGo = letGo;

    /// <summary>Rows that arrive slowly enough for their skeleton to be seen.</summary>
    public static FiltersJourneyRows AfterAWhile => new(null);

    /// <summary>Rows that wait for <see cref="LetGo" />, then arrive at once — every read since, too.</summary>
    public static FiltersJourneyRows WhenLetGo() => new(new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously));

    /// <summary>Lets the rows asked for arrive.</summary>
    public void LetGo() => _letGo?.TrySetResult();

    /// <summary>Completes when rows asked for now arrive.</summary>
    public Task Arrive(CancellationToken cancellationToken) =>
        _letGo is null ? Task.Delay(TimeSpan.FromMilliseconds(400), cancellationToken) : _letGo.Task.WaitAsync(cancellationToken);
}
