using System.Text.Json;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form in a sheet, a dialog or a drawer lays itself out (<c>PanelsPage</c> in tests/Rask.Ui.Sample, which writes no class for it): what is in it scrolls,
///     whatever it is, the header and the footer stay, and what the keyboard reaches is never under the footer.
/// </summary>
public sealed class FormInAPanelTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // Once the panel has come in: where its parts stand, and whether anything but the form scrolls.
    private const string Places = """
        async () => {
            const form = document.getElementById('form'), panel = form.parentElement, foot = form.querySelector('[data-slot$=-footer]'), first = document.getElementById('first');
            await Promise.all(document.getAnimations().filter(a => a.effect.getComputedTiming().iterations !== Infinity).map(a => a.finished.catch(() => 0)));
            const box = e => { const b = e.getBoundingClientRect(); return { top: b.top, bottom: b.bottom, left: b.left, right: b.right }; };
            return JSON.stringify({ panel: box(panel), foot: box(foot), first: box(first), form: box(form), height: innerHeight,
                scrolls: form.scrollHeight > form.clientHeight + 1, aside: form.scrollWidth > form.clientWidth, panelScrolls: panel.scrollHeight > panel.clientHeight + 1 });
        }
        """;

    [Theory]
    [InlineData("sheet", "few", 1280, 800)]
    [InlineData("sheet", "many", 1280, 800)]
    [InlineData("sheet", "many", 390, 700)]
    [InlineData("dialog", "few", 1280, 800)]
    [InlineData("dialog", "many", 1280, 600)]
    [InlineData("dialog", "many", 390, 700)]
    [InlineData("drawer", "many", 390, 700)]
    public async Task What_is_in_it_scrolls_and_the_footer_stays_at_the_foot(string panel, string parts, int width, int height)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", $"{nameof(FormInAPanelTests)}-{panel}-{parts}-{width}", new() { ViewportSize = new() { Width = width, Height = height } });
        var page = journey.Page;

        await journey.StepAsync("as it opens", async () =>
        {
            await page.GotoAsync($"{app.BaseUrl}/panels/{panel}/{parts}");
            await page.WaitForRask();
            var at = await Look(page);

            Assert.Equal(parts == "many", at.Scrolls);
            Assert.False(at.Aside, "the form scrolls sideways");
            Assert.False(at.PanelScrolls, "the panel scrolls beside its form");
            Assert.True(at.Panel.Bottom <= at.Height + 0.5 && at.Panel.Top >= -0.5, $"the panel leaves the window: {at.Panel}");
            // The footer ends with the panel, but for what the look leaves around it.
            Assert.InRange(at.Panel.Bottom - at.Foot.Bottom, -0.5, 24.5);
            Assert.InRange(at.First.Left - at.Panel.Left, 15, 25);
            Assert.InRange(at.Panel.Right - at.First.Right, 15, 40); // a bar may stand there
        });
        await journey.StepAsync("scrolled to its end, the footer has not moved and the last field is whole above it", async () =>
        {
            var before = await Look(page);
            await page.EvaluateAsync("() => { const f = document.getElementById('form'); f.scrollTop = f.scrollHeight; }");
            var after = await Look(page);

            Assert.Equal(before.Foot.Top, after.Foot.Top, 0.6);
            Assert.True(await page.EvaluateAsync<bool>("""
                () => { const f = document.getElementById('form'), foot = f.querySelector('[data-slot$=-footer]').getBoundingClientRect(), inputs = [...f.querySelectorAll('input')]; return inputs.at(-1).getBoundingClientRect().bottom <= foot.top; }
                """), "the last field stands under the footer");
        });
        await journey.StepAsync("the keyboard brings every field out from under the footer", async () =>
        {
            await page.EvaluateAsync("() => { document.getElementById('form').scrollTop = 0; document.querySelector('#form input').focus(); }");
            for (var fields = await page.Locator("#form input").CountAsync(); fields > 0; fields--)
            {
                var hidden = await page.EvaluateAsync<string>("""
                    () => { const at = document.activeElement, b = at.getBoundingClientRect(), form = document.getElementById('form'), foot = form.querySelector('[data-slot$=-footer]').getBoundingClientRect();
                        return at.closest('#form input') && (b.bottom > foot.top + 0.5 || b.top < form.getBoundingClientRect().top - 0.5) ? at.id + ' ' + b.bottom + ' under ' + foot.top : ''; }
                    """);
                Assert.Equal("", hidden);
                await page.Keyboard.PressAsync("Tab");
            }
        });
    }

    [Fact]
    public async Task A_class_of_the_pages_own_wins_and_a_sheet_with_no_form_stays_as_it_is()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(FormInAPanelTests) + "-own");
        var page = journey.Page;

        await journey.StepAsync("the page's class", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/panels/sheet/own");
            await page.WaitForRask();
            await Expect(page.Locator("#form")).ToHaveCSSAsync("padding-left", "0px");
            await Expect(page.Locator("#form")).ToHaveCSSAsync("row-gap", "0px");
        });
        await journey.StepAsync("no form", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/panels/bare/few");
            await page.WaitForRask();
            await Expect(page.Locator("#bare")).ToHaveCSSAsync("overflow-y", "visible");
            await Expect(page.Locator("[data-slot=sheet-footer]")).ToHaveCSSAsync("position", "static");
        });
    }

    [Fact]
    public async Task A_form_over_its_list_says_it_is_saved_on_the_list()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(FormInAPanelTests) + "-saved");
        var page = journey.Page;

        await journey.StepAsync("saved, its window closes and the list says so", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/depots/3/update");
            await page.WaitForRask();
            await page.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();

            await page.WaitForURLAsync("**/depots");
            await Expect(page.Locator("[data-slot=toast]")).ToContainTextAsync("The depot is saved.");
        });
    }

    private static async Task<Where> Look(IPage page) => JsonSerializer.Deserialize<Where>(await page.EvaluateAsync<string>(Places), JsonSerializerOptions.Web)!;

    private sealed record Box(double Top, double Bottom, double Left, double Right);

    private sealed record Where(Box Panel, Box Foot, Box First, Box Form, double Height, bool Scrolls, bool Aside, bool PanelScrolls);
}
