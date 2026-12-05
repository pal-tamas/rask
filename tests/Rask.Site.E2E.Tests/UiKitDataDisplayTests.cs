using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The kit's data display components on their pages in the UI tab, in a browser — the size check no markup
///     assertion can make, and the state changes no static render can show. A journey per page, over one load of it
///     (the table's twice: once on a desktop, once on a phone).
/// </summary>
/// <remarks>
///     What the accordion renders — no handler on an item nobody listens to, <c>aria-disabled</c> on a disabled heading —
///     is <c>Rask.Ui.Tests</c>' <c>UiAccordionTests</c>.
/// </remarks>
public sealed class UiKitDataDisplayTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    // A computed colour in sRGB whatever colour space the sheet states it in.
    private const string InSrgb =
        "el => { const c = document.createElement('canvas').getContext('2d'); c.fillStyle = getComputedStyle(el).color; "
        + "c.fillRect(0, 0, 1, 1); const [r, g, b] = c.getImageData(0, 0, 1, 1).data; return `rgb(${r}, ${g}, ${b})`; }";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_badge_is_drawn_as_Flux_draws_it_pressed_and_removed_and_every_avatar_example_has_a_real_size() => RunAsync(async () =>
    {
        await OpenUiPageAsync("badge", "Badge");

        // First, while every badge is still there to count.
        await StepAsync("a badge is drawn as Flux draws it", async () =>
        {
            var scope = Page.Locator("[data-testid^='ui-badge-']");
            var lime = Page.Locator("[data-testid='ui-badge-intro'] [data-ui-badge]");

            // Every example on Flux's page: 1 + 3 sizes + 3 icons + 1 rounded + 1 button + 3 removable
            // + 18 colours + 18 solid + 1 inset.
            await Expect(scope.Locator("[data-ui-badge]")).ToHaveCountAsync(49);
            await Expect(lime).ToHaveTextAsync("New");
            var drawn = await lime.EvaluateAsync<string[]>(
                "el => { const s = getComputedStyle(el); return [s.borderTopLeftRadius, s.paddingLeft, s.paddingTop, s.fontSize, s.fontWeight, s.height]; }");
            Assert.Equal(["6px", "8px", "4px", "14px", "500", "28px"], drawn);
            var fill = await lime.EvaluateAsync<string>("el => getComputedStyle(el).backgroundColor");
            Assert.Contains("0.25", fill, StringComparison.Ordinal);
        });

        await StepAsync("a badge set into a heading does not make its line taller", async () =>
        {
            var heading = Page.Locator("[data-testid='ui-badge-inset'] > div");
            var badge = heading.Locator("[data-ui-badge]");

            // 28px of badge in a 24px line: the inset gives the padding back as a negative margin.
            var heights = await heading.EvaluateAsync<double[]>(
                "el => [el.getBoundingClientRect().height, el.querySelector('[data-ui-badge]').getBoundingClientRect().height]");
            await Expect(badge).ToHaveTextAsync("New");
            Assert.Equal(24, heights[0]);
            Assert.Equal(28, heights[1]);
        });

        await StepAsync("a badge as a button is pressed and a removable one is removed", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-badge-close']");
            var amount = Page.Locator("[data-testid='ui-badge-button'] button[data-ui-badge]");

            await Expect(amount).ToHaveTextAsync("Amount 1");
            await amount.ClickAsync();
            await Expect(amount).ToHaveTextAsync("Amount 2");

            await Expect(scope.Locator("[data-ui-badge-close]")).ToHaveCountAsync(3);
            await scope.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Remove Editor" }).ClickAsync();
            await Expect(scope.Locator("[data-ui-badge-close]")).ToHaveCountAsync(2);
            await Expect(scope.GetByText("Editor")).ToHaveCountAsync(0);
        });

        await StepAsync("every avatar example renders with a real size", async () =>
        {
            await OpenUiPageAsync("avatar", "Avatar");

            await RealSize.EveryExampleAsync(
                Page, "ui-avatar|ui-avatar-tooltip|ui-avatar-initials|ui-avatar-sizes|ui-avatar-icon|ui-avatar-colors|ui-avatar-auto|ui-avatar-circle|ui-avatar-badge|ui-avatar-groups|ui-avatar-as-button");
        });
    });

    [Fact]
    public Task An_accordion_is_reached_from_its_old_pages_and_opens_by_pointer_and_keys_one_at_a_time_over_a_quarter_second() => RunAsync(async () =>
    {
        await StepAsync("the old data display page sends the reader on to the accordion page", () =>
            OldPageSendsTheReaderOnAsync("data-display", "accordion", "Accordion"));

        // The old tree page goes on to the accordion page as it mounts, so the rest of the journey is on the page it reaches.
        await StepAsync("the old tree page sends the reader on to the accordion page", async () =>
        {
            await OldPageSendsTheReaderOnAsync("tree", "accordion", "Accordion");
            await WaitForInteractiveAsync();
        });

        // First, before any item is touched: what the page arrives with.
        await StepAsync("the expanded item is open as the page loads and a reversed chevron leads its heading", async () =>
        {
            var expanded = Page.Locator("[data-testid='ui-accordion-expanded']");
            var reversed = Heading(Page.Locator("[data-testid='ui-accordion-reverse']"), "What's your refund policy?");

            var chevron = (await ShownChevron(reversed).BoundingBoxAsync())!;
            var text = (await reversed.Locator("span").BoundingBoxAsync())!;

            await Expect(expanded.GetByText("special discounts for bulk orders")).ToBeVisibleAsync();
            await Expect(expanded.Locator("details[open]")).ToHaveCountAsync(1);
            Assert.Equal(text.X, chevron.X + chevron.Width + 8, 1);
        });

        await StepAsync("every accordion example renders with a real size", () =>
            RealSize.EveryExampleAsync(
                Page, "ui-accordion-basic|ui-accordion-shorthand|ui-accordion-transition|ui-accordion-findable|ui-accordion-disabled|ui-accordion-exclusive|ui-accordion-expanded|ui-accordion-reverse"));

        await StepAsync("an item opens with a click and with Enter and Space, the browser doing all three", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-accordion-basic']");
            var heading = Heading(scope, "What's your refund policy?");
            var content = scope.GetByText("30-day money-back guarantee");
            await Expect(content).ToBeHiddenAsync();

            await heading.ClickAsync();
            await Expect(content).ToBeVisibleAsync();
            await heading.PressAsync("Enter");
            await Expect(content).ToBeHiddenAsync();
            await heading.PressAsync("Space");

            await Expect(content).ToBeVisibleAsync();
            Assert.Equal("rgb(39, 39, 42)", await ShownChevron(heading).EvaluateAsync<string>(InSrgb));
        });

        await StepAsync("an exclusive accordion keeps one item open", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-accordion-exclusive']");
            var refund = scope.GetByText("30-day money-back guarantee");
            var bulk = scope.GetByText("special discounts for bulk orders");

            await Heading(scope, "What's your refund policy?").ClickAsync();
            await Expect(refund).ToBeVisibleAsync();
            await Heading(scope, "Do you offer any discounts").ClickAsync();

            await Expect(bulk).ToBeVisibleAsync();
            await Expect(refund).ToBeHiddenAsync();
            await Expect(scope.Locator("details[open]")).ToHaveCountAsync(1);
        });

        await StepAsync("a disabled item cannot be opened, is drawn dimmed and Tab passes over it", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-accordion-disabled']");
            var disabled = Heading(scope, "Do you offer PPP discounts?");

            await disabled.ClickAsync(new LocatorClickOptions { Force = true });
            await Heading(scope, "What's your refund policy?").FocusAsync();
            await Page.Keyboard.PressAsync("Tab");

            await Expect(scope.Locator("details[open]")).ToHaveCountAsync(0);
            await Expect(Heading(scope, "How do I track my order?")).ToBeFocusedAsync();
            Assert.Equal("rgb(159, 159, 169)", await disabled.EvaluateAsync<string>(InSrgb));
        });

        await StepAsync("a transitioning accordion opens over a quarter of a second on Tailwind's curve", ATransitioningItemOpensOverAQuarterSecondAsync);
    });

    [Fact]
    public Task A_card_draws_its_parts_as_Flux_does_and_lays_its_facts_side_by_side_or_one_under_another_by_width() => RunAsync(async () =>
    {
        await OpenUiPageAsync("card", "Card");

        await StepAsync("a card draws its parts as Flux does", async () =>
        {
            var profile = Page.Locator("[data-testid='ui-card-profile'] [data-ui-card][data-ui-card-body-variant='inset'][data-ui-card-size='lg']");
            var body = profile.Locator("> [data-ui-card-body]");

            // The inset body is its own panel: four pixels in from the card, with corners four pixels tighter.
            await Expect(profile).ToHaveCSSAsync("border-radius", "16px");
            await Expect(profile).ToHaveCSSAsync("padding", "4px");
            await Expect(body).ToHaveCSSAsync("border-radius", "12px");
            await Expect(profile.Locator("> [data-ui-card-header] [data-ui-card-heading]")).ToHaveTextAsync("Profile");
        });

        await StepAsync("on a wide screen a card's facts lie side by side", () => CardFactsLieAsync(1280, 720));

        await StepAsync("on a phone a card's facts lie one under another", () => CardFactsLieAsync(390, 844));
    });

    [Fact]
    public Task A_chart_is_drawn_for_its_box_shows_a_rows_values_on_hover_marks_a_pies_slice_and_is_drawn_again_on_a_phone() => RunAsync(async () =>
    {
        await OpenUiPageAsync("chart", "Chart");
        var charts = Page.Locator("[data-testid^=ui-chart-] [data-ui-chart]");
        var chart = charts.First;

        await StepAsync("every chart example renders with a real size", () =>
            RealSize.EveryExampleAsync(
                Page, "ui-chart-line|ui-chart-points|ui-chart-area|ui-chart-lines|ui-chart-bar|ui-chart-horizontal|ui-chart-grouped|ui-chart-stacked|ui-chart-pie|ui-chart-slices|ui-chart-summary|ui-chart-sparkline"));

        await StepAsync("a chart draws its line for its own box and shows a row's values on hover", async () =>
        {
            await chart.ScrollIntoViewIfNeededAsync();
            await Expect(chart).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            // The drawing fills the box its aspect class gave it, and the line has a real colour: a class the sheet
            // never compiled would leave the path there and invisible.
            var plot = chart.Locator("svg");
            var box = (await plot.BoundingBoxAsync())!;
            Assert.True(box.Height > 80 && box.Width > 200, $"the plot is {box.Width}x{box.Height}");
            var stroke = await plot.Locator("path[stroke-linecap=round]").EvaluateAsync<string>("p => getComputedStyle(p).stroke");
            Assert.NotEqual("none", stroke);
            Assert.DoesNotContain("0, 0, 0", stroke, StringComparison.Ordinal);

            // Drawn for the box it has: the browser measured it and the chart was drawn again in its units.
            const string drawnForItsBox = "c => { const s = c.querySelector('svg'), v = s.getAttribute('viewBox').split(' ').map(Number), b = s.getBoundingClientRect(); return Math.abs(v[2] - b.width) < 0.5 && Math.abs(v[3] - b.height) < 0.5; }";
            await Page.WaitForFunctionAsync("() => (" + drawnForItsBox + ")(document.querySelector('[data-testid^=ui-chart-] [data-ui-chart]'))");

            // And so is every other drawing on the page: none is given a size, each is measured, and all of them are
            // drawn — the line charts, the bars, the pies in their viewports and the sparklines alike.
            await Page.WaitForFunctionAsync(
                "() => { const layers = [...document.querySelectorAll('[data-testid^=ui-chart-] [data-rask-measure]')]; "
                + "return layers.length > 8 && layers.every(l => { const s = l.parentElement.querySelector('svg'); "
                + "if (!s) return false; const v = s.getAttribute('viewBox').split(' ').map(Number), b = s.getBoundingClientRect(); "
                + "return Math.abs(v[2] - b.width) < 0.5 && Math.abs(v[3] - b.height) < 0.5; }); }");

            // One tooltip and one cursor for all sixteen rows, unseen until the pointer is over the plot.
            var tooltip = chart.Locator("[data-rask-plot-tooltip]");
            var cursor = chart.Locator("[data-rask-plot-area] > div");
            await Expect(tooltip).ToHaveCountAsync(1);
            await Expect(tooltip).ToHaveCSSAsync("opacity", "0");
            await Expect(cursor).ToBeHiddenAsync();

            // The seventh of sixteen rows is six fifteenths of the way across the plot area.
            var area = (await chart.Locator("[data-rask-plot-area]").BoundingBoxAsync())!;
            await Page.Mouse.MoveAsync((float)(area.X + (area.Width * 6 / 15) + 2), (float)(area.Y + (area.Height / 2)));

            await Expect(tooltip).ToHaveCSSAsync("opacity", "1");
            await Expect(tooltip).ToContainTextAsync("Visitors");
            await Expect(tooltip).ToContainTextAsync("300");
            await Expect(cursor).ToBeVisibleAsync();
            var line = (await cursor.BoundingBoxAsync())!;
            Assert.InRange(line.X + (line.Width / 2), area.X + (area.Width * 6 / 15) - 1, area.X + (area.Width * 6 / 15) + 1);

            await Page.Mouse.MoveAsync((float)area.X - 30, (float)area.Y - 30);

            await Expect(tooltip).ToHaveCSSAsync("opacity", "0");
            await Expect(cursor).ToBeHiddenAsync();
        });

        await StepAsync("a pie's hovered slice is marked and a summary reads the row under the pointer", async () =>
        {
            var pie = charts.Filter(new LocatorFilterOptions { Has = Page.Locator("svg path[data-rask-plot-row]") }).First;
            var summary = charts.Filter(new LocatorFilterOptions { Has = Page.Locator("slot") }).First;
            await pie.ScrollIntoViewIfNeededAsync();

            var box = (await pie.Locator("svg").BoundingBoxAsync())!;
            await Page.Mouse.MoveAsync((float)(box.X + (box.Width * 0.6)), (float)(box.Y + (box.Height * 0.3)));

            await Expect(pie.Locator("svg path[data-active]")).ToHaveCountAsync(1);
            await Expect(pie.Locator("svg path[data-inactive]")).ToHaveCountAsync(2);

            await summary.ScrollIntoViewIfNeededAsync();
            var today = summary.Locator("slot").First;
            await Expect(today).ToHaveTextAsync("$3,239.00");
            var plot = (await summary.Locator("[data-rask-plot-area]").BoundingBoxAsync())!;
            await Page.Mouse.MoveAsync((float)plot.X + 2, (float)(plot.Y + (plot.Height / 2)));

            await Expect(today).ToHaveTextAsync("$299.00");
            await Expect(pie.Locator("svg path[data-active]")).ToHaveCountAsync(0);
        });

        // Last: it narrows the window for good.
        await StepAsync("a chart is drawn again for its box when the window is narrowed to a phone", async () =>
        {
            await chart.ScrollIntoViewIfNeededAsync();
            const string widths = "() => { const s = document.querySelector('[data-testid^=ui-chart-] [data-ui-chart] svg'); return [Number(s.getAttribute('viewBox').split(' ')[2]), s.getBoundingClientRect().width]; }";
            await Page.WaitForFunctionAsync("() => { const [drawn, box] = (" + widths + ")(); return Math.abs(drawn - box) < 0.5; }");
            var wide = await Page.EvaluateAsync<double[]>(widths);

            await Page.SetViewportSizeAsync(390, 800);
            await Page.WaitForFunctionAsync("was => { const [drawn, box] = (" + widths + ")(); return box < was && Math.abs(drawn - box) < 0.5; }", wide[1]);
            var label = await chart.Locator("svg text").First.EvaluateAsync<string>("t => getComputedStyle(t).fontSize + ' ' + t.getBoundingClientRect().height.toFixed(0)");

            // Its labels are 12px text there too: a drawing scaled down from the wide one would have shrunk them.
            Assert.StartsWith("12px 1", label, StringComparison.Ordinal);
        });
    });

    [Fact]
    public Task On_a_desktop_the_tables_sort_page_wait_fold_out_keep_their_columns_and_keep_a_list_in_the_address() => RunAsync(async () =>
    {
        // The old page goes on to the table page as it mounts, so the journey's one load is that page's.
        await StepAsync("the old data grid page sends the reader on to the table page", async () =>
        {
            await OldPageSendsTheReaderOnAsync("data-grid", "table", "Table");
            await WaitForInteractiveAsync();
        });

        await StepAsync("every table example renders with a real size", () =>
            RealSize.EveryExampleAsync(
                Page, "ui-table-intro|ui-table-sortable|ui-table-bleed|ui-table-sticky|ui-table-stable|ui-table-of-query|ui-table-waits|ui-table-widths|ui-table-actions|ui-table-for|ui-table-list"));

        await StepAsync("a sortable heading sorts the rows and turns round on a second click", async () =>
        {
            var table = Page.Locator("#ui-orders");
            var amount = table.Locator("th").Filter(new LocatorFilterOptions { HasText = "Amount" });
            var firstAmount = table.Locator("tbody tr").First.Locator("td").Last;
            await table.ScrollIntoViewIfNeededAsync();

            // Sorted by date at first, so the Amount heading keeps its chevron hidden until it is hovered.
            await Expect(amount.Locator("button div div")).ToHaveCSSAsync("opacity", "0");

            await amount.GetByRole(AriaRole.Button).ClickAsync();

            await Expect(firstAmount).ToHaveTextAsync("$12.00");

            // The cell is the target, not only the button inside it: Flux's click lands on the heading.
            await amount.ClickAsync(new LocatorClickOptions { Position = new Position { X = 2, Y = 2 } });

            await Expect(firstAmount).ToHaveTextAsync("$313.00");
            await Expect(table.Locator("tbody tr")).ToHaveCountAsync(4);
        });

        await StepAsync("a table bound to the rows' members names, writes, aligns and drops its columns", async () =>
        {
            var table = Page.Locator("#ui-tanks");
            await table.ScrollIntoViewIfNeededAsync();

            // The headings are the members' [Display] names; the [ScaffoldColumn(false)] code has no column.
            await Expect(table.Locator("thead th")).ToHaveTextAsync(["Tank", "Fuel", "Size (L)", "In stock (L)", "Inspected", "Shared"]);
            var first = table.Locator("tbody tr").First.Locator("td");
            await Expect(first).ToHaveCountAsync(6);
            // Written for the reader: the enum's label, the number grouped in the reader's culture, "not yet" for no day, Yes or No.
            var second = table.Locator("tbody tr").Nth(1).Locator("td");
            await Expect(first.Nth(1)).ToHaveTextAsync("Diesel");
            await Expect(second.Nth(1)).ToHaveTextAsync("Petrol (95)");
            await Expect(first.Nth(2)).ToHaveTextAsync(new Regex(@"^12\D000$"));
            await Expect(second.Nth(3)).ToHaveTextAsync(new Regex(@"^1\D200\D0$"));
            await Expect(second.Nth(4)).ToHaveTextAsync("not yet");
            await Expect(first.Nth(5)).ToHaveTextAsync("Yes");
            await Expect(second.Nth(5)).ToHaveTextAsync("No");

            // A number keeps to the end, the text to the start.
            Assert.Equal("end", await first.Nth(2).EvaluateAsync<string>("td => getComputedStyle(td).textAlign"));
            Assert.Equal("start", await first.Nth(0).EvaluateAsync<string>("td => getComputedStyle(td).textAlign"));
        });

        await StepAsync("a bleeding table sets its edge columns in by the gutter and a plain one keeps them flush", async () =>
        {
            const string paddings = "el => [...el.querySelectorAll('tr')].map(tr => [...tr.children].map(c => getComputedStyle(c).paddingLeft + ' ' + getComputedStyle(c).paddingRight).join('|'))";

            var bleeding = await Page.Locator("[data-testid='ui-table-bleed'] table[data-ui-table]").EvaluateAsync<string[]>(paddings);
            var plain = await Page.Locator("[data-testid='ui-table-intro'] table[data-ui-table]").EvaluateAsync<string[]>(paddings);

            // The example's box says [--ui-bleed:1rem]: its heading row and every row of cells start and end 16px in.
            Assert.All(bleeding, row => Assert.Equal("16px 12px|12px 12px|12px 16px", row));
            Assert.All(plain, row => Assert.Matches("^0px 12px\\|(12px 12px\\|)*12px 0px$", row));
        });

        await StepAsync("a sticky column stays put and casts its shadow only once scrolled", async () =>
        {
            var area = Page.Locator("[data-testid='ui-table-sticky'] div:has(> table[data-ui-table])");
            var id = area.Locator("tbody td").First;
            await area.ScrollIntoViewIfNeededAsync();
            const string shadow = "el => getComputedStyle(el, '::after').boxShadow";
            Assert.Equal("none", await id.EvaluateAsync<string>(shadow));

            await area.EvaluateAsync("el => el.scrollTo(60, 80)");

            // Scroll-driven, so it needs a frame to catch up.
            await Page.WaitForFunctionAsync(
                "el => getComputedStyle(el, '::after').boxShadow !== 'none'", await id.ElementHandleAsync());
            var offset = await id.EvaluateAsync<double>(
                "el => el.getBoundingClientRect().left - el.closest('table').parentElement.getBoundingClientRect().left");
            Assert.InRange(offset, -0.5, 0.5);
            var head = await area.Locator("thead").EvaluateAsync<double>(
                "el => el.getBoundingClientRect().top - el.closest('table').parentElement.getBoundingClientRect().top");
            Assert.InRange(head, -0.5, 0.5);
        });

        await StepAsync("a folded-out row is one cell across every column", async () =>
        {
            var table = Page.Locator("#utf-pumps");
            var rows = table.Locator("tbody tr");
            await table.ScrollIntoViewIfNeededAsync();
            await Expect(rows).ToHaveCountAsync(3);
            await Expect(rows.Nth(1).Locator("td")).ToHaveAttributeAsync("colspan", "3");

            await rows.Nth(2).GetByRole(AriaRole.Button).ClickAsync();

            await Expect(rows).ToHaveCountAsync(4, new() { Timeout = 10_000 });
            await Expect(rows.Nth(3).Locator("td[colspan='3']")).ToContainTextAsync("Pistol 3");
            var spans = await rows.Nth(3).Locator("td").EvaluateAsync<double[]>("td => [td.getBoundingClientRect().width, td.closest('table').getBoundingClientRect().width]");
            Assert.Equal(spans[1], spans[0], 0.5);
        });

        await StepAsync("two icon buttons fit side by side inside the six rem actions column", TwoIconButtonsFitTheActionsColumnAsync);

        await StepAsync("a whole cell keeps its day on one line on paper where a cut one wraps", AWholeCellKeepsItsDayOnOneLineAsync);

        await StepAsync("an invoice number fits its eight rem code column whole", AnInvoiceNumberFitsItsCodeColumnAsync);

        await StepAsync("a query table shows skeleton rows of its rows' size from the press until the next page is back", async () =>
        {
            // The WebAssembly host's half of Ui.Table.Of(query): the press shows skeleton rows of the rows' own size at
            // once, the headings stay, and the next page's rows replace them when its 1.2 s read is back.
            var scope = Page.Locator("[data-testid='ui-table-of-query']");
            var first = scope.Locator("#ui-invoices-of tbody tr").First;
            await scope.ScrollIntoViewIfNeededAsync();
            await Expect(first).ToContainTextAsync("INV-0001", new() { Timeout = 15_000 });
            await Page.EvaluateAsync(
                """
                () => {
                    const box = document.querySelector('#ui-invoices-of').closest('[data-rask-skeleton]');
                    const body = () => box.querySelector('tbody');
                    const seen = window.__ofQuery = { height: body().getBoundingClientRect().height, rows: 5, heights: [], atPress: false, watching: true };
                    const tick = () => {
                        if (!seen.watching) return;
                        seen.rows = Math.min(seen.rows, body().querySelectorAll(':scope > tr').length);
                        seen.heights.push(body().getBoundingClientRect().height);
                        requestAnimationFrame(tick);
                    };
                    requestAnimationFrame(tick);
                    window.addEventListener('click', () => { seen.atPress = box.hasAttribute('data-skeleton'); }, { once: true });
                }
                """);

            await scope.Locator("button[aria-label^='Next']:visible").ClickAsync();
            await Expect(first).ToContainTextAsync("INV-0006", new() { Timeout = 15_000 });
            await Expect(scope.Locator("[data-skeleton]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });

            // The watch stops here, so the steps after this one, which scroll and page other tables, are not measured.
            var seen = await Page.EvaluateAsync<JsonElement>("() => { window.__ofQuery.watching = false; return window.__ofQuery; }");
            Assert.True(seen.GetProperty("atPress").GetBoolean(), "the skeleton was not up in the task of the press.");
            Assert.Equal(5, seen.GetProperty("rows").GetInt32());
            var height = seen.GetProperty("height").GetDouble();
            Assert.All(seen.GetProperty("heights").EnumerateArray(), paint => Assert.InRange(paint.GetDouble(), height - 1, height + 1));
            await Expect(scope.Locator("thead")).ToHaveCountAsync(1);
        });

        await Page.SetViewportSizeAsync(1920, 1080);

        await StepAsync("on a wide screen the columns keep their widths through paging, sorting and an empty list", () => ColumnsKeepTheirWidthsAsync(1920));

        await StepAsync("on a wide screen a slow next page keeps its rows, dims them and swaps them when the read is back", ASlowNextPageKeepsItsRowsAsync);

        await Page.SetViewportSizeAsync(1280, 720);

        // Last: it writes the list's sort and page into the address.
        await StepAsync("a list page keeps its sort and page in the address and steps back past its end", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-table-list']");
            var rows = scope.Locator("#ui-suppliers tbody tr");
            var deletes = scope.Locator("button[aria-label^='Delete ']");
            await scope.ScrollIntoViewIfNeededAsync();

            await scope.Locator("th", new() { HasText = "City" }).Locator("button").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex(@"\?sort=city$"), new() { Timeout = 15_000 });
            await scope.Locator("th", new() { HasText = "City" }).Locator("button").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex(@"^(?=.*[?&]sort=city)(?=.*[?&]dir=descending)(?!.*page=)"), new() { Timeout = 15_000 });
            await Expect(rows.First).ToContainTextAsync("Tirana");
            await scope.Locator("[data-ui-pagination] a[aria-label^='Next']:visible").ClickAsync();
            await scope.Locator("[data-ui-pagination] a[aria-label^='Next']:visible").ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex(@"^(?=.*[?&]sort=city)(?=.*[?&]dir=descending).*[?&]page=3$"), new() { Timeout = 15_000 });
            await Expect(rows).ToHaveCountAsync(2);
            await deletes.First.ClickAsync();
            await Expect(rows).ToHaveCountAsync(1);
            await deletes.First.ClickAsync();
            await Expect(Page).ToHaveURLAsync(new Regex(@"^(?=.*[?&]sort=city)(?=.*[?&]dir=descending).*[?&]page=2$"), new() { Timeout = 15_000 });
            await Expect(rows).ToHaveCountAsync(5);

            await scope.Locator("input[placeholder='Search suppliers']").FillAsync("zzz");
            await scope.Locator("input[placeholder='Search suppliers']").PressAsync("Tab");
            await Expect(rows).ToHaveTextAsync(["No supplier matches the search."], new() { Timeout = 15_000 });
            Assert.DoesNotContain("page=", Page.Url, StringComparison.Ordinal);
            await scope.Locator("input[placeholder='Search suppliers']").FillAsync("");
            await scope.Locator("input[placeholder='Search suppliers']").PressAsync("Tab");
            await scope.GetByRole(AriaRole.Button, new() { Name = "Delete all" }).ClickAsync();
            await Expect(rows).ToHaveTextAsync(["No suppliers yet."], new() { Timeout = 15_000 });
        });
    });

    [Fact]
    public Task On_a_phone_the_tables_keep_their_columns_scroll_in_their_own_box_and_wait_for_a_slow_page() => RunAsync(async () =>
    {
        // The desktop journey leaves the paged tables on later pages, so the phone's is a journey of its own.
        await Page.SetViewportSizeAsync(390, 844);
        await OpenUiPageAsync("table", "Table");

        await StepAsync("on a phone the columns keep their widths through paging, sorting and an empty list", () => ColumnsKeepTheirWidthsAsync(390));

        await StepAsync("on a phone a slow next page keeps its rows, dims them and swaps them when the read is back", ASlowNextPageKeepsItsRowsAsync);

        await StepAsync("on a phone two icon buttons fit side by side inside the six rem actions column", TwoIconButtonsFitTheActionsColumnAsync);

        await StepAsync("on a phone a whole cell keeps its day on one line on paper where a cut one wraps", AWholeCellKeepsItsDayOnOneLineAsync);

        await StepAsync("on a phone an invoice number fits its eight rem code column whole", AnInvoiceNumberFitsItsCodeColumnAsync);
    });

    [Fact]
    public Task An_item_is_drawn_as_Flux_draws_it_puts_a_narrow_ones_button_under_the_text_and_its_menu_changes_its_button() => RunAsync(async () =>
    {
        await OpenUiPageAsync("item", "Item");

        await StepAsync("every item example renders with a real size", () =>
            RealSize.EveryExampleAsync(
                Page, "ui-item|ui-item-single|ui-item-no-subheading|ui-item-actions|ui-item-media|ui-item-narrow|ui-item-team|ui-item-apps|ui-item-billing|ui-item-teams|ui-item-notifications|ui-item-danger"));

        await StepAsync("an item is drawn as Flux draws it and a narrow one puts its button under the text", async () =>
        {
            var single = Page.Locator("[data-testid='ui-item-single'] [data-ui-item]");
            var narrow = Page.Locator("[data-testid='ui-item-narrow'] [data-ui-item]");

            // Flux's numbers: 12px above and below a 20px heading and an 18px subheading 2px under it, 16px in, 14px from
            // the end, a 1px border; the 32px button centred on the two lines.
            var drawn = await single.EvaluateAsync<string[]>(
                "el => { const s = getComputedStyle(el); const b = el.querySelector('[data-ui-button]').getBoundingClientRect(); const r = el.getBoundingClientRect();"
                + " return [s.paddingTop, s.paddingLeft, s.paddingRight, s.borderTopLeftRadius, `${r.height}`, `${b.top - r.top}`, `${r.right - b.right}`]; }");
            Assert.Equal(["12px", "16px", "14px", "12px", "66", "17", "15"], drawn);
            // Under 24rem of its own width a button with words goes under the text, 12px below it; a switch stays at the
            // end, 14px in (a grouped item draws no border of its own).
            var under = await narrow.First.EvaluateAsync<double>(
                "el => el.querySelector('[data-ui-item-actions]').getBoundingClientRect().top - el.querySelector('[data-ui-item-subheading]').getBoundingClientRect().bottom");
            Assert.Equal(12, under);
            var end = await narrow.Last.EvaluateAsync<double>(
                "el => el.getBoundingClientRect().right - el.querySelector('[data-ui-item-actions]').getBoundingClientRect().right");
            Assert.Equal(14, end);
        });

        await StepAsync("an item's menu changes what its button says", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-item']");
            var language = scope.Locator("[data-ui-dropdown] [data-ui-button]");
            var french = scope.GetByRole(AriaRole.Menuitemradio, new LocatorGetByRoleOptions { Name = "Français" });

            await Expect(language).ToHaveTextAsync("English");
            await language.ClickAsync();
            await Expect(french).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 10_000 });
            // Pressed near its start: the radio group is an inline box around block rows, as Flux's is, which Chromium's
            // elementsFromPoint lists above the row at its centre (UiKitActionsTests says more).
            var row = (await french.BoundingBoxAsync())!;
            await french.ClickAsync(new LocatorClickOptions { Position = new Position { X = 12, Y = row.Height / 2 } });
            await Expect(language).ToHaveTextAsync("Français");
        });
    });

    [Fact]
    public Task A_kanban_board_is_drawn_as_Flux_draws_it_opens_a_card_by_pointer_and_keys_and_adds_one_from_a_footer() => RunAsync(async () =>
    {
        await OpenUiPageAsync("kanban", "Kanban");

        await StepAsync("every kanban example renders with a real size", () =>
            RealSize.EveryExampleAsync(Page, "ui-kanban|ui-kanban-actions|ui-kanban-subheading|ui-kanban-footer|ui-kanban-buttons"));

        await StepAsync("a kanban board is drawn as Flux draws it", async () =>
        {
            var board = Page.Locator("[data-testid='ui-kanban'] [data-ui-kanban]");
            var columns = board.Locator("[data-ui-kanban-column]");
            var card = board.Locator("[ui-kanban-card]").First;

            // Flux's numbers: 320px columns 16px apart, a 44px card with 12px of padding and 8px corners.
            await Expect(columns).ToHaveCountAsync(3);
            await Expect(board.Locator("[ui-kanban-card]")).ToHaveCountAsync(9);
            var lefts = await columns.EvaluateAllAsync<double[]>("els => els.map(el => el.getBoundingClientRect().left - els[0].getBoundingClientRect().left)");
            Assert.Equal([0, 336, 672], lefts);
            var drawn = await card.EvaluateAsync<string[]>(
                "el => { const s = getComputedStyle(el); return [s.paddingLeft, s.borderTopLeftRadius, `${el.getBoundingClientRect().width}x${el.getBoundingClientRect().height}`]; }");
            Assert.Equal(["12px", "8px", "304x44"], drawn);
            var header = await board.Locator("[data-ui-kanban-column-header]").First.EvaluateAsync<double>("el => el.getBoundingClientRect().height");
            Assert.Equal(48, header);
            // A board draws; it moves nothing. Flux's has no draggable card either.
            await Expect(Page.Locator("[data-testid^='ui-kanban'] [draggable='true']")).ToHaveCountAsync(0);
        });

        await StepAsync("a kanban card as a button opens with the pointer, Enter and Space", async () =>
        {
            var cards = Page.Locator("[data-testid='ui-kanban-buttons'] button[data-ui-kanban-card]");
            var opened = Page.Locator("[data-testid='ui-kanban-opened']");

            await Expect(cards).ToHaveCountAsync(3);
            await Expect(opened).ToHaveTextAsync("No card opened yet.");
            await cards.Nth(0).ClickAsync();
            await Expect(opened).ToHaveTextAsync("Opened: Update privacy policy in app");
            await cards.Nth(1).FocusAsync();
            await Page.Keyboard.PressAsync("Enter");
            await Expect(opened).ToHaveTextAsync("Opened: Search bar suggestions broken");
            await cards.Nth(2).FocusAsync();
            await Page.Keyboard.PressAsync("Space");
            await Expect(opened).ToHaveTextAsync("Opened: Improve loading spinner visuals");
            // The header slot's badges sit above the heading, the footer slot's icon under it.
            var order = await cards.Nth(1).EvaluateAsync<bool>(
                "el => el.querySelector('[data-ui-badge]').getBoundingClientRect().bottom <= el.querySelector('[data-ui-heading]').getBoundingClientRect().top");
            Assert.True(order);
            var under = await cards.Nth(2).EvaluateAsync<bool>(
                "el => el.querySelector('svg').getBoundingClientRect().top >= el.querySelector('[data-ui-heading]').getBoundingClientRect().bottom");
            Assert.True(under);
        });

        await StepAsync("a kanban column's footer adds a card and its count follows", async () =>
        {
            var column = Page.Locator("[data-testid='ui-kanban-footer']");
            var cards = column.Locator("[data-ui-kanban-column-cards] [ui-kanban-card]");
            var count = column.Locator("[data-ui-kanban-column-header] [data-ui-heading] + div");

            await Expect(cards).ToHaveCountAsync(2);
            await Expect(count).ToHaveTextAsync("2");
            await column.GetByPlaceholder("New card...").FillAsync("Write the release notes");
            await column.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Add", Exact = true }).ClickAsync();
            await Expect(cards).ToHaveCountAsync(3);
            await Expect(cards.Nth(2)).ToHaveTextAsync("Write the release notes");
            await Expect(count).ToHaveTextAsync("3");
        });
    });

    [Fact]
    public Task A_timeline_lines_up_its_indicators_runs_across_shows_its_progress_and_spans_a_block_over_its_items() => RunAsync(async () =>
    {
        await OpenUiPageAsync("timeline", "Timeline");

        await StepAsync("every timeline example renders with a real size", () =>
            RealSize.EveryExampleAsync(
                Page, "ui-timeline|ui-timeline-large|ui-timeline-horizontal|ui-timeline-status|ui-timeline-color|ui-timeline-bare|ui-timeline-block|ui-timeline-subgrid|ui-timeline-align|ui-timeline-baseline|ui-timeline-spacing"));

        await StepAsync("a timeline puts its indicators in one column and a line between them", async () =>
        {
            var timeline = Page.Locator("[data-testid='ui-timeline'] [data-ui-timeline]");
            await Expect(timeline.Locator("[data-ui-timeline-indicator]")).ToHaveCountAsync(3);

            var first = await timeline.Locator("[data-ui-timeline-indicator]").First.BoundingBoxAsync();
            var last = await timeline.Locator("[data-ui-timeline-indicator]").Last.BoundingBoxAsync();
            var line = await timeline.Locator("[data-ui-timeline-line-trailing] > div").First.BoundingBoxAsync();
            var opacity = await timeline.Locator("[data-ui-timeline-line-trailing]").Last.EvaluateAsync<string>("e => getComputedStyle(e).opacity");

            // Flux's numbers: 32px circles one under the other, a 1px line, and no line out of the last item.
            Assert.Equal(32, first!.Width, 1);
            Assert.Equal(32, first.Height, 1);
            Assert.Equal(first.X, last!.X, 1);
            Assert.Equal(1, line!.Width, 1);
            Assert.Equal("0", opacity);
        });

        await StepAsync("a horizontal timeline runs across and shows how far it has got", async () =>
        {
            var timeline = Page.Locator("[data-testid='ui-timeline-status'] [data-ui-timeline]");
            var indicators = timeline.Locator("[data-ui-timeline-indicator]");
            await Expect(indicators).ToHaveCountAsync(3);

            var first = await indicators.First.BoundingBoxAsync();
            var second = await indicators.Nth(1).BoundingBoxAsync();
            var filled = await indicators.First.EvaluateAsync<string>("e => getComputedStyle(e).backgroundColor");
            var ring = await indicators.Nth(1).EvaluateAsync<string>("e => getComputedStyle(e).borderTopWidth");
            var dimmed = await timeline.Locator("[data-ui-timeline-content]").Last.EvaluateAsync<string>("e => getComputedStyle(e).opacity");

            // Side by side on one line; complete is filled, current is a 2px ring, incomplete dims what it says.
            Assert.Equal(first!.Y, second!.Y, 1);
            Assert.True(second.X > first.X + first.Width, "the second indicator is not to the right of the first");
            Assert.NotEqual("rgba(0, 0, 0, 0)", filled);
            Assert.Equal("2px", ring);
            Assert.Equal("0.75", dimmed);
        });

        await StepAsync("a block spans the timeline and its subgrid lines up with the items", async () =>
        {
            var timeline = Page.Locator("[data-testid='ui-timeline-subgrid'] [data-ui-timeline]");
            await Expect(timeline.Locator("[data-ui-timeline-subgrid]")).ToHaveCountAsync(2);

            var whole = await timeline.BoundingBoxAsync();
            var block = await timeline.Locator("[data-ui-timeline-block]").BoundingBoxAsync();
            var content = await timeline.Locator("[data-ui-timeline-content]").First.BoundingBoxAsync();
            var words = await timeline.Locator("[data-ui-timeline-subgrid] > :nth-child(2)").First.BoundingBoxAsync();

            // The block is as wide as the timeline; what its subgrid says starts where the items' content does.
            Assert.Equal(whole!.Width, block!.Width, 1);
            Assert.Equal(content!.X, words!.X, 1);
        });

        await StepAsync("a large timeline draws 48px indicators on a 2px line", async () =>
        {
            var timeline = Page.Locator("[data-testid='ui-timeline-large'] [data-ui-timeline]");
            await Expect(timeline.Locator("[data-ui-timeline-indicator]")).ToHaveCountAsync(3);

            var indicator = await timeline.Locator("[data-ui-timeline-indicator]").First.BoundingBoxAsync();
            var line = await timeline.Locator("[data-ui-timeline-line-trailing] > div").First.BoundingBoxAsync();

            Assert.Equal(48, indicator!.Width, 1);
            Assert.Equal(2, line!.Width, 1);
        });
    });

    private static ILocator Heading(ILocator scope, string text) =>
        scope.Locator("summary").Filter(new LocatorFilterOptions { HasText = text });

    private static ILocator ShownChevron(ILocator heading) => heading.Locator("svg:visible");

    private static Task<double[]> ColumnWidths(ILocator table) =>
        table.EvaluateAsync<double[]>("el => [...el.querySelectorAll('thead th')].map(th => th.getBoundingClientRect().width)");

    /// <summary>Moves the held animations to <paramref name="ms" /> into their run and measures the item there.</summary>
    private static async Task<double> SeekAsync(ICDPSession cdp, string[] animations, double ms, ILocator item)
    {
        await cdp.SendAsync("Animation.seekAnimations", new Dictionary<string, object> { ["animations"] = animations, ["currentTime"] = ms });
        return await item.EvaluateAsync<double>("d => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(() => r(d.getBoundingClientRect().height))))");
    }

    private async Task OldPageSendsTheReaderOnAsync(string old, string slug, string heading)
    {
        await Page.GotoAsync($"{Docs}/ui/{old}/");

        await Expect(Page).ToHaveURLAsync(new Regex($"/ui/{slug}/$"), new PageAssertionsToHaveURLOptions { Timeout = 30_000 });
        await Expect(Page.Locator("main h1")).ToContainTextAsync(heading, new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
    }

    private async Task ATransitioningItemOpensOverAQuarterSecondAsync()
    {
        var item = Page.Locator("[data-testid='ui-accordion-transition'] details").First;
        var closed = (await item.BoundingBoxAsync())!.Height;

        var slot = await item.EvaluateAsync<string>(
            "d => { const s = getComputedStyle(d, '::details-content'); return s.transitionProperty + ' | ' + s.transitionDuration + ' | ' + s.transitionTimingFunction; }");
        // The browser's own height transition, stepped by DevTools' animation clock instead of sampled against the
        // wall's, which a loaded runner cannot hold (it once read the item still closed 100ms in). Page script cannot
        // reach it: Chromium hands no ::details-content transition to getAnimations(). The page's animations are
        // slowed a hundredfold before the click, so the quarter second cannot run out before the transition is
        // paused; it is then moved to 100ms, measured, and moved to its end.
        var cdp = await Page.Context.NewCDPSessionAsync(Page);
        var started = new TaskCompletionSource<JsonElement>(TaskCreationOptions.RunContinuationsAsynchronously);
        cdp.Event("Animation.animationStarted").OnEvent += (_, e) =>
        {
            var animation = e!.Value.GetProperty("animation");
            if (animation.GetProperty("type").GetString() == "CSSTransition" && animation.GetProperty("name").GetString() == "height")
            {
                started.TrySetResult(animation);
            }
        };
        await cdp.SendAsync("Animation.enable");
        await cdp.SendAsync("Animation.setPlaybackRate", new Dictionary<string, object> { ["playbackRate"] = 0.01 });
        double midway = 0, open = 0;
        JsonElement? height = null;
        try
        {
            await item.EvaluateAsync("d => d.querySelector('summary').click()");
            if (await Task.WhenAny(started.Task, Task.Delay(TimeSpan.FromSeconds(15))) == started.Task)
            {
                height = await started.Task;
                var id = new[] { height.Value.GetProperty("id").GetString()! };
                await cdp.SendAsync("Animation.setPaused", new Dictionary<string, object> { ["animations"] = id, ["paused"] = true });
                midway = await SeekAsync(cdp, id, 100, item);
                open = await SeekAsync(cdp, id, 250, item);
            }
        }
        finally
        {
            await cdp.SendAsync("Animation.setPlaybackRate", new Dictionary<string, object> { ["playbackRate"] = 1 });
            await cdp.DetachAsync();
        }

        await Expect(item.GetByText("30-day money-back guarantee")).ToBeVisibleAsync();
        Assert.StartsWith("height, content-visibility, overflow | 0.25s, 0.25s, 0s | cubic-bezier(0.4, 0, 0.2, 1)", slot, StringComparison.Ordinal);
        Assert.True(height.HasValue, "opening the item started no height transition: it snapped open");
        Assert.Equal(250, height.Value.GetProperty("source").GetProperty("duration").GetDouble());
        // 100ms is 40% of the run, which Tailwind's default curve has 61% of the way open.
        Assert.True(open > closed + 10, $"the item opened from {closed}px to only {open}px");
        Assert.True(Math.Abs(midway - (closed + ((open - closed) * 0.614))) < 1, $"100ms in, the item was {midway}px between {closed}px and {open}px");
    }

    private async Task CardFactsLieAsync(int width, int height)
    {
        await Page.SetViewportSizeAsync(width, height);
        var facts = Page.Locator("#ui-driver-facts");
        await facts.ScrollIntoViewIfNeededAsync();
        await Expect(facts.Locator("> div > dt")).ToHaveCountAsync(4);
        var tops = await facts.EvaluateAsync<double[]>("dl => [...dl.children].map(d => Math.round(d.getBoundingClientRect().top))");
        var drawn = await facts.Locator("> div").First.EvaluateAsync<string[]>(
            "d => { const [t, v] = d.children; return [t.tagName, getComputedStyle(t).fontSize, v.tagName, getComputedStyle(v).fontSize, getComputedStyle(v).marginLeft]; }");

        // A term of Flux's small text over a value of its body text, the value not indented as a bare <dd> is.
        Assert.Equal(["DT", "12px", "DD", "14px", "0px"], drawn);
        await Expect(facts.Locator("> div").Last.Locator("dd")).ToHaveTextAsync("–");
        if (width < 640)
        {
            Assert.Equal(tops.Order(), tops);
            Assert.Equal(4, tops.Distinct().Count());
        }
        else
        {
            Assert.Equal(tops[0], tops[1]);
        }
    }

    // Holds the fleet table's columns to their widths from its first page on, at the viewport's width.
    private async Task ColumnsKeepTheirWidthsAsync(int width)
    {
        var scope = Page.Locator("[data-testid='ui-table-stable']");
        var table = scope.Locator("#ui-fleet");
        var rows = table.Locator("tbody tr");
        var job = rows.First.Locator("td").Nth(1);
        await table.ScrollIntoViewIfNeededAsync();
        await Expect(job).ToHaveTextAsync("Tyre change");
        var first = await ColumnWidths(table);

        // The second page holds the long jobs, the third only two rows.
        await scope.Locator("button[aria-label^='Next']:visible").ClickAsync();
        await Expect(job).ToContainTextAsync("Full service with brake pads");
        var second = await ColumnWidths(table);
        var cut = await job.EvaluateAsync<string[]>(
            "el => [getComputedStyle(el).textOverflow, String(el.scrollWidth > el.clientWidth), el.title]");
        await scope.Locator("button[aria-label^='Next']:visible").ClickAsync();
        await Expect(rows).ToHaveCountAsync(2);
        var third = await ColumnWidths(table);
        await scope.Locator("button[aria-label*='Previous']:visible").ClickAsync();
        await Expect(rows).ToHaveCountAsync(4);
        var back = await ColumnWidths(table);

        // Sorted by job, then the other way round: the chevron turns, and a sorted heading is no wider.
        var heading = table.Locator("th").Filter(new LocatorFilterOptions { HasText = "Job" });
        await heading.GetByRole(AriaRole.Button).ClickAsync();
        await Expect(job).ToHaveTextAsync("Battery");
        var ascending = await ColumnWidths(table);
        await heading.GetByRole(AriaRole.Button).ClickAsync();
        await Expect(job).ToHaveTextAsync("Wipers");
        var descending = await ColumnWidths(table);

        await scope.Locator("[data-testid='ui-fleet-toggle']").ClickAsync();
        await Expect(rows).ToHaveCountAsync(0);
        var empty = await ColumnWidths(table);
        await scope.Locator("[data-testid='ui-fleet-toggle']").ClickAsync();
        await Expect(rows).ToHaveCountAsync(4);
        var full = await ColumnWidths(table);

        // 10rem, the rest, 9rem, 6rem — and on a phone the rest is what the 40rem floor leaves.
        Assert.Equal([160d, 144d, 96d], [first[0], first[2], first[3]]);
        Assert.True(first[1] >= 240, $"the column without a width got {first[1]}px.");
        Assert.All(new[] { second, third, back, ascending, descending, empty, full }, widths => Assert.Equal(first, widths));
        Assert.Equal(["ellipsis", "true"], cut[..2]);
        Assert.StartsWith("Full service with brake pads", cut[2], StringComparison.Ordinal);
        Assert.EndsWith("on the phone", cut[2], StringComparison.Ordinal);

        // The table scrolls inside its own box when it has to; the page never does.
        var scroll = await table.EvaluateAsync<double[]>(
            "el => [el.parentElement.scrollWidth - el.parentElement.clientWidth, document.documentElement.scrollWidth - document.documentElement.clientWidth]");
        Assert.Equal(width < 640, scroll[0] > 0);
        Assert.Equal(0, scroll[1]);
    }

    private async Task ASlowNextPageKeepsItsRowsAsync()
    {
        var scope = Page.Locator("[data-testid='ui-table-waits']");
        var first = scope.Locator("#ui-invoices tbody tr").First;
        var next = scope.Locator("button[aria-label^='Next']:visible");
        await scope.ScrollIntoViewIfNeededAsync();

        // An instant read: the next page is simply there.
        await next.ClickAsync();
        await Expect(first).ToContainTextAsync("INV-0006");

        // A slow one, watched by the page itself, so nothing that came and went between two looks is missed.
        await scope.Locator("[data-testid='ui-invoices-slow']").ClickAsync();
        await Expect(scope.Locator("[data-testid='ui-invoices-slow']")).ToHaveTextAsync("The read takes 1.5 s");
        await Page.EvaluateAsync(
            """
            () => {
                const scope = document.querySelector("[data-testid='ui-table-waits']");
                const rows = () => scope.querySelectorAll('tbody tr').length;
                const seen = window.__waits = { fewest: rows(), marked: false, pagerAhead: false, opacities: [] };
                new MutationObserver(() => {
                    seen.fewest = Math.min(seen.fewest, rows());
                    if (scope.querySelector('[data-ui-pagination][data-loading]')) {
                        seen.marked = true;
                        seen.pagerAhead ||= scope.querySelector('tbody tr').textContent.includes('INV-0006');
                    }
                }).observe(scope, { attributes: true, subtree: true, childList: true, characterData: true });
                scope.addEventListener('transitionend', e => {
                    if (e.target.matches('[data-ui-rows]')) seen.opacities.push(getComputedStyle(e.target).opacity);
                });
            }
            """);
        await next.ClickAsync();
        await Expect(first).ToContainTextAsync("INV-0011", new() { Timeout = 15_000 });
        await Expect(scope.Locator("[data-ui-rows]")).ToHaveCSSAsync("opacity", "1");
        var seen = await Page.EvaluateAsync<JsonElement>("() => window.__waits");

        // Five rows the whole time; the pager marked while the old rows were still under it; faded once, and
        // at full strength again with the new rows (which do not fade in: they are simply there).
        Assert.Equal(5, seen.GetProperty("fewest").GetInt32());
        Assert.True(seen.GetProperty("marked").GetBoolean(), "the pager was never marked as waiting.");
        Assert.True(seen.GetProperty("pagerAhead").GetBoolean(), "the rows were replaced before the read was back.");
        Assert.Equal(["0.5"], seen.GetProperty("opacities").EnumerateArray().Select(static o => o.GetString()).ToArray());
        await Expect(scope.Locator("[data-ui-pagination]")).Not.ToHaveAttributeAsync("data-loading", "");
    }

    private async Task TwoIconButtonsFitTheActionsColumnAsync()
    {
        var table = Page.Locator("#ui-towns");
        var cell = table.Locator("tbody tr").First.Locator("td").Last;
        await table.ScrollIntoViewIfNeededAsync();
        await Expect(cell.Locator("[data-ui-button]")).ToHaveCountAsync(2);
        var fit = await cell.EvaluateAsync<double[]>(
            "td => { const c = td.getBoundingClientRect(), s = getComputedStyle(td);"
            + " const [a, b] = [...td.querySelectorAll('[data-ui-button]')].map(x => x.getBoundingClientRect());"
            + " const th = td.closest('table').querySelector('thead th:last-child').getBoundingClientRect();"
            + " return [th.width, a.left - (c.left + parseFloat(s.paddingLeft)), c.right - parseFloat(s.paddingRight) - b.right, b.top - a.top]; }");

        // 6rem, and both buttons inside the cell's padding, on one line.
        Assert.Equal(96d, fit[0]);
        Assert.True(fit[1] >= -0.5, $"the pencil starts {-fit[1]}px before the cell's padding.");
        Assert.True(fit[2] >= -0.5, $"the bin ends {-fit[2]}px past the cell's padding.");
        Assert.Equal(0d, fit[3]);
    }

    private async Task AWholeCellKeepsItsDayOnOneLineAsync()
    {
        var row = Page.Locator("#ui-deliveries tbody tr").First;
        await row.ScrollIntoViewIfNeededAsync();
        await Expect(row.Locator("td[data-ui-whole]")).ToHaveCountAsync(1);
        const string read = "td => getComputedStyle(td).whiteSpace";
        var screen = await row.Locator("td[data-ui-whole]").EvaluateAsync<string>(read);

        string day, supplier;
        await Page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Print });
        try
        {
            day = await row.Locator("td[data-ui-whole]").EvaluateAsync<string>(read);
            supplier = await row.Locator("td").First.EvaluateAsync<string>(read);
        }
        finally
        {
            await Page.EmulateMediaAsync(new PageEmulateMediaOptions { Media = Media.Screen });
        }

        // On screen as on paper the day keeps its line; the long supplier's name, cut on screen, wraps on paper.
        Assert.Equal("nowrap", screen);
        Assert.Equal("nowrap", day);
        Assert.Equal("normal", supplier);
    }

    private async Task AnInvoiceNumberFitsItsCodeColumnAsync()
    {
        var table = Page.Locator("#ui-deliveries");
        var invoice = table.Locator("tbody tr").First.Locator("td").Nth(2);
        await table.ScrollIntoViewIfNeededAsync();
        await Expect(invoice).ToHaveTextAsync("INV-26-0042");
        var fit = await invoice.EvaluateAsync<double[]>(
            "td => [td.closest('table').querySelectorAll('thead th')[2].getBoundingClientRect().width, td.scrollWidth - td.clientWidth]");

        // 8rem, and the code shown whole: nothing cut off by its ellipsis.
        Assert.Equal(128d, fit[0]);
        Assert.Equal(0d, fit[1]);
    }
}
