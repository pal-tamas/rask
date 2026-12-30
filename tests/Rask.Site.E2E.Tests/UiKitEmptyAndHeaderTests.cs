using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The UI tab's pages for #1283: <c>Ui.Empty</c> in a table's spanning row and in place of a list, and
///     <c>Ui.PageHeader</c>, whose actions go under its title on a phone — a journey over each page's one load.
/// </summary>
/// <remarks>
///     The row that folds out with <c>Ui.TableCell.ColSpan</c> is a step of <see cref="UiKitDataDisplayTests" />' table
///     journey, which has the table page open already.
/// </remarks>
public sealed class UiKitEmptyAndHeaderTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_search_that_matches_nothing_leaves_one_status_row_and_an_emptied_list_says_so_in_place_of_its_table() => RunAsync(async () =>
    {
        await OpenUiPageAsync("empty", "Empty state");

        await StepAsync("a search that matches nothing leaves one status row across the table", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-empty-row']");
            var rows = scope.Locator("#ue-suppliers tbody tr");
            await scope.ScrollIntoViewIfNeededAsync();
            await Expect(rows).ToHaveCountAsync(3);

            await scope.Locator("input").FillAsync("zz");

            await Expect(rows).ToHaveCountAsync(1, new() { Timeout = 10_000 });
            await Expect(rows.Locator("td")).ToHaveAttributeAsync("colspan", "2");
            await Expect(rows.Locator("td").GetByRole(AriaRole.Status)).ToHaveTextAsync("No supplier matches “zz”.");
            var look = await rows.Locator("[role=status]").EvaluateAsync<string[]>(
                "el => { const c = getComputedStyle(el); return [c.paddingTop, c.paddingBottom, c.textAlign, c.fontSize]; }");
            Assert.Equal(["24px", "24px", "center", "14px"], look);
        });

        await StepAsync("a list with nothing in it says so in place of its table", async () =>
        {
            var scope = Page.Locator("[data-testid='ui-empty-list']");
            await scope.ScrollIntoViewIfNeededAsync();
            await Expect(scope.Locator("#ue-drivers tbody tr")).ToHaveCountAsync(2);

            await scope.GetByRole(AriaRole.Button, new() { Name = "Archive every driver" }).ClickAsync();

            await Expect(scope.Locator("#ue-drivers-empty[role=status]")).ToHaveTextAsync("No drivers yet.", new() { Timeout = 10_000 });
            await Expect(scope.Locator("#ue-drivers")).ToHaveCountAsync(0);
        });
    });

    [Fact]
    public Task A_page_header_keeps_its_actions_at_the_end_and_its_badge_centred_and_both_fit_under_the_title_on_a_phone() => RunAsync(async () =>
    {
        await OpenUiPageAsync("page-header", "Page header");
        await Expect(Page.Locator("h1")).ToHaveCountAsync(1);
        var actionsFrame = Page.FrameLocator("[data-testid='ui-page-header'] iframe");
        var actionsHeader = actionsFrame.Locator("[data-ui-page-header]");
        var title = actionsHeader.GetByRole(AriaRole.Heading, new() { Name = "Suppliers" });
        var add = actionsHeader.GetByRole(AriaRole.Link, new() { Name = "New supplier" });
        var besideFrame = Page.FrameLocator("[data-testid='ui-page-header-beside'] iframe");
        var besideHeader = besideFrame.Locator("[data-ui-page-header]");
        var badge = besideHeader.Locator("[data-ui-badge]");

        await StepAsync("on a desktop a page header keeps its actions on the title's row, at its end", async () =>
        {
            await Page.Locator("[data-testid='ui-page-header'] iframe").ScrollIntoViewIfNeededAsync();
            await Expect(actionsFrame.Locator("h1")).ToHaveCountAsync(1, new() { Timeout = 30_000 });
            await actionsHeader.ScrollIntoViewIfNeededAsync();

            await Expect(actionsHeader.Locator("[data-ui-breadcrumbs]")).ToContainTextAsync("Home");
            await Expect(actionsHeader.Locator("[data-ui-subheading]")).ToHaveTextAsync("Everyone you buy boxes and parts from.");
            var wide = await Boxes(title, add, actionsHeader);

            Assert.True(wide.Add.Y < wide.Title.Y + wide.Title.Height, "the actions are not on the title's row on a desktop");
            Assert.Equal(wide.Header.X + wide.Header.Width, wide.Add.X + wide.Add.Width, 1);
        });

        await StepAsync("on a desktop a badge beside the title is centred on its line, eight pixels after it", async () =>
        {
            await Page.Locator("[data-testid='ui-page-header-beside'] iframe").ScrollIntoViewIfNeededAsync();
            await Expect(besideFrame.Locator("h1")).ToHaveCountAsync(1, new() { Timeout = 30_000 });
            await besideHeader.ScrollIntoViewIfNeededAsync();

            await Expect(besideHeader.GetByRole(AriaRole.Heading, new() { Name = "Parcel refund claim" })).ToBeVisibleAsync();
            await Expect(badge).ToHaveTextAsync("Submitted");
            var wide = await InFrame(besideHeader);

            // [title left, top, right, bottom, badge left, top, right, bottom, header right, page overflows] in the frame's
            // own pixels: the docs page draws the frame scaled down on a desktop.
            Assert.Equal((wide[1] + wide[3]) / 2, (wide[5] + wide[7]) / 2, 0.5);
            Assert.Equal(wide[2] + 8, wide[4], 0.5);
        });

        await Page.SetViewportSizeAsync(390, 844);

        await StepAsync("on a phone the page header's actions go under the title and keep to its end", async () =>
        {
            await add.ScrollIntoViewIfNeededAsync();
            await Expect(add).ToBeVisibleAsync();
            var phone = await Boxes(title, add, actionsHeader);

            Assert.True(phone.Add.Y >= phone.Title.Y + phone.Title.Height, "the actions are not under the title on a phone");
            Assert.Equal(phone.Header.X + phone.Header.Width, phone.Add.X + phone.Add.Width, 1);
        });

        await StepAsync("on a phone the badge never runs past the header's edge, overlaps the title or widens the page", async () =>
        {
            await badge.ScrollIntoViewIfNeededAsync();
            await Expect(badge).ToBeVisibleAsync();
            var phone = await InFrame(besideHeader);

            Assert.True(phone[6] <= phone[8] + 0.5, "the badge runs past the header on a phone");
            Assert.True(phone[4] >= phone[2] + 8 - 0.5 || phone[5] >= phone[3] + 2 - 0.5, "the badge overlaps the title on a phone");
            Assert.Equal(0d, phone[9]);
        });
    });

    private static Task<double[]> InFrame(ILocator header) => header.EvaluateAsync<double[]>(
        """
        el => {
          const t = el.querySelector('h1').getBoundingClientRect(), b = el.querySelector('[data-ui-badge]').getBoundingClientRect();
          const d = el.ownerDocument.documentElement;
          return [t.left, t.top, t.right, t.bottom, b.left, b.top, b.right, b.bottom, el.getBoundingClientRect().right, d.scrollWidth > d.clientWidth ? 1 : 0];
        }
        """);

    private static async Task<(LocatorBoundingBoxResult Title, LocatorBoundingBoxResult Add, LocatorBoundingBoxResult Header)> Boxes(
        ILocator title, ILocator add, ILocator header) =>
        ((await title.BoundingBoxAsync())!, (await add.BoundingBoxAsync())!, (await header.BoundingBoxAsync())!);
}
