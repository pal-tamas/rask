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

    /// <summary>On <see cref="EarlyChoicePage" />: chooses what nobody listens to, and sends the form. The select opens early in the browser host only: on the server its script comes after the runtime.</summary>
    public static async Task ChoosesAndSendsAsync(IPage page, bool opensTheSelect)
    {
        if (opensTheSelect)
        {
            await page.Locator("[role=combobox]").ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Euro" }).ClickAsync();
            await Expect(page.Locator("[role=combobox]")).ToHaveTextAsync("Euro");
        }

        await page.GetByRole(AriaRole.Radio, new() { Name = "Large" }).ClickAsync();
        await page.ClickAsync("#send");
    }

    /// <summary>The app took the form once, with what was chosen and not the defaults, and the page still shows it.</summary>
    public static async Task TheChoicesAreTakenAsync(IPage page, float timeout, bool openedTheSelect)
    {
        await Expect(page.Locator("#said")).ToHaveTextAsync(openedTheSelect ? "1 eur b" : "1 usd b", new() { Timeout = timeout });
        await Expect(page.Locator("[role=combobox]")).ToHaveTextAsync(openedTheSelect ? "Euro" : "Dollar");
        await Expect(page.GetByRole(AriaRole.Radio, new() { Name = "Large" })).ToBeCheckedAsync();
    }

    /// <summary>The reader is told on the button he pressed, which has the focus and waits no longer.</summary>
    public static async Task ItSaysThatNothingWasSentAsync(IPage page)
    {
        var send = page.Locator("#send");
        await Expect(send).Not.ToHaveAttributeAsync("data-loading", "");
        await Expect(send).ToBeFocusedAsync();
        Assert.Equal("The page wasn't ready to take what you sent, so nothing was changed.", await send.EvaluateAsync<string>("b => b.validationMessage"));
        Assert.Null(await page.Locator("#sign-in").GetAttributeAsync("aria-busy"));
    }

    /// <summary>The runtime never comes: he is told, a letter typed takes the message off, and the next press says it again. What he typed stands.</summary>
    public static async Task EveryPressIsAnsweredAsync(IPage page)
    {
        await ItSaysThatNothingWasSentAsync(page);
        await page.FillAsync("#name", "Ada Lovelace");
        Assert.Equal("", await page.Locator("#send").EvaluateAsync<string>("b => b.validationMessage"));

        await page.ClickAsync("#send");

        await ItSaysThatNothingWasSentAsync(page);
        Assert.Equal("Ada Lovelace", await page.InputValueAsync("#name"));
    }
}
