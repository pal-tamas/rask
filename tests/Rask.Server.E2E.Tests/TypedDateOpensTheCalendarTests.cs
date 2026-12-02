using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A typed <c>Ui.DatePicker</c> bound in a form and NOT live: what is typed goes with the next action, and the
///     calendar it opens is drawn in the browser — so it opens on the typed date with nothing sent, and on today
///     for parts left half filled. A day picked in it is written into the parts the same way.
/// </summary>
/// <remarks>
///     One journey over one form: a day picked in the calendar, then a whole date typed and saved, then a part erased.
/// </remarks>
public sealed class TypedDateOpensTheCalendarTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Popup = "[data-ui-date-picker]:has(#leaves) [popover]";

    private static ILocator Part(IPage page, string kind) => page.Locator($"#leaves [data-rask-segment=\"{kind}\"]");

    private static async Task OpenCalendarAsync(IPage page)
    {
        await page.Locator("#leaves > svg").Last.ClickAsync();
        await Expect(page.Locator(Popup)).ToBeVisibleAsync();
    }

    private static Task<string> TodayAsync(IPage page) =>
        page.EvaluateAsync<string>("s => JSON.parse(document.querySelector(s).closest('[data-rask-calendar]').getAttribute('data-rask-calendar')).today", Popup);

    [Fact]
    public async Task A_typed_date_picker_opens_its_calendar_on_what_was_typed_and_sends_nothing_until_the_form_does()
    {
        SocketFrames? frames = null;
        await using var session = await HookSession.OpenAsync<PickerEditPage>(
            playwright, journey: nameof(TypedDateOpensTheCalendarTests), beforeLoad: opened =>
            {
                frames = SocketFrames.Of(opened);
                return Task.CompletedTask;
            });
        await session.HooksLoadedAsync();
        var socket = frames!;
        // The socket's hello is behind what a journey counts (SocketHello).
        await socket.OpenedAsync();
        var page = session.Page;

        await session.StepAsync("a day picked in the calendar is shown in the parts before anything is sent", async () =>
        {
            await OpenCalendarAsync(page);
            var sentBefore = socket.Sent;

            await page.Locator(Popup + " td[data-date=\"2026-03-20\"] button").ClickAsync();

            await Expect(Part(page, "day")).ToHaveValueAsync("20");
            await Expect(Part(page, "month")).ToHaveValueAsync("03");
            Assert.Equal(0, socket.Sent - sentBefore);
            if (await page.Locator(Popup).IsVisibleAsync())
            {
                await page.Keyboard.PressAsync("Escape");
            }

            await Expect(page.Locator(Popup)).ToBeHiddenAsync();
        });
        await session.StepAsync("a whole date typed and not yet sent is the day the calendar opens on, and opening sends nothing", async () =>
        {
            await Part(page, "month").ClickAsync();
            await page.Keyboard.TypeAsync("08202026");
            var sentBefore = socket.Sent;
            await OpenCalendarAsync(page);
            await Expect(page.Locator(Popup + " td[data-selected]")).ToHaveAttributeAsync("data-date", "2026-08-20");
            var sentByOpening = socket.Sent - sentBefore;
            await page.Keyboard.PressAsync("Escape");
            await page.ClickAsync("#save");

            Assert.Equal(0, sentByOpening);
            await Expect(page.Locator("#saved")).ToContainTextAsync("saved=2026-08-20|");
        });
        await session.StepAsync("parts left half filled open the calendar on today with nothing marked", async () =>
        {
            await Part(page, "day").ClickAsync();
            await page.Keyboard.PressAsync("Backspace");
            await OpenCalendarAsync(page);
            var today = await TodayAsync(page);

            await Expect(page.Locator(Popup + " td[data-selected]")).ToHaveCountAsync(0);
            await Expect(page.Locator(Popup + $" td[data-date=\"{today}\"]:not([data-outside])")).ToHaveCountAsync(1);
        });
    }
}
