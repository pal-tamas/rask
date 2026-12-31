using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form written of shadcn's parts alone (<c>NotePage</c> in tests/Rask.Ui.Sample) waits as it saves and asks as it is left, with nothing in the app that
///     says so and no dialog placed.
/// </summary>
public sealed class KitFormTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task Its_button_waits_with_shadcns_spinner_until_the_save_is_done_and_saves_once()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(KitFormTests));
        var page = journey.Page;
        var save = page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Save" });
        var spinner = save.Locator("[data-slot=spinner]");

        await journey.StepAsync("before it, no spinner", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/note");
            await page.WaitForRask();
            await Expect(spinner).ToBeHiddenAsync();
        });
        await journey.StepAsync("while it saves: disabled, busy, and as wide as shadcn's own example", async () =>
        {
            await Answers("Hold", "held");
            await save.ClickAsync();
            await Expect(save).ToBeDisabledAsync();
            await Expect(save).ToHaveAttributeAsync("aria-busy", "true");
            await Expect(spinner).ToBeVisibleAsync();
            // Its padding glides to the spinner's (shadcn's transition-all): measured once that has ended.
            var widths = await page.EvaluateAsync<double[]>("""
                async () => {
                    const buttons = ['#as-shadcn', 'dialog button[type=submit]'].map(b => document.querySelector(b));
                    buttons.forEach(b => { b.style.width = 'max-content'; });
                    await Promise.all(buttons.flatMap(b => b.getAnimations()).map(a => a.finished));
                    return buttons.map(b => b.getBoundingClientRect().width);
                }
                """);
            Assert.Equal(widths[0], widths[1], 0.01);
        });
        await journey.StepAsync("a second press saves nothing", async () =>
        {
            await save.ClickAsync(new() { Force = true });
            await Answers("Answer", "free");
            await page.WaitForRask();
            await Expect(page.Locator("#saves")).ToHaveTextAsync("1 saved");
            await Expect(save).ToBeEnabledAsync();
            await Expect(save).Not.ToHaveAttributeAsync("aria-busy", "true");
            await Expect(spinner).ToBeHiddenAsync();
        });

        // The save's own wait, from another tab: a page runs one handler at a time.
        async Task Answers(string press, string says)
        {
            var other = await page.Context.NewPageAsync();
            await other.GotoAsync(app.BaseUrl + "/picks/answers");
            await other.WaitForRask();
            await other.GetByRole(AriaRole.Button, new() { Name = press }).ClickAsync();
            await Expect(other.Locator("output")).ToHaveTextAsync(says);
            await other.CloseAsync();
        }
    }

    [Theory]
    [InlineData("en-GB", "Unsaved changes", "Leave without saving?", "Stay", "Leave")]
    [InlineData("hu-HU", "Mentetlen változások", "Elveti a módosításokat?", "Mégse", "Elvetés")]
    public async Task Left_unsaved_it_asks_in_the_readers_language_and_untouched_or_saved_it_does_not(string locale, string heading, string question, string stay, string leave)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(KitFormTests) + "-" + locale, new() { Locale = locale });
        var page = journey.Page;
        var text = page.GetByRole(AriaRole.Textbox, new() { Name = "Text" });
        var cancel = page.GetByRole(AriaRole.Button, new() { Name = "Cancel" });
        var asked = page.GetByRole(AriaRole.Alertdialog, new() { Name = heading });

        await journey.StepAsync("untouched, it closes at once", async () =>
        {
            await Open();
            await cancel.ClickAsync();
            await page.WaitForURLAsync("**/senders");
        });
        await journey.StepAsync("saved, it closes at once", async () =>
        {
            await Open();
            await text.FillAsync("By the gate");
            await page.GetByRole(AriaRole.Dialog).GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
            await Expect(page.Locator("#saves")).ToHaveTextAsync("1 saved");
            await page.WaitForRask();
            await cancel.ClickAsync();
            await page.WaitForURLAsync("**/senders");
        });
        await journey.StepAsync("changed, it asks: staying keeps what was typed, leaving closes it", async () =>
        {
            await Open();
            await text.FillAsync("By the gate");
            await cancel.ClickAsync();
            await Expect(asked).ToContainTextAsync(question);
            await asked.GetByRole(AriaRole.Button, new() { Name = stay }).ClickAsync();
            await Expect(asked).ToHaveCountAsync(0);
            await Expect(text).ToHaveValueAsync("By the gate");

            await cancel.ClickAsync();
            await asked.GetByRole(AriaRole.Button, new() { Name = leave }).ClickAsync();
            await page.WaitForURLAsync("**/senders");
        });

        async Task Open()
        {
            await page.GotoAsync(app.BaseUrl + "/note");
            await page.WaitForRask();
        }
    }
}
