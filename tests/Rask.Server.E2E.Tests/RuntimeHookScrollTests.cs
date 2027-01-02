using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The hook that brings something back into view when a control inside a pager is pressed
///     (<c>data-rask-scroll-to</c>), in a real browser: one journey over one page, a press beside the buttons, a
///     pager whose target is no selector, then the pager that scrolls.
/// </summary>
/// <remarks>
///     It stands in for the <c>scroll-to</c> prop of Flux UI's pagination: a pager at the foot of a long table
///     changes the rows and would leave the reader at the bottom of the new page. The press is never stopped,
///     so the page's own handler still runs.
/// </remarks>
public sealed class RuntimeHookScrollTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string ToTheFoot = "() => scrollTo(0, document.documentElement.scrollHeight)";
    private const string TableTop = "() => Math.round(document.getElementById('orders').getBoundingClientRect().top)";

    [Fact]
    public async Task Presses_in_a_pager_scroll_its_target_into_view_only_from_a_button_with_a_selector_to_find()
    {
        await using var session = await HookSession.OpenAsync<ScrollHookPage>(playwright, journey: nameof(RuntimeHookScrollTests));
        var page = session.Page;

        await session.StepAsync("a press on the pager that is on no button or link scrolls nothing", async () =>
        {
            await page.EvaluateAsync(ToTheFoot);
            var before = await page.EvaluateAsync<int>(TableTop);

            await page.ClickAsync("#summary");

            Assert.Equal(before, await page.EvaluateAsync<int>(TableTop));
        });

        await session.StepAsync("a value that is no selector scrolls nothing and lets the press through", async () =>
        {
            await page.EvaluateAsync(ToTheFoot);
            var before = await page.EvaluateAsync<int>(TableTop);

            await page.ClickAsync("#broken-next");

            await page.WaitForFunctionAsync("() => document.getElementById('page').textContent === 'page=2'", null, new() { Timeout = 5_000 });
            Assert.Equal(before, await page.EvaluateAsync<int>(TableTop));
        });

        await session.StepAsync("a press on a button inside the pager scrolls its target into view and still runs the handler", async () =>
        {
            await page.EvaluateAsync(ToTheFoot);
            var before = await page.EvaluateAsync<int>(TableTop);

            await page.ClickAsync("#next");

            await page.WaitForFunctionAsync("() => document.getElementById('page').textContent === 'page=3'", null, new() { Timeout = 5_000 });
            Assert.True(before < 0, $"the table should start above the viewport, was at {before}");
            Assert.Equal(0, await page.EvaluateAsync<int>(TableTop));
        });
    }
}

/// <summary>A table two screens tall with a pager under it, and a second pager whose target is not a selector.</summary>
public sealed partial class ScrollHookPage : Component
{
    private int _page = 1;

    protected override Component? HeadAssets => Markup.Title["scroll hook"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Div.Style("height:300px")["above"],
        Div.Id("orders").Style("height:200vh")[P.Id("page")[$"page={_page}"]],
        Div.Attributes(("data-rask-scroll-to", "#orders"))[
            Span.Id("summary")["Showing 1 to 15 of 240 results"],
            Button.Id("next").OnClick(() => _page++)["Next"]
        ],
        Div.Attributes(("data-rask-scroll-to", "#orders[")).Style("height:60px")[
            Button.Id("broken-next").OnClick(() => _page++)["Next"]
        ]
    ];
}
