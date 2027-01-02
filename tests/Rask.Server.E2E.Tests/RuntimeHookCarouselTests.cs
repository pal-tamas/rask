using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A carousel's position, reported to everything around its track, in a real browser: one journey over one page
///     of five carousels, the arrows, a scroll, paging, a padded track and a disabled one, then autoplay held by the
///     pointer and by focus and ended by a press (the page loaded afresh for the second press), and last, loaded for
///     a reader who asked for less motion, autoplay that never starts.
/// </summary>
/// <remarks>
///     Measured on Flux UI's live carousel page on 2026-10-07: the root and both arrow wrappers carry
///     <c>data-at-start</c> at rest and "previous" is disabled; the first slide has <c>data-selected</c>; the
///     autoplay example (interval 3500 ms) did not move for 7 s under the pointer and moved 3.5 s after it left,
///     rewound from the end, and with <c>prefers-reduced-motion: reduce</c> did not move in 16 s. On 2026-10-27, at
///     390px with touch and with a mouse alike: after a press on a slide, or on an arrow by the pointer or by a key,
///     it never moved again.
/// </remarks>
public sealed class RuntimeHookCarouselTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string State =
        "id => { const r = document.getElementById(id); const t = r.querySelector('[data-rask-carousel-track]'); "
        + "return Math.round(t.scrollLeft) + ' ' + (r.hasAttribute('data-at-start') ? 'S' : '-') + (r.hasAttribute('data-at-end') ? 'E' : '-') "
        + "+ ' slide' + [...t.children].findIndex(s => s.hasAttribute('data-selected')) "
        + "+ ' prev=' + (r.querySelector('[data-direction=previous] button').disabled ? 'off' : 'on') "
        + "+ ' next=' + (r.querySelector('[data-direction=next] button').disabled ? 'off' : 'on'); }";

    private const string AutoLeft = "() => Math.round(document.querySelector('#auto [data-rask-carousel-track]').scrollLeft)";

    [Fact]
    public async Task Carousels_move_by_arrow_scroll_and_page_and_autoplay_holds_ends_and_never_starts_for_less_motion()
    {
        await using var session = await HookSession.OpenAsync<CarouselHookPage>(playwright, journey: nameof(RuntimeHookCarouselTests));
        var page = session.Page;

        await session.StepAsync("the arrows move a slide at a time and the ends disable the one with nowhere to go", async () =>
        {
            var rest = await page.EvaluateAsync<string>(State, "plain");
            await page.ClickAsync("#plain [data-direction=next] button");
            await Settle(page, "plain", 200);
            var second = await page.EvaluateAsync<string>(State, "plain");
            await page.ClickAsync("#plain [data-direction=next] button");
            await Settle(page, "plain", 400);
            var last = await page.EvaluateAsync<string>(State, "plain");
            await page.ClickAsync("#plain [data-direction=previous] button");
            await Settle(page, "plain", 200);

            Assert.Equal("0 S- slide0 prev=off next=on", rest);
            Assert.Equal("200 -- slide1 prev=on next=on", second);
            Assert.Equal("400 -E slide2 prev=on next=off", last);
            Assert.Equal("200 -- slide1 prev=on next=on", await page.EvaluateAsync<string>(State, "plain"));
        });

        await session.StepAsync("a scroll the reader makes moves the selection and the indicator with it", async () =>
        {
            await page.EvaluateAsync("() => document.querySelector('#plain [data-rask-carousel-track]').scrollTo({ left: 400, behavior: 'instant' })");
            await Settle(page, "plain", 400);
            var dots = await page.EvaluateAsync<string>("() => [...document.querySelectorAll('#plain [data-rask-carousel-indicators] button')].map(b => (b.hasAttribute('data-selected') ? '*' : '.') + (b.getAttribute('aria-current') || '')).join(' ')");
            await page.ClickAsync("#plain [data-rask-carousel-indicators] button >> nth=0");
            await Settle(page, "plain", 0);

            Assert.Equal(". . *true", dots);
            Assert.Equal("0 S- slide0 prev=off next=on", await page.EvaluateAsync<string>(State, "plain"));
        });

        await session.StepAsync("advancing by page moves by the slides in view and rewinding goes back to the start", async () =>
        {
            await page.ClickAsync("#paged-next button");
            await Settle(page, "paged", 200);
            var afterOnePage = await page.EvaluateAsync<string>(State, "paged");
            await page.ClickAsync("#paged-next button");
            await Settle(page, "paged", 400);
            var atEnd = await page.EvaluateAsync<string>(State, "paged");
            await page.ClickAsync("#paged-next button");
            await Settle(page, "paged", 0);

            // Two 100px slides fit the 200px track; the controls live outside the root, paired by name.
            Assert.Equal("200 -- slide2 prev=on next=on", afterOnePage);
            // It rewinds, so its end is not one: nothing says data-at-end, and "next" stays.
            Assert.Equal("400 -- slide4 prev=on next=on", atEnd);
            Assert.Equal("0 S- slide0 prev=off next=on", await page.EvaluateAsync<string>(State, "paged"));
        });

        await session.StepAsync("a padded track rests on its end when a slide starts within a padding of it and marks the slide nearest", async () =>
        {
            // Flux's bleed: the track is padded and scroll-padded by the gutter. Four 90px slides in 160px of room:
            // the third starts 20px short of the end, which is where "next" lands — on the end, third slide marked.
            await page.ClickAsync("#bled [data-direction=next] button");
            await Settle(page, "bled", 90);
            var second = await page.EvaluateAsync<string>(State, "bled");
            await page.ClickAsync("#bled [data-direction=next] button");
            await Settle(page, "bled", 200);
            var end = await page.EvaluateAsync<string>(State, "bled");
            await page.ClickAsync("#bled [data-direction=previous] button");
            await Settle(page, "bled", 90);

            Assert.Equal("90 -- slide1 prev=on next=on", second);
            Assert.Equal("200 -E slide2 prev=on next=off", end);
            Assert.Equal("90 -- slide1 prev=on next=on", await page.EvaluateAsync<string>(State, "bled"));
        });

        await session.StepAsync("a carousel rendered disabled stays disabled and does not move", async () =>
        {
            await page.EvaluateAsync("() => document.querySelector('#off [data-direction=next] button').click()");
            await page.EvaluateAsync("() => document.querySelector('#off [data-rask-carousel-track]').scrollTo({ left: 200, behavior: 'instant' })");
            await Settle(page, "off", 200);

            Assert.Equal("200 -- slide1 prev=off next=off", await page.EvaluateAsync<string>(State, "off"));
        });

        await session.StepAsync("autoplay advances on its interval and the pointer over it stops it", async () =>
        {
            await Settle(page, "auto", 200, 3_000);
            await page.HoverAsync("#auto");
            // The hold starts where the hover lands, not where the track was a moment before: a busy runner can let
            // the interval move it once more first. The mouseover stops the timer before HoverAsync returns.
            var held = await page.EvaluateAsync<int>(AutoLeft);
            await page.WaitForTimeoutAsync(1_500);
            var after = await page.EvaluateAsync<int>(AutoLeft);
            await page.Mouse.MoveAsync(900, 650);

            Assert.Equal(held, after);
            // Moving on from where it was held, round to the rewind.
            for (var left = Next(held); ; left = Next(left))
            {
                await Settle(page, "auto", left, 3_000);
                if (left == 0)
                {
                    break;
                }
            }
        });

        await session.StepAsync("autoplay holds while focus is inside and starts afresh when it leaves", async () =>
        {
            await Settle(page, "auto", 200, 3_000);
            await page.FocusAsync("#auto-inside");
            // As under the pointer: the hold starts where the focus lands, the focusin having stopped the timer.
            var held = await page.EvaluateAsync<int>(AutoLeft);
            await page.WaitForTimeoutAsync(1_500);
            var after = await page.EvaluateAsync<int>(AutoLeft);
            await page.EvaluateAsync("() => document.activeElement.blur()");

            Assert.Equal(held, after);
            await Settle(page, "auto", Next(held), 3_000);
        });

        await session.StepAsync("a press on the track ends autoplay for good", async () =>
        {
            await Settle(page, "auto", 200, 3_000);
            await page.ClickAsync("#auto [data-rask-carousel-track]");
            var pressed = await page.EvaluateAsync<int>(AutoLeft);
            await page.Mouse.MoveAsync(900, 650);
            await page.WaitForTimeoutAsync(2_000);

            Assert.Equal(pressed, await page.EvaluateAsync<int>(AutoLeft));
        });

        await session.StepAsync("a press on an arrow moves once and ends autoplay for good", async () =>
        {
            // Autoplay running again: the press of the step before ended it on that load.
            await page.GotoAsync(session.BaseUrl + "/");

            await Settle(page, "auto", 200, 3_000);
            await page.FocusAsync("#auto-next");
            // Where the focus stopped it; the arrow moves on from there, and does not rewind from the end.
            var from = await page.EvaluateAsync<int>(AutoLeft);
            await page.Keyboard.PressAsync("Enter");
            await Settle(page, "auto", Math.Min(from + 200, 400));
            await page.EvaluateAsync("() => document.activeElement.blur()");
            await page.WaitForTimeoutAsync(2_000);

            Assert.Equal(Math.Min(from + 200, 400), await page.EvaluateAsync<int>(AutoLeft));
        });

        await session.StepAsync("autoplay never starts for a reader who asked for less motion", async () =>
        {
            await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
            await page.GotoAsync(session.BaseUrl + "/");

            await page.WaitForTimeoutAsync(1_500);

            Assert.Equal(0, await page.EvaluateAsync<int>(AutoLeft));
        });
    }

    // Where autoplay goes from `left` on the three 200px slides of #auto: the next slide, and from the last back to the first.
    private static int Next(int left) => left >= 400 ? 0 : left + 200;

    // Waits for the track to come to rest at `left` and for the frame that reports it.
    private static async Task Settle(IPage page, string id, int left, int timeout = 2_000)
    {
        await page.WaitForFunctionAsync(
            "([id, left]) => Math.abs(document.querySelector('#' + id + ' [data-rask-carousel-track]').scrollLeft - left) < 1",
            new object[] { id, left },
            new() { Timeout = timeout });
        await page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
    }
}

/// <summary>Five carousels, written out by hand: plain, paged with outside controls, autoplaying, disabled, padded.</summary>
public sealed partial class CarouselHookPage : Component
{
    private const string Html = """
        <style>
          body { margin: 0 }
          [data-rask-carousel] { width: 200px; margin: 10px }
          [data-rask-carousel-track] { display: flex; overflow-x: auto; scroll-snap-type: x mandatory; width: 200px }
          [data-rask-carousel-track] > div { flex: none; width: 200px; height: 40px; scroll-snap-align: start }
          #paged [data-rask-carousel-track] > div { width: 100px }
          #bled [data-rask-carousel-track] { box-sizing: border-box; padding: 0 20px; scroll-padding: 0 20px }
          #bled [data-rask-carousel-track] > div { width: 90px }
        </style>
        <div id="plain" data-rask-carousel data-at-start>
          <div data-rask-carousel-track><div data-selected>1</div><div>2</div><div>3</div></div>
          <span data-direction="previous" data-at-start><button type="button" disabled>‹</button></span>
          <span data-direction="next" data-at-start><button type="button">›</button></span>
          <div data-rask-carousel-indicators><button type="button" data-selected aria-current="true">1</button><button type="button">2</button><button type="button">3</button></div>
        </div>
        <div id="paged" data-rask-carousel data-name="stays" data-advance="page" data-wrap="rewind" data-scroll="instant" data-at-start>
          <div data-rask-carousel-track><div>1</div><div>2</div><div>3</div><div>4</div><div>5</div><div>6</div></div>
          <span data-direction="previous"><button type="button" disabled>‹</button></span>
          <span data-direction="next"><button type="button">›</button></span>
        </div>
        <div data-rask-carousel-controls data-name="stays"><span id="paged-next" data-direction="next"><button type="button">›</button></span></div>
        <div id="auto" data-rask-carousel data-autoplay="700" data-scroll="instant">
          <div data-rask-carousel-track><div>1</div><div>2</div><div>3</div></div>
          <button id="auto-inside" type="button">inside</button>
          <span data-direction="next"><button id="auto-next" type="button">›</button></span>
        </div>
        <div id="off" data-rask-carousel>
          <div data-rask-carousel-track><div>1</div><div>2</div><div>3</div></div>
          <span data-direction="previous"><button type="button" disabled>‹</button></span>
          <span data-direction="next"><button type="button" disabled>›</button></span>
        </div>
        <div id="bled" data-rask-carousel data-scroll="instant" data-at-start>
          <div data-rask-carousel-track><div data-selected>1</div><div>2</div><div>3</div><div>4</div></div>
          <span data-direction="previous"><button type="button" disabled>‹</button></span>
          <span data-direction="next"><button type="button">›</button></span>
        </div>
        """;

    protected override Component? HeadAssets => Markup.Title["carousel hook"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[Raw.Value(Html)];
}
