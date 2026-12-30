using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests;

/// <summary>
///     The calendar, date picker and time picker on their pages in the UI tab, in a browser: the keys, the focus, the
///     popup and the sheet a phone gets, which no markup assertion can see. One journey per page, over one load of it.
/// </summary>
/// <remarks>
///     What they render — the clear button's place in the Tab order, a picker with no type drawing typed fields, a
///     datetime picker's Select waiting disabled — is <c>Rask.Old.Tests</c>' <c>UiDatePickerTests</c>,
///     <c>UiTimePickerTests</c>, <c>UiDatePickerBindTests</c> and <c>UiDatetimePickerTests</c>.
/// </remarks>
public sealed class UiKitPickersTests(WasmExampleAppFixture app, PlaywrightFixture pw)
    : SharedSmokeTests(pw)
{
    private const string FocusedDay = "() => document.activeElement.closest('[data-date]')?.getAttribute('data-date') ?? ''";

    protected override string BaseUrl => app.BaseUrl;
    protected override string FixtureName => "Wasm";
    protected override string ServerLog => app.ServerLog;

    [Fact]
    public Task The_calendar_pages_months_picks_a_day_writes_a_range_once_whole_and_carries_the_focus_on_the_arrows() => RunAsync(async () =>
    {
        await OpenUiPageAsync("calendar", "Calendar");
        var calendar = Page.Locator("[data-testid='ui-calendar'] [data-ui-calendar]").First;

        await StepAsync("every example renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-calendar|ui-calendar-bound|ui-calendar-multiple|ui-calendar-range|ui-calendar-range-limits|ui-calendar-size|ui-calendar-static|ui-calendar-max|ui-calendar-unavailable|ui-calendar-today|ui-calendar-header|ui-calendar-inputs|ui-calendar-fixed|ui-calendar-start|ui-calendar-open|ui-calendar-force|ui-calendar-weeks|ui-calendar-locale"));

        await StepAsync("the calendar changes month and picks a day", async () =>
        {
            var state = Page.Locator("[data-testid='ui-calendar-state']");
            await calendar.ScrollIntoViewIfNeededAsync();

            await Expect(state).ToContainTextAsync("No date chosen");

            // Paging months is an ordinary re-render — there is no web component here to ask.
            var first = calendar.Locator("td[data-date]:not([data-outside])").First;
            var before = await first.GetAttributeAsync("data-date");
            await calendar.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Next month" })
                .ClickAsync();
            await Expect(first).Not.ToHaveAttributeAsync("data-date", before ?? "",
                new LocatorAssertionsToHaveAttributeOptions { Timeout = 15_000 });

            await first.Locator("button").ClickAsync();
            await Expect(state).ToContainTextAsync("Chosen:", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(first).ToHaveAttributeAsync("aria-selected", "true");
        });

        await StepAsync("a range is written only once it has both ends", async () =>
        {
            var range = Page.Locator("[data-testid='ui-calendar-range'] [data-ui-calendar]");
            await range.ScrollIntoViewIfNeededAsync();
            var days = range.Locator("[data-month]").First.Locator("td[data-date]:not([data-outside])");
            var state = Page.Locator("[data-testid='ui-calendar-stay']");

            // The first click is drawn as the start and written nowhere: the page still has no stay.
            await days.Nth(9).Locator("button").ClickAsync();
            await Expect(days.Nth(9)).ToHaveAttributeAsync("data-start", "",
                new LocatorAssertionsToHaveAttributeOptions { Timeout = 15_000 });
            await Expect(state).ToHaveTextAsync("No range chosen.");

            await days.Nth(14).Locator("button").ClickAsync();
            await Expect(state).ToContainTextAsync("-10 to ", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(state).ToContainTextAsync("-15");
            await Expect(days.Nth(12)).ToHaveAttributeAsync("data-in-range", "");
        });

        await StepAsync("the arrows carry the focus through the calendar and the page does not scroll", async () =>
        {
            // The tab stop is the day the second step chose; every key below is counted from wherever it is.
            await calendar.ScrollIntoViewIfNeededAsync();
            await calendar.Locator("td button[tabindex='0']").FocusAsync();
            var start = DateOnly.ParseExact(await Page.EvaluateAsync<string>(FocusedDay), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            var scrolled = await Page.EvaluateAsync<double>("() => scrollY");

            // A day on, then five weeks down — into another month whatever today is. After each key the BROWSER's
            // focus is on that day's button, which is what the next key is pressed on.
            await Page.Keyboard.PressAsync("ArrowRight");
            await FocusIsOnAsync(start.AddDays(1));
            for (var week = 1; week <= 5; week++)
            {
                await Page.Keyboard.PressAsync("ArrowDown");
                await FocusIsOnAsync(start.AddDays(1 + (7 * week)));
            }

            // A paging key pages a month and lets go of the focus, as Flux UI's calendar does.
            await Page.Keyboard.PressAsync("PageDown");
            await Page.WaitForFunctionAsync("() => document.activeElement === document.body", null,
                new PageWaitForFunctionOptions { Timeout = 15_000 });

            // The tab stop is named again once the focus has fallen: an arrow pressed on it carries the focus on.
            var stop = calendar.Locator("td button[tabindex='0']");
            await Expect(stop).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await stop.FocusAsync();
            var paged = DateOnly.ParseExact(await Page.EvaluateAsync<string>(FocusedDay), "yyyy-MM-dd", CultureInfo.InvariantCulture);
            await Page.Keyboard.PressAsync("ArrowLeft");
            await FocusIsOnAsync(paged.AddDays(-1));

            // None of it scrolled the page behind the grid.
            Assert.Equal(scrolled, await Page.EvaluateAsync<double>("() => scrollY"));
        });
    });

    [Fact]
    public Task The_date_picker_opens_its_grid_takes_presets_typed_days_and_its_clear_button_and_is_a_sheet_on_a_phone() => RunAsync(async () =>
    {
        var picker = Page.Locator("[data-testid='ui-date-picker'] [data-ui-date-picker]").First;
        var field = picker.Locator("[data-ui-date-picker-button]");
        var dialog = picker.Locator("dialog");
        var presets = Page.Locator("[data-testid='ui-date-picker-presets'] [data-ui-date-picker]");
        var presetField = presets.Locator("[data-ui-date-picker-button]");
        var presetDialog = presets.Locator("dialog");

        // The journey's one load: the old address, which lands on this page.
        await StepAsync("the old data input page sends the reader on to the date picker page", async () =>
        {
            await Page.GotoAsync($"{Docs}/ui/data-input/");

            await Expect(Page).ToHaveURLAsync(new Regex("/ui/date-picker/$"),
                new PageAssertionsToHaveURLOptions { Timeout = 30_000 });

            await Expect(Page.Locator("main h1")).ToContainTextAsync("Date picker",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await WaitForInteractiveAsync();
        });

        await StepAsync("every example renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-date-picker|ui-date-picker-bound|ui-date-picker-moment|ui-date-picker-input|ui-date-picker-typed|ui-date-picker-range|ui-date-picker-limits|ui-date-picker-range-inputs|ui-date-picker-with-inputs|ui-date-picker-native|ui-date-picker-presets|ui-date-picker-preset-list|ui-date-picker-unavailable|ui-date-picker-today|ui-date-picker-header|ui-date-picker-fixed|ui-date-picker-start|ui-date-picker-open|ui-date-picker-weeks|ui-date-picker-locale|ui-date-picker-clearable"));

        await StepAsync("an open picker rests the focus on nothing, with no ring after a key", async () =>
        {
            await field.ScrollIntoViewIfNeededAsync();
            await field.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            // A key makes the focus visible, as Tab into the form before it did on an app's page.
            await Page.Keyboard.PressAsync("Shift");

            // The browser lets go of a focused element it stops drawing on its own time, after the placeholder's display
            // is already none: waited for, not read the same instant.
            await Expect(picker.Locator("[data-ui-focus-placeholder]")).ToBeHiddenAsync();
            await Page.WaitForFunctionAsync("() => document.activeElement === document.body", null,
                new PageWaitForFunctionOptions { Timeout = 15_000 });
            await Expect(dialog).ToHaveCSSAsync("outline-style", "none");

            // Shut again with nothing chosen, for the next step's first look at the picker.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(dialog).ToBeHiddenAsync();
        });

        await StepAsync("a picker opens the grid and closes on the pick", async () =>
        {
            await Expect(field).ToContainTextAsync("Select a date");
            await field.ClickAsync();

            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            await Expect(field).ToHaveAttributeAsync("aria-expanded", "true");

            await dialog.Locator("td[data-date]:not([data-outside]) button:not([disabled])").Nth(4).ClickAsync();

            // Closed by the same click, the choice reached C#, and the field shows it.
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(Page.Locator("[data-testid='ui-date-picker-state']")).ToContainTextAsync("Chosen: ",
                new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(field).Not.ToContainTextAsync("Select a date");
        });

        await StepAsync("a preset writes its range and closes the picker", async () =>
        {
            await presetField.ScrollIntoViewIfNeededAsync();
            await presetField.ClickAsync();

            await Expect(presetDialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            await presetDialog.GetByRole(AriaRole.Radio, new LocatorGetByRoleOptions { Name = "Today", Exact = true }).ClickAsync();

            await Expect(presetDialog).ToBeHiddenAsync();
            await Expect(presetField).ToContainTextAsync("Today", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(Page.Locator("[data-testid='ui-date-picker-presets-state']")).ToContainTextAsync("Range: ");
        });

        await StepAsync("an arrow in the presets chooses the next one, which closes the picker and locks the page meanwhile", async () =>
        {
            await presetField.ClickAsync();
            await Expect(presetDialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            // The page behind the open picker neither scrolls nor takes the pointer, as under Flux's.
            await Expect(Page.Locator("html")).ToHaveAttributeAsync("data-rask-locked", "all");

            // The tab stop is the chosen preset — Today, from the step before, the first of them — and the arrow walks
            // to the next and chooses it, as a radio group does; a chosen preset closes Flux's picker and hands the
            // focus back to its button.
            await presetDialog.Locator("[role='radio'][tabindex='0']").FocusAsync();
            await Page.Keyboard.PressAsync("ArrowDown");

            await Expect(presetDialog).ToBeHiddenAsync(new LocatorAssertionsToBeHiddenOptions { Timeout = 15_000 });
            await Expect(presetField).ToContainTextAsync("Yesterday", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(presetField).ToBeFocusedAsync();
            await Expect(presetDialog.Locator("[role='radio'][value='yesterday']")).ToHaveAttributeAsync("aria-checked", "true");
            await Expect(Page.Locator("html")).Not.ToHaveAttributeAsync("data-rask-locked", "all");
        });

        await StepAsync("a clear button sits inside its picker in a row and empties it", async () =>
        {
            var row = Page.Locator("[data-testid='ui-picker-clear']");
            var state = Page.Locator("[data-testid='ui-picker-clear-state']");
            await row.ScrollIntoViewIfNeededAsync();

            foreach (var trigger in new[] { "[data-ui-date-picker-button]", "[data-ui-time-picker-button]" })
            {
                var box = (await row.Locator(trigger).BoundingBoxAsync())!;
                var clear = row.Locator(trigger).Locator("[aria-label='Clear']");
                var button = (await clear.BoundingBoxAsync())!;

                // Inside the trigger, centred on it, before its chevron: not under the row.
                Assert.InRange(button.Y, box.Y, box.Y + box.Height - button.Height);
                Assert.InRange(button.X + button.Width, box.X + (box.Width / 2), box.X + box.Width - 20);
                Assert.Equal(box.Y + (box.Height / 2), button.Y + (button.Height / 2), 1.0);
                await clear.ClickAsync();
            }

            await Expect(state).ToHaveTextAsync("No day, no time", new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
            await Expect(row.Locator("[data-ui-date-picker-button]")).ToContainTextAsync("Select a date");
            await Expect(row.Locator("[aria-label='Clear']:visible")).ToHaveCountAsync(0);
        });

        await StepAsync("a date picker with no type is typed, keeps a moment's time and says what a value object refuses", async () =>
        {
            var example = Page.Locator("[data-testid='ui-date-picker-moment']");
            var state = Page.Locator("[data-testid='ui-date-picker-moment-state']");
            var keys = new KeyboardTypeOptions { Delay = 60 };
            var wait = new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 };
            await example.ScrollIntoViewIfNeededAsync();

            // The DateTime keeps 14:30 on the day typed; the value object refuses a day after today, and takes one before.
            await example.Locator("#ui-date-picker-due [data-rask-segment='month']").ClickAsync();
            await Page.Keyboard.TypeAsync("12092026", keys);
            await Expect(state).ToHaveTextAsync("Due 2026-12-09 14:30, not invoiced.", wait);
            await example.Locator("#ui-date-picker-invoiced [data-rask-segment='month']").ClickAsync();
            await Page.Keyboard.TypeAsync("01052099", keys);
            await Expect(Page.Locator("#ui-date-picker-invoiced-error")).Not.ToBeEmptyAsync();
            await example.Locator("#ui-date-picker-invoiced [data-rask-segment='month']").ClickAsync();
            await Page.Keyboard.TypeAsync("01052026", keys);

            await Expect(state).ToHaveTextAsync("Due 2026-12-09 14:30, invoiced 2026-01-05.", wait);
        });

        await StepAsync("a date typed into the fields is committed and only the room beside them opens the calendar", async () =>
        {
            var typed = Page.Locator("[data-testid='ui-date-picker-input'] [data-ui-date-picker]");
            var calendar = typed.Locator("dialog");
            await typed.ScrollIntoViewIfNeededAsync();

            // A press in a field puts the caret there and opens nothing. 3 can only be March, so it moves on.
            await typed.Locator("[data-rask-segment='month']").ClickAsync();
            await Page.Keyboard.TypeAsync("3152027", new KeyboardTypeOptions { Delay = 60 });

            await Expect(Page.Locator("[data-testid='ui-date-picker-input-state']")).ToHaveTextAsync("Chosen: 2027-03-15",
                new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
            await Expect(typed.Locator("[data-rask-segment='month']")).ToHaveValueAsync("03");
            await Expect(typed.Locator("[data-rask-segment='year']")).ToHaveValueAsync("2027");
            await Expect(calendar).ToBeHiddenAsync();

            // The chevron beside the fields opens the calendar, on the month that was typed.
            await typed.Locator("[data-ui-group-target] > svg").Last.ClickAsync();
            await Expect(calendar).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            await Expect(calendar.Locator("[data-month]").First).ToContainTextAsync("March 2027");
            await Expect(calendar.Locator("td[data-date='2027-03-15']")).ToHaveAttributeAsync("aria-selected", "true");

            // Shut again, so the page is not locked behind it for the last step.
            await Page.Keyboard.PressAsync("Escape");
            await Expect(calendar).ToBeHiddenAsync();
        });

        // Last, as it leaves the page at a phone's width. The picker already holds the day the grid step chose, so what
        // Cancel keeps is that day, and the first day pressed here is another (pressing the chosen one would take it off).
        await StepAsync("on a phone the picker is a sheet that writes its day only when Select date is pressed", async () =>
        {
            var state = Page.Locator("[data-testid='ui-date-picker-state']");
            var days = dialog.Locator("td[data-date]:not([data-outside]) button:not([disabled])");
            var chosen = await state.TextContentAsync() ?? "";
            var shown = await field.TextContentAsync() ?? "";
            await Page.SetViewportSizeAsync(390, 844);
            await field.ScrollIntoViewIfNeededAsync();
            await field.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            // The page has heard that this is the sheet: no day closes the popup any more.
            await Expect(dialog.Locator("[popovertargetaction]")).ToHaveCountAsync(0, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            var box = await dialog.BoundingBoxAsync();
            var day = await days.Nth(4).BoundingBoxAsync();

            // A pick marks the day; Cancel leaves the value as it was.
            await days.Nth(5).ClickAsync();
            await Expect(dialog.Locator("td[data-selected]")).ToHaveCountAsync(1, new LocatorAssertionsToHaveCountOptions { Timeout = 15_000 });
            await Expect(dialog).ToBeVisibleAsync();
            await Expect(state).ToHaveTextAsync(chosen);
            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Cancel", Exact = true }).ClickAsync();
            await Expect(dialog).ToBeHiddenAsync();
            await Expect(field).ToHaveTextAsync(shown);

            // Opened again, another day, and the button writes it.
            await field.ClickAsync();
            await Expect(dialog).ToBeVisibleAsync();
            await days.Nth(6).ClickAsync();
            await Expect(dialog.Locator("td[data-selected] button")).ToHaveTextAsync("7", new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
            await dialog.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = "Select date", Exact = true }).Last.ClickAsync();

            await Expect(dialog).ToBeHiddenAsync();
            await Expect(state).ToContainTextAsync("Chosen: ", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(state).Not.ToHaveTextAsync(chosen);
            await Expect(field).Not.ToHaveTextAsync(shown);
            Assert.Equal(324, box!.Width);
            Assert.Equal(33, box.X);
            Assert.Equal(44, day!.Width);
            Assert.Equal(44, day.Height);
        });
    });

    [Fact]
    public Task A_datetime_pickers_day_and_time_make_its_value_and_a_separate_date_and_time_stack_on_a_phone() => RunAsync(async () =>
    {
        await OpenUiPageAsync("datetime-picker", "Datetime picker");

        await StepAsync("every example renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-datetime-picker|ui-datetime-picker-bound|ui-datetime-picker-range|ui-datetime-picker-limits|ui-datetime-picker-input|ui-datetime-picker-interval|ui-datetime-picker-default|ui-datetime-picker-min-max|ui-datetime-picker-min-max-times|ui-datetime-picker-unavailable|ui-datetime-picker-format|ui-datetime-picker-clearable|ui-datetime-picker-confirmation|ui-datetime-picker-trigger|ui-datetime-picker-calendar|ui-datetime-picker-open|ui-datetime-picker-locale|ui-datetime-picker-separate"));

        await StepAsync("a range's days and times make its value once Select is pressed", async () =>
        {
            var range = Page.Locator("[data-testid='ui-datetime-picker-range'] [data-ui-datetime-picker]").First;
            var state = Page.Locator("[data-testid='ui-datetime-picker-range-state']");
            await range.ScrollIntoViewIfNeededAsync();
            await range.Locator("[data-ui-datetime-picker-button]").ClickAsync();
            var days = range.Locator("dialog td[data-date]:not([data-outside]) button:not([disabled])");
            await days.Nth(3).ClickAsync();
            await days.Nth(5).ClickAsync();
            await range.Locator("[data-ui-datetime-picker-time=start] button[role=combobox]").ClickAsync();
            await range.Locator("[data-ui-datetime-picker-time=start] [data-time='09:00']").ClickAsync();
            await range.Locator("[data-ui-datetime-picker-time=end] button[role=combobox]").ClickAsync();
            await range.Locator("[data-ui-datetime-picker-time=end] [data-time='17:00']").ClickAsync();
            await range.Locator("[data-ui-datetime-picker-select]").ClickAsync();

            await Expect(state).ToContainTextAsync("T09:00 to ", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(state).ToContainTextAsync("T17:00");
            // Select hides the popup, so the page behind it takes the pointer again for the next step.
            await Expect(range.Locator("dialog")).Not.ToBeVisibleAsync();
        });

        await StepAsync("a time picked beside a day closes the picker with the moment on its button", async () =>
        {
            var picker = Page.Locator("[data-testid='ui-datetime-picker'] [data-ui-datetime-picker]").First;
            var state = Page.Locator("[data-testid='ui-datetime-picker-state']");
            await picker.ScrollIntoViewIfNeededAsync();
            await picker.Locator("[data-ui-datetime-picker-button]").ClickAsync();

            // The example opens five days on, at 10:30. Its own day pressed again is no day (Flux's toggle), so the day
            // pressed here is never the chosen one — on the 6th of a month the 11th was, and the time had no day to join.
            await picker.Locator("dialog td[data-date]:not([data-outside]):not([aria-selected=true]) button:not([disabled])").Nth(10).ClickAsync();
            await picker.Locator("[data-rask-calendar-part=times] [data-time='14:30']").ClickAsync();

            await Expect(state).ToContainTextAsync("T14:30", new LocatorAssertionsToContainTextOptions { Timeout = 15_000 });
            await Expect(picker.Locator("dialog")).Not.ToBeVisibleAsync();
            await Expect(picker.Locator("[data-ui-datetime-picker-button]")).ToContainTextAsync("at 2:30 PM");
        });

        // Last, as it leaves the page at a phone's width.
        await StepAsync("a separate date and time sit side by side sized by their classes and stack on a phone", async () =>
        {
            var example = Page.Locator("[data-testid='ui-datetime-picker-separate']");
            var date = example.Locator("[data-ui-date-picker]").First;
            var time = example.Locator("[data-ui-time-picker]").First;
            await date.ScrollIntoViewIfNeededAsync();

            var wideDate = await date.BoundingBoxAsync();
            var wideTime = await time.BoundingBoxAsync();
            await Page.SetViewportSizeAsync(390, 844);
            await Expect(time).ToHaveCSSAsync("width", new Regex("^(?!160px$)"), new LocatorAssertionsToHaveCSSOptions { Timeout = 15_000 });
            var phoneDate = await date.BoundingBoxAsync();
            var phoneTime = await time.BoundingBoxAsync();

            Assert.Equal(160, wideTime!.Width);
            Assert.Equal(wideDate!.Y, wideTime.Y);
            Assert.True(wideDate.Width + 8 + wideTime.Width <= 384, $"the row is {wideDate.Width + 8 + wideTime.Width}px wide.");
            Assert.Equal(phoneDate!.Width, phoneTime!.Width);
            Assert.True(phoneTime.Y >= phoneDate.Y + phoneDate.Height, "the time picker is not under the date picker.");
            Assert.True(phoneDate.Width <= 256, $"the date picker is {phoneDate.Width}px wide.");
        });
    });

    [Fact]
    public Task A_time_picker_follows_the_keyboard_commits_a_typed_time_and_closes_its_list_on_the_pick() => RunAsync(async () =>
    {
        await OpenUiPageAsync("time-picker", "Time picker");
        var picker = Page.Locator("[data-testid='ui-time-picker'] [data-ui-time-picker]").First;
        var field = picker.GetByRole(AriaRole.Combobox);
        var list = picker.GetByRole(AriaRole.Listbox);

        await StepAsync("every example renders with a real size", () => RealSize.EveryExampleAsync(Page,
            "ui-time-picker|ui-time-picker-bound|ui-time-picker-input|ui-time-picker-typed|ui-time-picker-multiple|ui-time-picker-format|ui-time-picker-interval|ui-time-picker-min-max|ui-time-picker-unavailable|ui-time-picker-open|ui-time-picker-locale"));

        // Before the pick: with a time chosen the list would open scrolled to it, and the scroll proved here would be there
        // before a key was pressed.
        await StepAsync("the time list follows the keyboard inside itself and a typed time is committed", async () =>
        {
            await field.ScrollIntoViewIfNeededAsync();
            await field.FocusAsync();

            // Closed, Enter does nothing — Flux's button, not a native one — and an arrow opens the list.
            await Page.Keyboard.PressAsync("Enter");
            await Expect(list).ToBeHiddenAsync();
            await Page.Keyboard.PressAsync("ArrowDown");
            await Expect(list).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });
            var scrolled = await Page.EvaluateAsync<double>("() => scrollY");

            // Past the visible window: the list scrolls to keep the active time in view, the page stays, and the
            // button keeps the focus.
            for (var step = 0; step < 14; step++)
            {
                await Page.Keyboard.PressAsync("ArrowDown");
            }

            await Page.WaitForFunctionAsync("list => list.scrollTop > 0", await list.ElementHandleAsync(),
                new PageWaitForFunctionOptions { Timeout = 15_000 });
            await Expect(field).ToBeFocusedAsync();
            Assert.Equal(scrolled, await Page.EvaluateAsync<double>("() => scrollY"));
            await Page.Keyboard.PressAsync("Escape");
            await Expect(list).ToBeHiddenAsync();

            // The typed trigger: 9 can only be nine o'clock, so the hour moves on; `p` makes it the afternoon.
            var typed = Page.Locator("[data-testid='ui-time-picker-input'] [data-ui-time-picker]");
            await typed.ScrollIntoViewIfNeededAsync();
            await typed.Locator("[data-rask-segment='hour']").ClickAsync();
            await Page.Keyboard.TypeAsync("930p", new KeyboardTypeOptions { Delay = 60 });

            await Expect(typed.Locator("input[type='hidden']")).ToHaveValueAsync("21:30",
                new LocatorAssertionsToHaveValueOptions { Timeout = 15_000 });
            await Expect(typed.Locator("[popover]")).ToBeHiddenAsync();
        });

        await StepAsync("a time picker opens its list and closes on the pick", async () =>
        {
            await field.ScrollIntoViewIfNeededAsync();
            await field.ClickAsync();
            await Expect(list).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            await list.Locator("[data-time='09:30']").ClickAsync();

            await Expect(list).ToBeHiddenAsync();
            await Expect(Page.Locator("[data-testid='ui-time-picker-state']")).ToHaveTextAsync("Chosen: 09:30",
                new LocatorAssertionsToHaveTextOptions { Timeout = 15_000 });
        });
    });

    private Task FocusIsOnAsync(DateOnly day) =>
        Page.WaitForFunctionAsync(
            "day => document.activeElement.closest('[data-date]')?.getAttribute('data-date') === day",
            day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            new PageWaitForFunctionOptions { Timeout = 15_000 });
}
