using Microsoft.Playwright;

namespace Rask.Site.E2E.Tests.Infrastructure;

/// <summary>A reader leaves a list he has scrolled in and comes back with the browser's Back, on the page <c>BackPage</c> of either host.</summary>
public static class BackJourneys
{
    private const string Shown = "k => { const r = document.querySelector('#rows'); return !!r && r.dataset.kind === k && +r.dataset.count > 2; }";

    /// <summary>From where, how far down, and what stood between: taller above, lower above, too short for the place, and rows that come a moment later.</summary>
    public static TheoryData<string, int, string> Ways => new()
    {
        { "plain", 900, "tall" },
        { "tall", 900, "plain" },
        { "plain", 900, "short" },
        { "plain", 6000, "short" },
        { "late", 900, "short" },
        { "late", 6000, "plain" },
        { "filtered", 900, "short" }, // it writes its filter into its own address as it opens
    };

    /// <summary>He is where he was, to the pixel.</summary>
    public static async Task ComesBackToHisPlaceAsync(IPage page, string baseUrl, string from, int place, string through)
    {
        await LeavesAsync(page, baseUrl, from, place, through);

        await page.EvaluateAsync("() => history.back()");

        await page.WaitForFunctionAsync(Shown, from);
        await page.WaitForFunctionAsync("y => scrollY === y", place);
        await page.WaitForTimeoutAsync(1300); // past the time the page is held: nothing moves him after it
        Assert.Equal(place, await PlaceAsync(page));
        Assert.Equal("", await page.EvaluateAsync<string>("() => document.documentElement.style.overflowAnchor"));
    }

    /// <summary>He scrolls by himself before the rows are there, and nothing takes him away from where that leads.</summary>
    public static async Task ScrollsHimselfMeanwhileAsync(IPage page, string baseUrl)
    {
        await LeavesAsync(page, baseUrl, "late", 900, "plain");

        await page.EvaluateAsync("() => history.back()");
        await page.WaitForFunctionAsync("() => document.querySelector('#rows').dataset.kind === 'late'");
        await page.Mouse.MoveAsync(300, 300);
        await page.Mouse.WheelAsync(0, -60);

        await page.WaitForFunctionAsync(Shown, "late");
        await page.WaitForTimeoutAsync(1300);
        Assert.NotEqual(900, await PlaceAsync(page));
    }

    /// <summary>A link to a section of the page is a stop of its own: back to it from another page, and then to where he was before it.</summary>
    public static async Task ComesBackToASectionAsync(IPage page, string baseUrl)
    {
        await page.GotoAsync(baseUrl + "/back/plain");
        await ReadyAsync(page, "plain");
        await page.EvaluateAsync("() => scrollTo(0, 900)");
        await page.WaitForFunctionAsync("() => scrollY === 900");
        await page.Locator("#to-section").ClickAsync();
        await page.WaitForFunctionAsync("() => location.hash === '#row-100' && scrollY > 2000");
        var section = await PlaceAsync(page);
        await page.Locator("#to-short").ClickAsync();
        await page.WaitForFunctionAsync(Shown, "short");

        await page.EvaluateAsync("() => history.back()");
        await page.WaitForFunctionAsync(Shown, "plain");
        await page.WaitForFunctionAsync("y => scrollY === y && location.hash === '#row-100'", section);
        await page.WaitForTimeoutAsync(1300);
        await page.EvaluateAsync("() => history.back()");

        await page.WaitForFunctionAsync("() => scrollY === 900 && location.hash === ''");
    }

    /// <summary>A reload between, as a deploy makes one, and his place is known still.</summary>
    public static async Task ComesBackAfterAReloadAsync(IPage page, string baseUrl)
    {
        await LeavesAsync(page, baseUrl, "plain", 900, "short");
        await page.ReloadAsync();
        await ReadyAsync(page, "short");

        await page.EvaluateAsync("() => history.back()");

        await page.WaitForFunctionAsync(Shown, "plain");
        await page.WaitForFunctionAsync("() => scrollY === 900");
    }

    /// <summary>Back twice, the second while the page of the first is still being held at its place, and Forward: each page is where it was left.</summary>
    public static async Task GoesBackTwiceAsync(IPage page, string baseUrl)
    {
        await LeavesAsync(page, baseUrl, "plain", 900, "tall");
        await page.EvaluateAsync("() => scrollTo(0, 600)");
        await page.WaitForFunctionAsync("() => scrollY === 600");
        await page.Locator("#to-short").ClickAsync();
        await page.WaitForFunctionAsync(Shown, "short");

        await page.EvaluateAsync("() => history.back()");
        await page.WaitForFunctionAsync(Shown, "tall");
        await page.EvaluateAsync("() => history.back()");

        await page.WaitForFunctionAsync(Shown, "plain");
        await page.WaitForFunctionAsync("() => scrollY === 900");
        await page.EvaluateAsync("() => history.forward()");
        await page.WaitForFunctionAsync(Shown, "tall");
        await page.WaitForFunctionAsync("() => scrollY === 600");
    }

    private static async Task LeavesAsync(IPage page, string baseUrl, string from, int place, string through)
    {
        await page.GotoAsync(baseUrl + "/back/" + from);
        await ReadyAsync(page, from);
        await page.EvaluateAsync("y => scrollTo(0, y)", place);
        await page.WaitForFunctionAsync("y => scrollY === y", place);
        await page.Locator("#to-" + through).ClickAsync();
        await page.WaitForFunctionAsync(Shown, through);
    }

    private static async Task ReadyAsync(IPage page, string kind)
    {
        // The first WASM boot downloads and starts the runtime.
        await page.WaitForFunctionAsync(Shown, kind, new() { Timeout = 60_000 });
        await page.WaitForFunctionAsync("() => document.body.inert === false");
    }

    private static Task<double> PlaceAsync(IPage page) => page.EvaluateAsync<double>("() => scrollY");
}
