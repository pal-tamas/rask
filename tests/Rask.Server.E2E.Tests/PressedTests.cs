using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A page that arrives while the reader presses a button waits for the click (<c>rask-press.ts</c>), in a real browser:
///     over the socket, over HTTP, and across a connection that drops with the button down.
/// </summary>
public sealed class PressedTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_page_that_arrives_during_a_press_is_drawn_after_its_click(bool overHttp)
    {
        await using var session = await HookSession.OpenAsync<PressedPage>(
            playwright, beforeLoad: PressedJourneys.InstallAsync, blockWebSockets: overHttp,
            journey: nameof(PressedTests) + (overHttp ? "-http" : "-socket"));

        foreach (var (name, run) in PressedJourneys.All)
        {
            await session.StepAsync(name, () => run(session.Page));
        }
    }

    // The message goes as the field is corrected, and Save moves up from under the pointer: as it was reported.
    [Fact]
    public async Task A_save_pressed_as_the_message_above_it_goes_saves_once()
    {
        await using var session = await HookSession.OpenAsync<SubmitOncePage>(
            playwright, beforeLoad: PressedJourneys.InstallAsync, journey: nameof(PressedTests) + "-message");
        var page = session.Page;

        await session.StepAsync("a save pressed as the message above it goes", async () =>
        {
            await page.Locator("#name").FillAsync("");
            await page.ClickAsync("#save");
            await Expect(page.Locator("#name-error")).ToHaveTextAsync("A name, please.");
            await Expect(page.Locator("#save")).ToBeEnabledAsync();
            // Said to the page before the press and answered during it, as on a slow line.
            await page.HoverAsync("#save");
            var box = (await page.Locator("#save").BoundingBoxAsync())!;
            await page.Mouse.DownAsync();
            var before = await page.EvaluateAsync<int>("() => window.__pages");
            await page.EvaluateAsync(
                "() => { const name = document.getElementById('name'); name.value = 'South'; name.dispatchEvent(new InputEvent('input', { bubbles: true })); }");
            await page.WaitForFunctionAsync("before => window.__pages > before", before);
            await PressedJourneys.FramesAsync(page);
            Assert.Equal(box.Y, (await page.Locator("#save").BoundingBoxAsync())!.Y);
            await page.Mouse.UpAsync();

            await SubmitOnceJourneys.SavedInAllAsync(page, 1);
            await Expect(page.Locator("#name-error")).ToHaveCountAsync(0);
        });
    }

    [Fact]
    public async Task A_connection_dropped_with_the_button_down_loses_no_page()
    {
        await using var session = await HookSession.OpenAsync<PressedPage>(
            playwright, beforeLoad: async page =>
            {
                await PressedJourneys.InstallAsync(page);
                await page.AddInitScriptAsync(
                    "window.__sockets = []; window.WebSocket = class extends WebSocket { constructor(...a) { super(...a); window.__sockets.push(this); } };");
            },
            journey: nameof(PressedTests) + "-dropped");
        var page = session.Page;

        await session.StepAsync("pages that waited, and those of the next connection, are all drawn", async () =>
        {
            await PressedJourneys.FreshAsync(page);
            await page.HoverAsync("#press");
            await page.Mouse.DownAsync();
            await PressedJourneys.ArrivesAsync(page, "row");
            await PressedJourneys.ArrivesAsync(page, "row");
            await page.EvaluateAsync("() => window.__sockets.at(-1).close()");
            await page.WaitForFunctionAsync("() => window.__sockets.length > 1 && window.__sockets.at(-1).readyState === 1");
            await PressedJourneys.ArrivesAsync(page, "row");
            await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=0");
            await page.Mouse.UpAsync();

            await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=3");
            await page.ClickAsync("#press");
            await page.ClickAsync("#row");
            await Expect(page.Locator("#rows")).ToHaveTextAsync("rows=4");
            await Expect(page.Locator("#presses")).ToHaveTextAsync("presses=2");
        });
    }
}
