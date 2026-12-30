using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A panel that says where it wants to be (<c>data-rask-place</c>) is kept inside the viewport, in a real
///     browser, on a Server page: one journey over one page that opens each panel in turn (and closes it again),
///     at the edges, under a render, across resizes and a breakpoint, and counts what the socket sends meanwhile.
/// </summary>
/// <remarks>
///     Measured on Flux UI's live popover, dropdown, context, select and picker pages on 2026-10-13, at
///     1920 × 1080 and 390 × 844, with each trigger held at every edge: the side asked for, then the other
///     alignment, then the opposite side — the first that fits 5 px inside the viewport's edges (Flux 2.22) — then the panel slid
///     back to stay 5 px inside the edge it runs along, and a panel taller than what is left held to that and
///     scrolling inside. Every Flux panel was placed in the frame it opened in. The numbers of each family are
///     held to Flux's pages by <c>scripts/flux/Flux</c>'s placement checks; this is the hook itself, in a 1000 × 700 viewport,
///     with panels of 200 × 100 under triggers of 120 × 40.
/// </remarks>
public sealed class RuntimeHookPlaceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // The panel's box in the viewport, whole pixels.
    private const string Box = "id => { const b = document.getElementById(id).getBoundingClientRect(); return [b.x, b.y, b.width, b.height].map(Math.round).join(','); }";

    // Samples the panel's box after every frame has been drawn, for as long as it is open: a task posted from
    // an animation frame runs once that frame is on screen.
    private const string Watch = """
        id => {
            const panel = document.getElementById(id);
            const drawn = window.__drawn = [];
            const after = new MessageChannel();
            after.port1.onmessage = () => {
                if (panel.matches(':popover-open')) {
                    const b = panel.getBoundingClientRect();
                    drawn.push([b.x, b.y, b.width, b.height].map(Math.round).join(','));
                }
            };
            const frame = () => { after.port2.postMessage(0); requestAnimationFrame(frame); };
            requestAnimationFrame(frame);
        }
        """;

    // Three frames on: a resize is answered in the next frame, and drawn in the one after.
    private const string Frames = "() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(() => requestAnimationFrame(done))))";

    private static async Task<string> OpenedAsync(HookSession session, string id)
    {
        await session.Page.ClickAsync("#" + id + "-open");
        await session.Page.WaitForFunctionAsync("id => document.getElementById(id).hasAttribute('data-rask-placed')", id);
        // Two frames on, whatever was going to move it has.
        await session.Page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)))");
        return await session.Page.EvaluateAsync<string>(Box, id);
    }

    // Puts a panel away between steps, so the next step opens its own from a page with nothing open.
    private static async Task ClosedAsync(HookSession session, string id)
    {
        await session.Page.EvaluateAsync("id => { const p = document.getElementById(id); if (p.matches(':popover-open')) p.hidePopover(); }", id);
        await session.Page.WaitForFunctionAsync("id => !document.getElementById(id).hasAttribute('data-rask-placed')", id);
    }

    [Fact]
    public async Task Every_panel_opens_inside_the_viewport_at_each_edge_through_renders_and_resizes_and_tells_the_server_nothing()
    {
        var sent = 0;
        SocketHello? hello = null;
        await using var session = await HookSession.OpenAsync<PlaceHookPage>(
            playwright,
            beforeLoad: page =>
            {
                page.WebSocket += (_, socket) => socket.FrameSent += (_, _) => Interlocked.Increment(ref sent);
                hello = SocketHello.Watch(page);
                return Task.CompletedTask;
            },
            journey: nameof(RuntimeHookPlaceTests));
        var page = session.Page;
        await session.HooksLoadedAsync();

        // First, while "right" has never been placed: nothing it remembers can stand in for the first frame.
        await session.StepAsync("a panel is never drawn where the anchor rules alone would have left it", async () =>
        {
            await page.EvaluateAsync(Watch, "right");

            // A press, which the browser answers by itself; then a script, as a render that opens a panel is.
            var pressed = await OpenedAsync(session, "right");
            var drawnForThePress = await page.EvaluateAsync<string[]>("() => window.__drawn.splice(0)");
            await page.Keyboard.PressAsync("Escape");
            await page.EvaluateAsync("() => document.getElementById('right').showPopover()");
            await page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)))");
            var drawnForTheScript = await page.EvaluateAsync<string[]>("() => window.__drawn.splice(0)");

            // The anchor rules alone put it at 870, hanging 70 px off a 1000 px viewport.
            Assert.NotEmpty(drawnForThePress);
            Assert.NotEmpty(drawnForTheScript);
            Assert.All(drawnForThePress.Concat(drawnForTheScript), box => Assert.Equal(pressed, box));
            await ClosedAsync(session, "right");
        });

        await session.StepAsync("opening and placing a panel sends the server nothing", async () =>
        {
            // The page's hello may still be on its way when the hooks have loaded: on a loaded machine it was counted
            // as the panel's. It is in the count before the count is read.
            await hello!.SentAsync();
            var before = Volatile.Read(ref sent);

            await OpenedAsync(session, "right");
            await page.SetViewportSizeAsync(900, 600);
            await page.WaitForTimeoutAsync(300);

            Assert.Equal(before, Volatile.Read(ref sent));
            await page.SetViewportSizeAsync(1000, 700);
            await ClosedAsync(session, "right");
        });

        await session.StepAsync("a panel with room opens where it asked to and is the stylesheet's again once closed", async () =>
        {
            var open = await OpenedAsync(session, "mid");
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForFunctionAsync("() => !document.getElementById('mid').hasAttribute('data-rask-placed')");

            Assert.Equal("400,345,200,100", open);
            Assert.Equal("fixed", await page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('mid')).position"));
        });

        await session.StepAsync("a panel that would pass the right edge or come within five pixels of it turns to its trigger's end", async () =>
        {
            var turned = await OpenedAsync(session, "right");
            await page.Keyboard.PressAsync("Escape");
            var near = await OpenedAsync(session, "near");

            Assert.Equal("790,345,200,100", turned);
            Assert.Equal("718,345,200,100", near);
            await ClosedAsync(session, "near");
        });

        await session.StepAsync("a panel with no room under its trigger opens over it", async () =>
        {
            var open = await OpenedAsync(session, "low");

            Assert.Equal("400,535,200,100", open);
            await ClosedAsync(session, "low");
        });

        await session.StepAsync("a panel that grows into view comes to rest in the middle of its trigger and says the side it took", async () =>
        {
            await OpenedAsync(session, "zoom");
            await page.EvaluateAsync("() => Promise.all(document.getElementById('zoom').getAnimations().map(a => a.finished))");

            Assert.Equal("560,535,200,100", await page.EvaluateAsync<string>(Box, "zoom"));
            Assert.Equal("top center", await page.EvaluateAsync<string>("() => { const p = document.getElementById('zoom'); return p.dataset.side + ' ' + p.dataset.align; }"));
            Assert.Equal("top", await page.GetAttributeAsync("#zoom-point", "data-side"));
            await ClosedAsync(session, "zoom");
        });

        await session.StepAsync("a menu at the pointer in the bottom corner opens over the pointer and inside the viewport", async () =>
        {
            await page.Mouse.ClickAsync(940, 650, new MouseClickOptions { Button = MouseButton.Right });
            await page.WaitForFunctionAsync("() => document.getElementById('ctx').hasAttribute('data-rask-placed')");
            await page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)))");

            Assert.Equal("740,545,200,100", await page.EvaluateAsync<string>(Box, "ctx"));
            await ClosedAsync(session, "ctx");
        });

        await session.StepAsync("a render while the panel is open leaves it where it was placed", async () =>
        {
            var open = await OpenedAsync(session, "live");
            await page.ClickAsync("#bump");
            await page.WaitForFunctionAsync("() => document.getElementById('count').textContent === '1'");

            Assert.Equal("790,145,200,100", open);
            Assert.Equal(open, await page.EvaluateAsync<string>(Box, "live"));
            Assert.True(await page.EvaluateAsync<bool>("() => document.getElementById('live').hasAttribute('data-rask-placed')"));
            await ClosedAsync(session, "live");
        });

        await session.StepAsync("a panel taller than the room is held to what is left on the roomier side and stays scrolled where it was", async () =>
        {
            var open = await OpenedAsync(session, "tall");
            await page.EvaluateAsync("() => { document.getElementById('tall').scrollTop = 120; }");
            await page.SetViewportSizeAsync(1000, 600);
            await page.WaitForFunctionAsync("() => Math.round(document.getElementById('tall').getBoundingClientRect().height) === 290");

            // 700 − 345 leaves 355 under the trigger and 295 over it: under it, 5 px from the edge. At 600 tall the
            // room over it is the larger.
            Assert.Equal("100,345,200,350", open);
            Assert.Equal("100,5,200,290", await page.EvaluateAsync<string>(Box, "tall"));
            Assert.Equal("auto", await page.EvaluateAsync<string>("() => getComputedStyle(document.getElementById('tall')).overflowY"));
            Assert.Equal(120, await page.EvaluateAsync<int>("() => document.getElementById('tall').scrollTop"));
            await page.SetViewportSizeAsync(1000, 700);
            await ClosedAsync(session, "tall");
        });

        await session.StepAsync("a panel the stylesheet takes under a breakpoint is left to it and placed again above it", async () =>
        {
            var wide = await OpenedAsync(session, "sheet");
            await page.SetViewportSizeAsync(500, 700);
            await page.EvaluateAsync(Frames);
            var narrow = await page.EvaluateAsync<string>(Box, "sheet");
            await page.SetViewportSizeAsync(1000, 700);
            await page.EvaluateAsync(Frames);
            var back = await page.EvaluateAsync<string>(Box, "sheet");

            Assert.Equal("250,145,200,100", wide);
            Assert.Equal("150,300,200,100", narrow);
            Assert.Equal(wide, back);
            await ClosedAsync(session, "sheet");
        });

        // Laid out where it hangs, a panel by the right edge is narrowed to its min-width, and placed at that width: Flux's
        // 288 px popover lands 192 px wide by the edge of a page whose gutter took the room. The page here keeps a
        // gutter as Flux's lock does (`scrollbar-gutter: stable`, 15 px in a browser that hides its scrollbars), so its
        // panels hang in 985 px. Under its trigger's start (870) the panel has 115 px and is 150 (its min-width), which
        // runs past the edge: turned to the trigger's end (990), it starts at 840 and is 150 there too, three 50 px
        // blocks to a line. Placed at its full 250 it would have started at 740. A Mac set to scrollbars drawn over the page
        // reserves no gutter and has no such page: the step is for the browsers that do, CI's among them.
        await session.StepAsync("a panel by the edge is placed at the width it has where it hangs", async () =>
        {
            await page.EvaluateAsync("() => document.documentElement.classList.add('gutter')");
            if (OperatingSystem.IsMacOS() && await page.EvaluateAsync<int>("() => document.body.offsetWidth") == 1000)
            {
                await page.EvaluateAsync("() => document.documentElement.classList.remove('gutter')");
                return;
            }

            var open = await OpenedAsync(session, "edge");

            Assert.Equal("840,245,150,40", open);
            await ClosedAsync(session, "edge");
            await page.EvaluateAsync("() => document.documentElement.classList.remove('gutter')");
        });

        // A pass that finds nothing moved writes nothing: measuring moves the panel to the page's corner and back, and on
        // a phone that relayout under the finger cancels the hover Chromium hands the tapped trigger ~150 ms after a tap
        // (Flux's trigger keeps it). The ResizeObserver's first report of every panel asked for exactly such a pass.
        // Last: it wraps the page's stylesheet writer for good.
        await session.StepAsync("a pass that finds nothing moved leaves the placed panel alone", async () =>
        {
            var open = await OpenedAsync(session, "mid");
            await page.EvaluateAsync("""
                () => {
                    window.__writes = 0;
                    const replace = CSSStyleSheet.prototype.replaceSync;
                    CSSStyleSheet.prototype.replaceSync = function (text) { window.__writes++; return replace.call(this, text); };
                }
                """);

            await page.EvaluateAsync("() => dispatchEvent(new Event('resize'))");
            await page.EvaluateAsync(Frames);

            Assert.Equal(0, await page.EvaluateAsync<int>("() => window.__writes"));
            Assert.Equal(open, await page.EvaluateAsync<string>(Box, "mid"));
        });
    }
}

/// <summary>Triggers at fixed places in a 1000 × 700 viewport, each with a 200 px panel anchored under its start.</summary>
public sealed partial class PlaceHookPage : Component
{
    private const string Panels = """
        <style>
          body { margin: 0; font: 14px/20px sans-serif }
          .trigger, #area { position: fixed; width: 120px; height: 40px; padding: 0 }
          [popover] { box-sizing: border-box; width: 200px; height: 100px; margin: 0; padding: 0; border: 1px solid #888 }
          #tall { height: auto }
          @keyframes zoom { from { transform: scale(.5) } }
          #zoom:popover-open { animation: zoom .2s }
          html.gutter { scrollbar-gutter: stable; overflow: hidden }
          #edge { width: auto; height: auto; min-width: 150px; max-width: 250px; border: 0 }
          #edge span { display: inline-block; width: 50px; height: 20px; vertical-align: top }
          @media (width >= 640px) { #sheet { inset: auto; top: calc(anchor(bottom) + 5px); left: anchor(left) } }
          @media (width < 640px) { #sheet { --rask-place: none; inset: 0; margin: auto } }
        </style>
        <button id="sheet-open" class="trigger" style="left:250px;top:100px;anchor-name:--sheet" popovertarget="sheet">sheet</button>
        <div id="sheet" popover data-rask-place="bottom start 5 0" style="position-anchor:--sheet">sheet</div>
        <button id="mid-open" class="trigger" style="left:400px;top:300px;anchor-name:--mid" popovertarget="mid">mid</button>
        <div id="mid" popover data-rask-place="bottom start 5 0" style="position-anchor:--mid;inset:auto;top:calc(anchor(bottom) + 5px);left:anchor(left)">mid</div>
        <button id="right-open" class="trigger" style="left:870px;top:300px;anchor-name:--right" popovertarget="right">right</button>
        <div id="right" popover data-rask-place="bottom start 5 0" style="position-anchor:--right;inset:auto;top:calc(anchor(bottom) + 5px);left:anchor(left)">right</div>
        <button id="near-open" class="trigger" style="left:798px;top:300px;anchor-name:--near" popovertarget="near">near</button>
        <div id="near" popover data-rask-place="bottom start 5 0" style="position-anchor:--near;inset:auto;top:calc(anchor(bottom) + 5px);left:anchor(left)">near</div>
        <button id="edge-open" class="trigger" style="left:870px;top:200px;anchor-name:--edge" popovertarget="edge">edge</button>
        <div id="edge" popover data-rask-place="bottom start 5 0" style="position-anchor:--edge;inset:auto;top:calc(anchor(bottom) + 5px);left:anchor(left)"><span></span><span></span><span></span><span></span><span></span></div>
        <button id="low-open" class="trigger" style="left:400px;top:640px;anchor-name:--low" popovertarget="low">low</button>
        <div id="low" popover data-rask-place="bottom start 5 0" style="position-anchor:--low;inset:auto;top:calc(anchor(bottom) + 5px);left:anchor(left)">low</div>
        <button id="zoom-open" class="trigger" style="left:600px;top:640px;anchor-name:--zoom" popovertarget="zoom">zoom</button>
        <div id="zoom" popover data-side="bottom" data-align="center" data-rask-place="bottom center 5 0" style="position-anchor:--zoom;inset:auto;top:calc(anchor(bottom) + 5px);justify-self:anchor-center">zoom<i id="zoom-point" data-side="bottom"></i></div>
        <button id="tall-open" class="trigger" style="left:100px;top:300px;anchor-name:--tall" popovertarget="tall">tall</button>
        <div id="tall" popover data-rask-place="bottom start 5 0" style="position-anchor:--tall;inset:auto;top:calc(anchor(bottom) + 5px);left:anchor(left)"><div style="height:1000px"></div></div>
        <div id="area" style="left:900px;top:620px;width:80px;height:60px" data-rask-contextmenu="ctx">area</div>
        <div id="ctx" popover data-rask-place="bottom end 5 0" style="position:fixed;inset:auto;left:var(--rask-context-x,0px);top:var(--rask-context-y,0px);translate:-100% 5px">menu</div>
        <div style="height:3000px"></div>
        """;

    private int _count;

    protected override Component? HeadAssets => Markup.Title["place hook"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div[
            Raw.Value(Panels),
            Button.Id("live-open").Class("trigger").Attributes(("popovertarget", "live"), ("style", "left:870px;top:100px;anchor-name:--live"))["live"],
            Div.Id("live").Popover(Popover.Auto).Data("rask-place", "bottom start 5 0")
                .Style("position-anchor:--live;inset:auto;top:calc(anchor(bottom) + 5px);left:anchor(left)")[
                Button.Id("bump").OnClick(() => _count++)["bump"],
                Span.Id("count")[_count.ToString(System.Globalization.CultureInfo.InvariantCulture)]
            ]
        ];
}
