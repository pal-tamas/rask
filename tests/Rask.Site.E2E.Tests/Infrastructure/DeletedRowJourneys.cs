using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests.Infrastructure;

/// <summary>Where a keyboard reader stands after deleting a row of <c>DeletedRowPage</c>, whichever host draws it.</summary>
internal static class DeletedRowJourneys
{
    internal static async Task AnothersDeletionMovesOnlyAFocusThatWasInItAsync(IPage page)
    {
        await page.FocusAsync("#elsewhere");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.Locator("#plain-edit-a")).ToHaveCountAsync(0);
        await Expect(page.Locator("#elsewhere")).ToBeFocusedAsync();
    }

    internal static async Task ARowSomebodyElseDeletesHandsItsFocusOnAsync(IPage page)
    {
        await page.ClickAsync("#later");
        await page.FocusAsync("#plain-edit-a");

        await Expect(page.Locator("#plain-edit-a")).ToHaveCountAsync(0);
        await Expect(page.Locator("#plain-edit-b")).ToBeFocusedAsync();
    }

    /// <summary>From the middle row to the next, from the last to the one before, from the only one to what is left of the list.</summary>
    internal static async Task DeletingRowAfterRowStaysInTheListAsync(IPage page)
    {
        await page.FocusAsync("#plain-delete-b");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#plain-delete-c")).ToBeFocusedAsync();

        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#plain-delete-a")).ToBeFocusedAsync();

        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#plain")).ToHaveTextAsync("Nothing here.");
        await Expect(page.Locator("#plain")).ToBeFocusedAsync();

        // Focusable only while it holds focus.
        await page.FocusAsync("#elsewhere");
        await Expect(page.Locator("#plain")).Not.ToHaveAttributeAsync("tabindex", "-1");
    }

    internal static async Task DeletingFromTheRowsMenuWithAQuestionAsync(IPage page)
    {
        await page.FocusAsync("#menus-more-b");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#menus li").Nth(1).GetByRole(AriaRole.Menuitem)).ToBeVisibleAsync();
        await page.Keyboard.PressAsync("ArrowDown");
        await page.Keyboard.PressAsync("Enter");
        await page.FocusAsync("[data-rask-confirm-dialog=go]");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.Locator("#menus li")).ToHaveCountAsync(2);
        await Expect(page.Locator("#menus-more-c")).ToBeFocusedAsync();
    }

    /// <summary>The render that takes the row closes the dialog that held focus.</summary>
    internal static async Task DeletingFromADialogThePageClosesAsync(IPage page)
    {
        await page.FocusAsync("#dialogs-delete-c");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#ask-yes")).ToBeFocusedAsync();
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.Locator("#dialogs li")).ToHaveCountAsync(2);
        await Expect(page.Locator("#dialogs-delete-b")).ToBeFocusedAsync();
    }

    /// <summary>A key that is held repeats: it deletes one row, not the ones focus arrives on.</summary>
    internal static async Task EnterHeldDownDeletesOneRowAsync(IPage page)
    {
        await page.FocusAsync("#plain-delete-a");
        await page.Keyboard.DownAsync("Enter");
        await Expect(page.Locator("#plain-delete-b")).ToBeFocusedAsync();
        await page.Keyboard.DownAsync("Enter");
        await page.Keyboard.UpAsync("Enter");
        await page.FocusAsync("#plain-edit-b");
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.Locator("#edited")).ToHaveTextAsync("edited 1");
        await Expect(page.Locator("#plain tr")).ToHaveCountAsync(2);
    }

    internal static async Task AVirtualListHandsOnADeletedRowAndNotAScrolledOneAsync(IPage page)
    {
        await page.FocusAsync("#many-r2");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#many-r3")).ToBeFocusedAsync();

        // Row by row out of sight, as a wheel turns.
        for (var top = 60; top <= 1800; top += 60)
        {
            await page.EvaluateAsync("top => { document.querySelector('#many').scrollTop = top; return new Promise(done => requestAnimationFrame(() => setTimeout(done, 20))); }", top);
        }

        await Expect(page.Locator("#many-r3")).ToHaveCountAsync(0);
        Assert.Equal("BODY", await page.EvaluateAsync<string>("() => document.activeElement.tagName"));
    }

    internal static async Task WhatIsOnlyDrawnAnewMovesNoFocusAsync(IPage page)
    {
        await page.FocusAsync("#redrawn-open-a");
        await page.Keyboard.PressAsync("Enter");
        await Expect(page.Locator("#redrawn-close-a")).ToBeVisibleAsync();
        await page.FocusAsync("#steps-next-1");
        // Listening before the key is pressed, so awaited: a call left running is overtaken by the press, and would then wait for a change that has been.
        await page.EvaluateAsync("""
            () => { window.moved = new Promise(done => {
                document.addEventListener('focusin', e => done(e.target.id), {once: true});
                new MutationObserver(() => setTimeout(() => setTimeout(() => done('nothing'), 0), 0)).observe(document.querySelector('#steps'), {childList: true});
            }); }
            """);
        await page.Keyboard.PressAsync("Enter");

        await Expect(page.Locator("#steps-next-2")).ToBeVisibleAsync();
        Assert.Equal("nothing", await page.EvaluateAsync<string>("() => window.moved"));
    }

    /// <summary>All of it, each part on the page loaded again.</summary>
    internal static async Task AllAsync(IPage page, Func<string, Func<Task>, Task> step, Func<Task> loadAgain)
    {
        (string Name, Func<IPage, Task> Walk)[] walks =
        [
            ("a row deleted from elsewhere takes no focus", AnothersDeletionMovesOnlyAFocusThatWasInItAsync),
            ("a row somebody else deletes hands its focus on", ARowSomebodyElseDeletesHandsItsFocusOnAsync),
            ("deleting row after row stays in the list", DeletingRowAfterRowStaysInTheListAsync),
            ("from the row's menu, with a question", DeletingFromTheRowsMenuWithAQuestionAsync),
            ("from a dialog the page closes", DeletingFromADialogThePageClosesAsync),
            ("Enter held down deletes one row", EnterHeldDownDeletesOneRowAsync),
            ("a virtual list hands on a deleted row, not one scrolled away", AVirtualListHandsOnADeletedRowAndNotAScrolledOneAsync),
            ("what is only drawn anew moves no focus", WhatIsOnlyDrawnAnewMovesNoFocusAsync),
        ];
        foreach (var (name, walk) in walks)
        {
            await step(name, async () =>
            {
                await loadAgain();
                await walk(page);
            });
        }
    }
}
