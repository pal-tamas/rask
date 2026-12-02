using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     <c>Ui.DayAndTime</c> and <c>Ui.DatePicker</c> typed (its default) on the UI tab (#1297), in a browser: the day and the time
///     typed key by key, the time waiting for a day, the seconds a moment keeps, and the row that puts the time beneath
///     the day on a phone. One journey over one load of the page, at a desktop's width and then a phone's.
/// </summary>
public sealed class UiKitDayAndTimeTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private static readonly KeyboardTypeOptions Keys = new() { Delay = 60 };

    protected override string BaseUrl => app.BaseUrl;

    protected override string FixtureName => "Wasm";

    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task A_day_and_a_time_typed_are_saved_together_or_apart_and_a_phone_stacks_them_with_their_messages() => RunAsync(async () =>
    {
        await OpenUiPageAsync("day-and-time", "Day and time");
        var pair = Page.Locator("[data-testid='ui-day-and-time'] [data-ui-day-and-time]");
        var parts = Page.Locator("[data-testid='ui-day-and-time-parts']");
        var partsHour = parts.Locator("[data-ui-time-picker] [data-rask-segment='hour']");

        await StepAsync("a day and then a time typed are saved as one moment", async () =>
        {
            var hour = pair.Locator("[data-ui-time-picker] [data-rask-segment='hour']");
            await pair.ScrollIntoViewIfNeededAsync();
            await Expect(hour).ToBeDisabledAsync();

            // The site reads English: month, day, year. 3 can only be March, so it moves on.
            await pair.Locator("[data-ui-date-picker] [data-rask-segment='month']").ClickAsync();
            await Page.Keyboard.TypeAsync("3152027", Keys);
            await Expect(hour).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = 15_000 });
            await hour.ClickAsync();
            await Page.Keyboard.TypeAsync("0930a", Keys);
            await Page.Locator("[data-testid='ui-day-and-time'] button[type='submit']").ClickAsync();

            await Expect(Page.Locator("#udt-said")).ToHaveTextAsync("Saved 2027-03-15 09:30.", new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
        });

        await StepAsync("a day and a time kept apart say two messages, then save each member", async () =>
        {
            await parts.ScrollIntoViewIfNeededAsync();
            await Expect(partsHour).ToBeDisabledAsync();

            await parts.Locator("button[type='submit']").ClickAsync();
            await Expect(Page.Locator("#udt-parts-error")).ToHaveTextAsync("The Day field is required.", new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
            await Expect(Page.Locator("#udt-parts-time-error")).ToHaveTextAsync("The Time field is required.");
            await parts.Locator("[data-ui-date-picker] [data-rask-segment='month']").ClickAsync();
            await Page.Keyboard.TypeAsync("3152027", Keys);
            await Expect(partsHour).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = 15_000 });
            await partsHour.ClickAsync();
            await Page.Keyboard.TypeAsync("0930a", Keys);
            await parts.Locator("button[type='submit']").ClickAsync();

            await Expect(Page.Locator("#udt-parts-said")).ToHaveTextAsync("Saved 2027-03-15 at 09:30.", new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
        });

        await StepAsync("on a phone the time stands beneath the day and nothing scrolls sideways", async () =>
        {
            // The rest of the journey is at a phone's width: the row is drawn by the stylesheet, so the page resized
            // is laid out as a page loaded at that width.
            await Page.SetViewportSizeAsync(390, 844);
            await pair.ScrollIntoViewIfNeededAsync();

            var day = await pair.Locator("> [data-ui-date-picker]").BoundingBoxAsync();
            var time = await pair.Locator("> [data-ui-time-picker]").BoundingBoxAsync();
            var row = await pair.BoundingBoxAsync();

            Assert.NotNull(day);
            Assert.NotNull(time);
            Assert.True(time.Y >= day.Y + day.Height, $"the time at {time.Y} is beside the day ending at {day.Y + day.Height}");
            Assert.True(day.Width <= row!.Width + 0.5, "the day runs past its row");
            Assert.Equal(0, await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth"));
        });

        await StepAsync("on a phone a rule of the day speaks under the day and the time stands beneath it", async () =>
        {
            // The second step saved 15 March 2027 at 09:30 here. 14 March 2027 is a Sunday, which the day's own rule
            // refuses; the time is fine. Typed over the saved day, part by part, as a reader corrects it.
            await parts.ScrollIntoViewIfNeededAsync();
            await parts.Locator("[data-ui-date-picker] [data-rask-segment='month']").ClickAsync();
            await Page.Keyboard.TypeAsync("3142027", Keys);
            await Expect(partsHour).ToBeEnabledAsync(new LocatorAssertionsToBeEnabledOptions { Timeout = 15_000 });
            await partsHour.ClickAsync();
            await Page.Keyboard.TypeAsync("0930a", Keys);
            await parts.Locator("button[type='submit']").ClickAsync();
            await Expect(Page.Locator("#udt-parts-error")).ToHaveTextAsync("Nothing is delivered on a Sunday.", new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });

            var day = await parts.Locator("[data-ui-date-picker]").BoundingBoxAsync();
            var said = await Page.Locator("#udt-parts-error").BoundingBoxAsync();
            var time = await parts.Locator("[data-ui-time-picker]").BoundingBoxAsync();
            Assert.NotNull(day);
            Assert.NotNull(said);
            Assert.NotNull(time);
            Assert.True(said.Y >= day.Y + day.Height, $"the day's message at {said.Y} is not under the day ending at {day.Y + day.Height}");
            Assert.True(time.Y >= said.Y + said.Height, $"the time at {time.Y} is beside the day's message ending at {said.Y + said.Height}");
            await Expect(Page.Locator("#udt-parts-time-error")).ToBeHiddenAsync();
            // The refused day saved nothing: the page still says what the second step saved.
            await Expect(Page.Locator("#udt-parts-said")).ToHaveTextAsync("Saved 2027-03-15 at 09:30.");
            Assert.Equal(0, await Page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth"));
        });
    });
}
