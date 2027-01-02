using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A day written out from shadcn's parts (an input, a popover, a calendar: two controls over one member in one field) keeps the field's rule and its
///     message: a day left empty, text that is no day, digits alone, and a day picked from the calendar.
/// </summary>
public sealed class DayByHandTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Two_controls_over_one_member_keep_the_fields_rule_and_its_message()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(DayByHandTests), new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        var day = page.Locator("input[data-rask-day-typed]");
        var save = page.Locator("#save");
        await page.GotoAsync(app.BaseUrl + "/days-by-hand");

        await journey.StepAsync("a day left empty says it is required and nothing is saved", async () =>
        {
            await save.ClickAsync();

            await Expect(page.GetByText("This field is required.")).ToBeVisibleAsync();
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
        });
        await journey.StepAsync("text that is no day is said in words, ahead of required, and nothing is saved", async () =>
        {
            await day.FillAsync("zzz");
            await save.ClickAsync();

            await Expect(page.GetByText("Enter a valid date.")).ToBeVisibleAsync();
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
        });
        await journey.StepAsync("digits alone are read and the typed day is the one saved", async () =>
        {
            await day.FillAsync("20270105");
            await save.ClickAsync();

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=1");
            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked=2027-01-05");
        });
        await journey.StepAsync("a day picked from the calendar is the one saved", async () =>
        {
            await page.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Calendar" }).ClickAsync();
            await page.Locator("[data-slot=calendar] td[data-date='2027-01-20'] button").ClickAsync();
            await save.ClickAsync();

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=2");
            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked=2027-01-20");
        });
    }

    [Fact]
    public async Task A_day_that_may_be_empty_with_a_rule_of_the_pages_own_keeps_its_message_while_it_is_typed()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(DayByHandTests) + "Live", new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        var day = page.Locator("input[data-rask-day-typed]");
        var save = page.Locator("#save");
        await page.GotoAsync(app.BaseUrl + "/days-by-hand-live");

        await journey.StepAsync("a day left empty says what the page's own rule says", async () =>
        {
            await save.ClickAsync();

            await Expect(page.GetByText("Pick a day.")).ToBeVisibleAsync();
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
        });
        await journey.StepAsync("text that is no day is said in words as it is typed, and stays said when Save is pressed", async () =>
        {
            await day.FillAsync("zzz");
            await Expect(page.GetByText("Enter a valid date.")).ToBeVisibleAsync();

            await save.ClickAsync();

            await Expect(page.GetByText("Enter a valid date.")).ToBeVisibleAsync();
            await Expect(page.GetByText("Pick a day.")).ToHaveCountAsync(0);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
        });
        await journey.StepAsync("a day typed in digits is read and saved", async () =>
        {
            await day.FillAsync("20270105");
            await save.ClickAsync();

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=1");
            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked=2027-01-05");
        });
    }

    [Fact]
    public async Task A_day_in_a_component_of_the_apps_own_with_the_rule_on_the_typed_day_only_keeps_its_message()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(
            playwright.Browser, "server", nameof(DayByHandTests) + "Bare", new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        var day = page.Locator("input[data-rask-day-typed]");
        var save = page.Locator("#save");
        await page.GotoAsync(app.BaseUrl + "/days-by-hand-bare");

        await journey.StepAsync("a day left empty says what the form's rule says", async () =>
        {
            await save.ClickAsync();

            await Expect(page.GetByText("Pick a day.")).ToBeVisibleAsync();
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
        });
        await journey.StepAsync("text that is no day is said in words, ahead of the rule, and nothing is saved", async () =>
        {
            await day.FillAsync("zzz");
            await save.ClickAsync();

            await Expect(page.GetByText("Enter a valid date.")).ToBeVisibleAsync();
            await Expect(page.GetByText("Pick a day.")).ToHaveCountAsync(0);
            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=0");
        });
        await journey.StepAsync("digits alone are read and the typed day is saved", async () =>
        {
            await day.FillAsync("20270105");
            await save.ClickAsync();

            await Expect(page.Locator("#saved")).ToHaveTextAsync("saved=1");
            await Expect(page.Locator("#picked")).ToHaveTextAsync("picked=2027-01-05");
        });
    }
}
