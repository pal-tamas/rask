using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A button pressed while its page is drawn anew, on <c>PressedPage</c> — the same over the socket, over HTTP
///     (<c>PressedTests</c>) and in WebAssembly (<c>PressedJourneyTests</c>).
/// </summary>
/// <remarks>
///     No order is left to chance and none to a clock: every page is seen to have reached the browser while the button is
///     down, and the longest a press may hold it back (a second) is over when the test says so.
/// </remarks>
internal static class PressedJourneys
{
    /// <summary>Counts the pages the browser is handed, and holds the timer that ends a long press. Before the page loads.</summary>
    internal static Task InstallAsync(IPage page) => page.AddInitScriptAsync(
        """
        window.__pages = 0;
        window.__clicked = [];
        const parse = JSON.parse;
        JSON.parse = function (text, reviver) {
            const value = parse(text, reviver);
            if (value && (value.kind === "diff" || typeof value.html === "string")) window.__pages++;
            return value;
        };
        const later = window.setTimeout;
        let longest = [];
        window.setTimeout = function (run, ms, ...rest) {
            if (ms !== 1000) return later.call(window, run, ms, ...rest);
            longest.push(() => run(...rest));
            return 0;
        };
        window.__aSecondLater = () => { for (const run of longest.splice(0)) run(); };
        document.addEventListener("click", e => { if (e.isTrusted) window.__clicked.push(e.target.id || e.target.tagName); }, true);
        """);

    /// <summary>A row pushed in above a button that is down: the click is made, and the row is there after it.</summary>
    internal static async Task ARowAboveAPressedButtonAsync(IPage page)
    {
        await FreshAsync(page);
        await page.HoverAsync("#press");
        await page.Mouse.DownAsync();
        await ArrivesAsync(page, "row");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=0");
        await page.Mouse.UpAsync();

        await Expect(page.Locator("#presses")).ToHaveTextAsync("presses=1");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=1");
    }

    /// <summary>A page without the button, or with it disabled: what was pressed is still clicked, by the mouse and by the space bar.</summary>
    internal static async Task AButtonTakenAwayAsItIsPressedAsync(IPage page)
    {
        foreach (var change in new[] { "take", "disable" })
        {
            foreach (var bySpace in new[] { false, true })
            {
                await FreshAsync(page);
                await page.Locator("#press").HoverAsync();
                await page.FocusAsync("#press");
                await (bySpace ? page.Keyboard.DownAsync("Space") : page.Mouse.DownAsync());
                await ArrivesAsync(page, change);
                await (bySpace ? page.Keyboard.UpAsync("Space") : page.Mouse.UpAsync());

                await Expect(page.Locator("#press:enabled")).ToHaveCountAsync(0);
                Assert.Equal(["press"], await page.EvaluateAsync<string[]>("() => window.__clicked"));
            }
        }
    }

    /// <summary>Enter clicks as it goes down: what comes between it and the key coming up changes nothing.</summary>
    internal static async Task EnterOnAButtonThatMovesAsync(IPage page)
    {
        await FreshAsync(page);
        await page.FocusAsync("#press");
        await page.Keyboard.DownAsync("Enter");
        await ArrivesAsync(page, "row");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=1");
        await page.Keyboard.UpAsync("Enter");

        await Expect(page.Locator("#presses")).ToHaveTextAsync("presses=1");
    }

    /// <summary>A pointer that moves on is no press: the page is drawn with the button still down.</summary>
    internal static async Task ADragIsNoPressAsync(IPage page)
    {
        await FreshAsync(page);
        await page.HoverAsync("#press");
        await page.Mouse.DownAsync();
        await ArrivesAsync(page, "row");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=0");
        var box = (await page.Locator("#press").BoundingBoxAsync())!;
        await page.Mouse.MoveAsync(box.X + (box.Width / 2) + 40, box.Y + (box.Height / 2));

        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=1");
        await page.Mouse.UpAsync();
    }

    /// <summary>A button held down keeps its page waiting for a second and no longer.</summary>
    internal static async Task AHeldButtonIsNoPressAsync(IPage page)
    {
        await FreshAsync(page);
        await page.HoverAsync("#press");
        await page.Mouse.DownAsync();
        await ArrivesAsync(page, "row");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=0");
        await page.EvaluateAsync("() => window.__aSecondLater()");

        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=1");
        await ArrivesAsync(page, "row");
        await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=2");
        await page.Mouse.UpAsync();
    }

    /// <summary>Where the page listens to the pointer going down, its answer is drawn while the button is down.</summary>
    internal static async Task APageThatHearsThePointerIsDrawnAsync(IPage page)
    {
        await FreshAsync(page);
        await page.HoverAsync("#own");
        await page.Mouse.DownAsync();

        await Expect(page.Locator("#own")).ToHaveTextAsync("heard=1");
        await page.Mouse.UpAsync();
        await Expect(page.Locator("#presses")).ToHaveTextAsync("presses=1");
    }

    /// <summary>Thirty pages in one press: the reader sees the one before them and the last, and none between.</summary>
    internal static async Task ThirtyPagesInOnePressAsync(IPage page)
    {
        await FreshAsync(page);
        await page.EvaluateAsync(
            """
            () => {
                window.__seen = [];
                const look = () => { window.__seen.push(document.getElementById("rows").textContent); requestAnimationFrame(look); };
                look();
            }
            """);
        await page.HoverAsync("#press");
        await page.Mouse.DownAsync();
        for (var i = 0; i < 30; i++)
        {
            await ArrivesAsync(page, "row");
        }

        await page.Mouse.UpAsync();
        await Expect(page.Locator("#presses")).ToHaveTextAsync("presses=1");
        await FramesAsync(page);

        Assert.Equal(["rows=0", "rows=30"], await page.EvaluateAsync<string[]>("() => [...new Set(window.__seen)]"));
    }

    /// <summary>
    ///     The page's own button <paramref name="id" />, pressed by a script, and its answer in the browser — drawn, unless
    ///     something keeps it waiting: two frames have gone by.
    /// </summary>
    internal static async Task ArrivesAsync(IPage page, string id)
    {
        var before = await page.EvaluateAsync<int>("id => { const n = window.__pages; document.getElementById(id).click(); return n; }", id);
        await page.WaitForFunctionAsync("before => window.__pages > before", before);
        await FramesAsync(page);
    }

    /// <summary>Two frames go by: what was to be drawn is.</summary>
    internal static Task FramesAsync(IPage page) =>
        page.EvaluateAsync("() => new Promise(done => requestAnimationFrame(() => requestAnimationFrame(done)))");

    /// <summary>The page anew, answering.</summary>
    internal static async Task FreshAsync(IPage page)
    {
        await page.Mouse.MoveAsync(0, 0);
        await page.ReloadAsync();
        await page.Locator("#rows").WaitForAsync(new() { Timeout = 60_000 });
        await page.WaitForFunctionAsync("() => !document.documentElement.hasAttribute('data-rask-busy')", null, new() { Timeout = 60_000 });
        await page.EvaluateAsync("() => { window.__clicked = []; }");
    }

    /// <summary>Every journey above, by name: what each host runs.</summary>
    internal static IReadOnlyList<(string Name, Func<IPage, Task> Run)> All { get; } =
    [
        ("a row above a pressed button waits for its click", ARowAboveAPressedButtonAsync),
        ("a button taken away or disabled as it is pressed is clicked", AButtonTakenAwayAsItIsPressedAsync),
        ("Enter on a button that moves clicks once", EnterOnAButtonThatMovesAsync),
        ("a drag keeps no page waiting", ADragIsNoPressAsync),
        ("a button held down keeps its page waiting for a second at most", AHeldButtonIsNoPressAsync),
        ("a page that hears the pointer is drawn while it is down", APageThatHearsThePointerIsDrawnAsync),
        ("thirty pages in one press are seen as the last of them", ThirtyPagesInOnePressAsync),
    ];
}
