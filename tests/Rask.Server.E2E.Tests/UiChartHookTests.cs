using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     <c>Ui.Chart</c> on a live SERVER page: the drawing follows its container's size over the socket, and
///     what follows the pointer never touches the socket at all.
/// </summary>
/// <remarks>
///     <c>RuntimeHookGestureTests</c> pins the plot and measuring hooks against attributes written by hand;
///     <c>flux parity-chart --pointer</c> holds the kit's chart to Flux's under a pointer on a static
///     page. This is the seam between them: a render that says <c>data-rask-measure</c>, the size coming back as
///     an <c>input</c> a round trip later, and the chart drawn again for it — as Flux's is, measured on its live
///     page on 2026-10-09 (drawn for its box, again in the frame its box changes, never while it has none).
///     <para>
///         One journey over one load: what the first load sends, the pointer over the line and the pie, then the
///         line's box changed under it, hidden and shown again.
///     </para>
/// </remarks>
public sealed class UiChartHookTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string ViewBox = "() => document.querySelector('#fluid svg').getAttribute('viewBox')";

    [Fact]
    public async Task A_chart_is_drawn_for_its_measured_box_follows_the_pointer_in_the_browser_and_is_drawn_again_for_a_new_box()
    {
        var inputs = 0;
        var sent = 0;
        SocketHello? hello = null;
        await using var session = await HookSession.OpenAsync<ChartHookPage>(playwright, beforeLoad: page =>
        {
            page.WebSocket += (_, socket) => socket.FrameSent += (_, frame) =>
            {
                Interlocked.Increment(ref sent);
                if (frame.Text?.Contains("\"input\"", StringComparison.Ordinal) == true)
                {
                    Interlocked.Increment(ref inputs);
                }
            };
            hello = SocketHello.Watch(page);
            return page.AddInitScriptAsync("window.sized = []; document.addEventListener('input', e => window.sized.push(e.target.closest('[id]').id + ':' + e.target.value), true);");
        }, journey: nameof(UiChartHookTests));
        var page = session.Page;

        await session.StepAsync("every chart tells the page its box once and all of them in one frame", async () =>
        {
            await page.WaitForFunctionAsync("() => document.querySelector('#fluid svg')?.getAttribute('viewBox') === '0 0 400 133.33'");
            var heard = await page.EvaluateAsync<string[]>("() => window.sized");

            // No chart is drawn before it is measured, so each says its box — once, and the three of them together.
            Assert.Equal(["fluid:400 133.33", "boxed:200 100", "pie:200 200"], heard);
            Assert.Equal("0 0 200 100", await page.EvaluateAsync<string>("() => document.querySelector('#boxed svg').getAttribute('viewBox')"));
            Assert.Equal(1, Volatile.Read(ref inputs));
        });

        await session.StepAsync("the tooltip, the cursor and the summary follow the pointer with nothing sent to the server", async () =>
        {
            await session.HooksLoadedAsync();
            // The page's hello is in the count before the count is read (SocketHello).
            await hello!.SentAsync();
            const string read = "() => { const c = document.querySelector('#fluid [data-ui-chart]'), t = c.querySelector('[data-rask-plot-tooltip]'), f = c.getBoundingClientRect(), b = t.getBoundingClientRect(); return [c.hasAttribute('data-active') ? 'on' : 'off', t.hasAttribute('data-active') ? t.innerText.replace(/\\s+/g, ' ').trim() : '-', Math.round(b.left - f.left) + ',' + Math.round(b.top - f.top), c.querySelector('slot').textContent, c.style.getPropertyValue('--rask-plot-at'), [...c.querySelectorAll('circle')].map(p => p.hasAttribute('data-active') ? 'A' : '.').join('')].join(' | '); }";
            var before = Volatile.Read(ref sent);

            // The chart is at (20, 20), 400 by 133.33; its plot runs from 8 to 392 across and its three rows sit at 8, 200 and 392.
            // Below the corner where the tooltip rests unseen, which takes the pointer (the next step).
            await page.Mouse.MoveAsync(40, 110);
            var first = await page.EvaluateAsync<string>(read);
            await page.Mouse.MoveAsync(230, 70);
            var middle = await page.EvaluateAsync<string>(read);
            await page.Mouse.MoveAsync(230, 160);
            var below = await page.EvaluateAsync<string>(read);

            Assert.Equal("on | Mon 10 | 23,105 | 10 | 0 | A..", first);
            Assert.Equal("on | Tue 30 | 215,65 | 30 | 0.5 | .A.", middle);
            Assert.StartsWith("off | - | 215,65 | 20 | ", below, StringComparison.Ordinal);
            Assert.Equal(before, Volatile.Read(ref sent));
        });

        await session.StepAsync("over the tooltip resting unseen the pointer is off the plot, as on Flux", async () =>
        {
            const string read = "() => { const c = document.querySelector('#fluid [data-ui-chart]'), t = c.querySelector('[data-rask-plot-tooltip]'), b = t.getBoundingClientRect(); return [c.hasAttribute('data-active') ? 'on' : 'off', t.hasAttribute('data-active') ? 'shown' : 'unseen', Math.round(b.left) + ',' + Math.round(b.top)].join(' | '); }";

            // Shown beside a row, then left where it was when the pointer went: unseen there, it still takes the pointer.
            await page.Mouse.MoveAsync(230, 110);
            var shown = await page.EvaluateAsync<string>(read);
            await page.Mouse.MoveAsync(700, 400);
            const string tooltip = "document.querySelector('#fluid [data-rask-plot-tooltip]')";
            var box = await page.EvaluateAsync<double[]>($"() => {{ const b = {tooltip}.getBoundingClientRect(); return [b.left + b.width / 2, b.top + b.height / 2]; }}");
            var says = await page.EvaluateAsync<string>($"() => {tooltip}.innerText.replace(/\\s+/g, ' ').trim()");
            await page.Mouse.MoveAsync((float)box[0], (float)box[1]);
            var resting = await page.EvaluateAsync<string>(read);
            await page.Mouse.MoveAsync(100, 110);
            var back = await page.EvaluateAsync<string>(read);

            Assert.StartsWith("on | shown | ", shown, StringComparison.Ordinal);
            Assert.Equal("Tue 30", says);
            Assert.Equal($"off | unseen | {shown.Split(" | ")[2]}", resting);
            Assert.StartsWith("on | shown | ", back, StringComparison.Ordinal);
        });

        await session.StepAsync("a pie's slice under the pointer is active, the others inactive, and the tooltip is its colour", async () =>
        {
            await page.WaitForFunctionAsync("() => document.querySelector('#pie svg')?.getAttribute('viewBox') === '0 0 200 200'");
            const string read = "() => { const c = document.querySelector('#pie [data-ui-chart]'), t = c.querySelector('[data-rask-plot-tooltip]'); return [[...c.querySelectorAll('svg path')].map(p => p.hasAttribute('data-active') ? 'A' : p.hasAttribute('data-inactive') ? 'i' : '.').join(''), t.hasAttribute('data-active') ? t.innerText.replace(/\\s+/g, ' ').trim() : '-', [...t.querySelectorAll('[data-rask-plot-row]')].map(d => d.hasAttribute('data-active') ? 'A' : '.').join('')].join(' | '); }";

            // The pie is 200 by 200 at (20, 300): Mon is its first sixth, clockwise from twelve, and Wed its last third.
            await page.Mouse.MoveAsync(150, 350);
            var first = await page.EvaluateAsync<string>(read);
            await page.Mouse.MoveAsync(70, 400);
            var last = await page.EvaluateAsync<string>(read);
            await page.Mouse.MoveAsync(22, 302);

            Assert.Equal("Aii | Mon 10 | A..", first);
            Assert.Equal("iiA | Wed 20 | ..A", last);
            Assert.Equal("... | - | ...", await page.EvaluateAsync<string>(read));
        });

        await session.StepAsync("a chart is drawn for the box the browser measured and again when that box changes", async () =>
        {
            var widthAtFirst = await page.EvaluateAsync<double>("() => document.querySelector('#fluid svg').getBoundingClientRect().width");
            await page.EvaluateAsync("() => { document.getElementById('fluid').style.width = '300px'; }");
            await page.WaitForFunctionAsync("() => document.querySelector('#fluid svg')?.getAttribute('viewBox') === '0 0 300 100'");
            var area = await page.EvaluateAsync<string>("() => { const a = document.querySelector('#fluid [data-rask-plot-area]').getBoundingClientRect(), s = document.querySelector('#fluid svg').getBoundingClientRect(); return [a.left - s.left, a.top - s.top, a.right - s.left, a.bottom - s.top].map(Math.round).join(' '); }");

            // A drawing in the box's own units, so nothing in it is scaled; and the plot area is the plot's, gutters in.
            Assert.Equal(400, widthAtFirst);
            Assert.Equal("8 8 292 92", area);
        });

        await session.StepAsync("a hidden chart keeps its drawing and is drawn for its new box when it is shown again", async () =>
        {
            await page.EvaluateAsync("() => { const f = document.getElementById('fluid'); f.style.display = 'none'; f.style.width = '240px'; }");
            await page.WaitForTimeoutAsync(400);
            var whileHidden = await page.EvaluateAsync<string>(ViewBox);
            await page.EvaluateAsync("() => { document.getElementById('fluid').style.display = ''; }");
            await page.WaitForFunctionAsync("() => document.querySelector('#fluid svg')?.getAttribute('viewBox') === '0 0 240 80'");

            // The drawing the previous step left, 300 wide.
            Assert.Equal("0 0 300 100", whileHidden);
        });
    }
}

/// <summary>A chart that fills a container of a given width, one in a box of a given size, and a pie.</summary>
public sealed partial class ChartHookPage : Component
{
    private sealed record Day(string Name, int Sold);

    private static readonly Day[] Week = [new("Mon", 10), new("Tue", 30), new("Wed", 20)];

    // The handful of the kit's utilities the chart's own box needs; the page has no stylesheet.
    private const string Layout =
        "body{margin:0}.relative{position:relative}.absolute{position:absolute}.block{display:block}.inset-0{inset:0}"
        + ".size-full{width:100%;height:100%}.hidden{display:none}.wide{aspect-ratio:3/1}.square{aspect-ratio:1}"
        + ".pointer-events-none{pointer-events:none}.sr-only{position:absolute;width:1px;height:1px;overflow:hidden;clip-path:inset(50%)}";

    protected override Component? HeadAssets => [Markup.Title["chart hooks"], Markup.Style[Raw.Value(Layout)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Div.Id("fluid").Style("position:absolute;left:20px;top:20px;width:400px")[
            Ui.Chart.Value(Week).Class("wide")[
                Ui.ChartSvg[
                    Ui.ChartLine.Field((Day d) => d.Sold),
                    Ui.ChartPoint.Field((Day d) => d.Sold).R(0),
                    Ui.ChartCursor
                ],
                Ui.ChartSummary[Ui.ChartSummaryValue.Field((Day d) => d.Sold)],
                Ui.ChartTooltip[Ui.ChartTooltipHeading.Field((Day d) => d.Name), Ui.ChartTooltipValue.Field((Day d) => d.Sold)]
            ]
        ],
        Div.Id("boxed").Style("position:absolute;left:500px;top:20px;width:200px;height:100px")[
            Ui.Chart.Value(Week).Class("size-full")[Ui.ChartSvg[Ui.ChartLine.Field((Day d) => d.Sold)]]
        ],
        Div.Id("pie").Style("position:absolute;left:20px;top:300px;width:200px")[
            Ui.Chart.Value(Week).Class("square")[
                Ui.ChartSvg[Ui.ChartPie.Field((Day d) => d.Sold).LabelField((Day d) => d.Name)],
                Ui.ChartTooltip[Ui.ChartTooltipValue.Field((Day d) => d.Sold).LabelField((Day d) => d.Name)[Ui.ChartTooltipIndicator]]
            ]
        ]
    ];
}
