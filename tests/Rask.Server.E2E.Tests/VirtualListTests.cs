using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Measured virtual lists over the real socket, at a desktop's width and a phone's: rows of one to four lines open at
///     <c>InitialItemIndex</c>, <c>ScrollTo</c> lands its row at the top, the lists scroll true to either end with no
///     bare box, a log anchored to its end follows its tail until scrolled up, and a table's rows are held by the runtime
///     (#1326). The browser host's half is <c>VirtualListTests</c> in <c>Rask.Wasm.E2E.Tests</c>.
/// </summary>
/// <remarks>
///     One journey: a load of the page at each width, and the five walks on it in turn. Each walks a box of its own, and
///     the one list two of them share is opened at its row before <c>ScrollTo</c> moves it.
/// </remarks>
public sealed class VirtualListTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Measured_lists_open_at_their_row_scroll_true_follow_a_tail_and_hold_a_tables_rows_at_either_width()
    {
        await using var session = await HookSession.OpenAsync<VirtualListPage>(
            playwright, new BrowserNewContextOptions { ViewportSize = new() { Width = 1280, Height = 900 } }, journey: nameof(VirtualListTests));
        var page = session.Page;

        foreach (var width in new[] { 1280, 390 })
        {
            // A list is measured as it is drawn, so each width is a load of its own.
            if (width != 1280)
            {
                await page.SetViewportSizeAsync(width, 900);
                await page.GotoAsync(session.BaseUrl + "/");
            }

            await session.HooksLoadedAsync();

            await session.StepAsync($"at {width} px a list opens with its initial item at the top of its box", () =>
                VirtualListJourneys.OpensAtAsync(page, "#mixed-box", VirtualListPage.Initial));

            await session.StepAsync($"at {width} px scroll to lands its row at the top and finishes once it is there", () =>
                VirtualListJourneys.ScrollsToAsync(page, "#mixed-box", "#go", "#landed", VirtualListPage.Target));

            await session.StepAsync($"at {width} px rows of mixed heights scroll true to either end with no bare box and no drift", () =>
                VirtualListJourneys.ScrollsTrueAsync(page, "#mixed-box", VirtualListPage.Rows));

            await session.StepAsync($"at {width} px a log anchored to its end follows its tail and stops once scrolled up", () =>
                VirtualListJourneys.FollowsTheTailAsync(
                    page, "#log-box", "#append", "#log-count", VirtualListPage.FirstLog, VirtualListPage.Added));

            await session.StepAsync($"at {width} px a table's rows are held by the runtime and scroll true", () =>
                VirtualListJourneys.HoldsATableAsync(page, "#table-box", VirtualListPage.Rows));
        }
    }
}
