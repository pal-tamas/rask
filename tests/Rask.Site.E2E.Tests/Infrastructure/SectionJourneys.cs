using Microsoft.Playwright;

namespace Rask.Site.E2E.Tests.Infrastructure;

/// <summary>A link to a section of another page that shows itself before the section is there, on the page <c>BackPage</c> of either host. The section comes when the walk says so.</summary>
public static class SectionJourneys
{
    private const string Top = "() => Math.round(document.querySelector('#row-100').getBoundingClientRect().top)";

    /// <summary>What a reader may do while he waits; each makes the page his.</summary>
    public static TheoryData<string> Acts => new("wheel", "key", "press", "leaves");

    /// <summary>It stands at the top with the focus, and stays there though the page grows above it.</summary>
    public static async Task IsLedToItAsync(IPage page, string baseUrl)
    {
        await GoesAsync(page, baseUrl, "#to-held-section");
        Assert.Equal("MAIN", await FocusAsync(page));

        await RowsComeAsync(page);
        await page.WaitForFunctionAsync("() => document.querySelector('#row-100').getBoundingClientRect().top === 0");
        Assert.Equal("row-100", await FocusAsync(page));
        await page.EvaluateAsync("() => { document.querySelector('#lead').style.height = '213px'; }");
        await page.EvaluateAsync("() => new Promise(shown => requestAnimationFrame(() => requestAnimationFrame(shown)))");

        Assert.Equal(0, await page.EvaluateAsync<int>(Top));
        // Let go once it is still: the page is the browser's and the reader's again.
        await page.WaitForFunctionAsync("() => document.documentElement.style.overflowAnchor === ''");
        Assert.Equal(0, await page.EvaluateAsync<int>(Top));
    }

    /// <summary>He is left where he is, and so is the focus.</summary>
    public static async Task DoesSomethingHimselfAsync(IPage page, string baseUrl, string act)
    {
        await GoesAsync(page, baseUrl, "#to-held-section");
        switch (act)
        {
            case "wheel":
                await page.Mouse.MoveAsync(300, 300);
                await page.Mouse.WheelAsync(0, 10);
                // Heard by the page before the rows are asked for.
                await page.EvaluateAsync("() => new Promise(shown => requestAnimationFrame(() => requestAnimationFrame(shown)))");
                break;
            case "key":
                await page.Keyboard.PressAsync("Shift");
                break;
            case "press":
                await page.Mouse.ClickAsync(300, 300);
                break;
            default:
                await page.Locator("#to-plain").ClickAsync();
                await page.WaitForFunctionAsync("() => document.querySelector('#rows').dataset.kind === 'plain' && document.querySelector('#row-100')");
                break;
        }

        var focus = await FocusAsync(page);
        await RowsComeAsync(page);

        await NothingMovedAsync(page);
        Assert.Equal(focus, await FocusAsync(page));
    }

    /// <summary>The page goes to the section, and the focus stays in the field it is in.</summary>
    public static async Task IsInAFieldAsync(IPage page, string baseUrl)
    {
        await GoesAsync(page, baseUrl, "#to-held-section");
        await page.EvaluateAsync("() => document.querySelector('#field').focus()");

        await RowsComeAsync(page);

        await page.WaitForFunctionAsync("() => document.querySelector('#row-100').getBoundingClientRect().top === 0");
        Assert.Equal("field", await FocusAsync(page));
    }

    /// <summary>He goes Back before it has come: he is where he was, and the section, which that page has too, does not take him away with a later update.</summary>
    public static async Task GoesBackMeanwhileAsync(IPage page, string baseUrl)
    {
        await GoesAsync(page, baseUrl, "#to-held-section");

        await page.EvaluateAsync("() => history.back()");
        await page.WaitForFunctionAsync("() => document.querySelector('#rows').dataset.kind === 'plain' && !!document.querySelector('#row-100') && scrollY === 900");
        await RowsComeAsync(page);

        Assert.Equal(900, await page.EvaluateAsync<double>("() => scrollY"));
        await page.WaitForFunctionAsync("() => document.documentElement.style.overflowAnchor === ''");
        await RowsComeAsync(page);
        Assert.Equal(900, await page.EvaluateAsync<double>("() => scrollY"));
    }

    /// <summary>The page stays at its top, and nothing is left held.</summary>
    public static async Task NeverComesAsync(IPage page, string baseUrl)
    {
        await GoesAsync(page, baseUrl, "#to-no-section");

        await RowsComeAsync(page);

        await NothingMovedAsync(page);
        Assert.Equal("MAIN", await FocusAsync(page));
        Assert.Equal("", await page.EvaluateAsync<string>("() => document.documentElement.style.overflowAnchor"));
    }

    private static async Task GoesAsync(IPage page, string baseUrl, string link)
    {
        await page.GotoAsync(baseUrl + "/back/plain");
        // The first WASM boot downloads and starts the runtime.
        await page.WaitForFunctionAsync("() => +document.querySelector('#rows')?.dataset.count > 2 && document.body.inert === false", null, new() { Timeout = 60_000 });
        await page.EvaluateAsync("() => scrollTo(0, 900)");
        await page.WaitForFunctionAsync("() => scrollY === 900");
        await page.Locator(link).ClickAsync();
        await page.WaitForFunctionAsync("() => document.querySelector('#rows').dataset.kind === 'held' && scrollY === 0");
    }

    // Not by the mouse: that would be the reader's own act.
    private static async Task RowsComeAsync(IPage page)
    {
        var asked = await page.EvaluateAsync<string>("() => { const rows = document.querySelector('#rows-come'), was = rows.dataset.asked; rows.click(); return was; }");
        await page.WaitForFunctionAsync("was => document.querySelector('#rows-come').dataset.asked !== was && document.querySelector('#rows').dataset.count === '400' && !document.documentElement.hasAttribute('data-rask-busy')", asked);
        await page.EvaluateAsync("() => new Promise(shown => requestAnimationFrame(() => requestAnimationFrame(shown)))");
    }

    private static async Task NothingMovedAsync(IPage page) => Assert.InRange(await page.EvaluateAsync<double>("() => scrollY"), 0, 10);

    private static Task<string> FocusAsync(IPage page) => page.EvaluateAsync<string>("() => document.activeElement.id || document.activeElement.tagName");
}
