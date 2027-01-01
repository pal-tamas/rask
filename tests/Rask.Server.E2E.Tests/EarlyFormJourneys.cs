using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>What a reader does on <see cref="EarlyFormPage" /> before its runtime is there, the same on both hosts.</summary>
internal static class EarlyFormJourneys
{
    public const string Secret = "correct-horse";

    /// <summary>Fills the form in and presses its button twice.</summary>
    public static async Task SignInTwiceAsync(IPage page)
    {
        await page.FillAsync("#name", "Ada");
        await page.FillAsync("#password", Secret);
        await page.ClickAsync("#send");
        await page.ClickAsync("#send");
    }

    /// <summary>Nothing typed was asked for, by any request of the page, and the page is where it was.</summary>
    public static void NothingTypedIsInAnAddress(IPage page, IReadOnlyCollection<string> asked)
    {
        Assert.EndsWith("/early-form", page.Url, StringComparison.Ordinal);
        Assert.DoesNotContain(asked, static url => url.Contains(Secret, StringComparison.Ordinal) || url.Contains("Ada", StringComparison.Ordinal));
    }

    /// <summary>The app took the form once, with all that was typed.</summary>
    public static async Task ItIsTakenOnceAsync(IPage page, float timeout)
    {
        await Expect(page.Locator("#said")).ToHaveTextAsync("1 as Ada with 13 characters", new() { Timeout = timeout });
        await page.WaitForTimeoutAsync(500); // a second one would follow at once
        await Expect(page.Locator("#said")).ToHaveTextAsync("1 as Ada with 13 characters");
    }
}
