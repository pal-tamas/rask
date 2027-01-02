using System.Globalization;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     What a reader's hands do to a form whose save is over before their gesture is, on <c>SubmitOncePage</c> — the same
///     on the server host (<c>SubmitOnceTests</c>) and in WebAssembly (<c>SubmitOnceJourneyTests</c>).
/// </summary>
internal static class SubmitOnceJourneys
{
    /// <summary>The second click of a double click saves nothing more; the next press does.</summary>
    internal static async Task ADoubleClickSavesOnceAsync(IPage page, int saved)
    {
        var (x, y) = await MiddleOfSaveAsync(page);
        await page.Mouse.ClickAsync(x, y);
        await SavedAsync(page, saved + 1);

        // The save is over and the button free: only the browser's own count says it is the same gesture.
        await page.Mouse.MoveAsync(x, y);
        await page.Mouse.DownAsync(new() { ClickCount = 2 });
        await page.Mouse.UpAsync(new() { ClickCount = 2 });
        await SavedInAllAsync(page, saved + 1);
        await page.Mouse.ClickAsync(x, y);

        await SavedInAllAsync(page, saved + 2);
    }

    /// <summary>Enter held down saves once; pressed again, once more.</summary>
    internal static async Task AHeldEnterSavesOnceAsync(IPage page, int saved)
    {
        await page.FocusAsync("#name");
        await page.Keyboard.DownAsync("Enter");
        await SavedAsync(page, saved + 1);
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.UpAsync("Enter");
        await SavedInAllAsync(page, saved + 1);

        await page.Keyboard.PressAsync("Enter");

        await SavedInAllAsync(page, saved + 2);
    }

    /// <summary>Two presses, by mouse or by what counts no clicks — a screen reader, a script — are two saves.</summary>
    internal static async Task TwoPressesSaveTwiceAsync(IPage page, int saved)
    {
        var (x, y) = await MiddleOfSaveAsync(page);
        await page.Mouse.ClickAsync(x, y);
        await SavedAsync(page, saved + 1);
        await page.Mouse.ClickAsync(x, y);
        await SavedAsync(page, saved + 2);
        await page.EvaluateAsync("() => document.getElementById('save').click()");
        await SavedAsync(page, saved + 3);

        await page.EvaluateAsync("() => document.getElementById('save').click()");

        await SavedInAllAsync(page, saved + 4);
    }

    /// <summary>A double click a rule refused leaves the form as one refused press does: corrected, it saves at the next.</summary>
    internal static async Task ADoubleClickThatIsRefusedLeavesTheFormReadyAsync(IPage page, int saved)
    {
        await page.Locator("#name").FillAsync("");
        await page.DblClickAsync("#save");
        await Expect(page.Locator("#name-error")).ToHaveTextAsync("A name, please.");
        await Expect(page.Locator("#save")).ToBeEnabledAsync();
        await SavedInAllAsync(page, saved);

        await page.Locator("#name").FillAsync("South");
        await page.ClickAsync("#save");

        await SavedInAllAsync(page, saved + 1);
        await Expect(page.Locator("#name-error")).ToHaveCountAsync(0);
    }

    /// <summary>Waits for the count, and for the form to be free again.</summary>
    internal static async Task SavedAsync(IPage page, int saves)
    {
        await Expect(page.Locator("#saves")).ToHaveTextAsync("saves=" + saves.ToString(CultureInfo.InvariantCulture), new() { Timeout = 20_000 });
        await Expect(page.Locator("#save")).ToBeEnabledAsync();
    }

    /// <summary>
    ///     That many saves and no more to come: events run in the order they were sent, so once a press sent after all of
    ///     them has been answered, every save there was has shown.
    /// </summary>
    internal static async Task SavedInAllAsync(IPage page, int saves)
    {
        await SavedAsync(page, saves);
        var turn = int.Parse(await page.Locator("#turns").InnerTextAsync(), CultureInfo.InvariantCulture) + 1;
        await page.EvaluateAsync("() => document.getElementById('turn').click()");
        await Expect(page.Locator("#turns")).ToHaveTextAsync(turn.ToString(CultureInfo.InvariantCulture));
        Assert.Equal("saves=" + saves.ToString(CultureInfo.InvariantCulture), await page.Locator("#saves").InnerTextAsync());
    }

    private static async Task<(float X, float Y)> MiddleOfSaveAsync(IPage page)
    {
        var box = await page.Locator("#save").BoundingBoxAsync() ?? throw new InvalidOperationException("The button is not drawn.");
        return (box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }
}
