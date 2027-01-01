using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The same member asked several times on one page, by a filter in a sheet nobody has opened and by the forms beside it or over it: every control has an id
///     of its own, its label, help and list name it and no other, and a press on a label goes to the control beside it.
/// </summary>
public sealed class SameNamesTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Twice = "() => { const ids = [...document.querySelectorAll('[id]')].map(e => e.id); return ids.filter((id, at) => ids.indexOf(id) !== at).join(' '); }";

    // Every label names a control, and the one its own field holds.
    private const string Astray = """
        () => [...document.querySelectorAll('[data-slot=field] label')].filter(l => l.closest('[data-slot=field]') !== document.getElementById(l.htmlFor)?.closest('[data-slot=field]')).map(l => l.textContent).join(' ')
        """;

    [Fact]
    public async Task Two_forms_and_a_shut_sheet_each_have_their_own_and_a_label_pressed_goes_to_its_own_control()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(SameNamesTests));
        var page = journey.Page;

        await journey.StepAsync("the first page has them apart, and the app that takes it over keeps them", async () =>
        {
            var drawn = await (await page.APIRequest.GetAsync(app.BaseUrl + "/same-names")).TextAsync();
            await page.GotoAsync(app.BaseUrl + "/same-names");
            await page.WaitForRask();
            foreach (var id in new[] { "f-name", "f-name-2", "f-town", "f-town-2" })
            {
                Assert.Contains($" id=\"{id}\"", drawn, StringComparison.Ordinal);
                await Expect(page.Locator($"[id='{id}']")).ToHaveCountAsync(1);
            }
        });
        await journey.StepAsync("a form that opens later takes none of theirs", async () =>
        {
            await page.GetByRole(AriaRole.Button, new() { Name = "Open the depot" }).ClickAsync();
            await Expect(page.Locator("#depot")).ToBeVisibleAsync();
            Assert.Equal("", await page.EvaluateAsync<string>(Twice));
            Assert.Equal("", await page.EvaluateAsync<string>(Astray));
        });
        await journey.StepAsync("each label pressed goes to its own", async () =>
        {
            foreach (var form in new[] { "#sender", "#depot" })
            {
                foreach (var label in new[] { "Name", "Weight" })
                {
                    await page.Locator(form).GetByText(label, new() { Exact = true }).ClickAsync();
                    await Expect(page.Locator(form).GetByRole(AriaRole.Textbox, new() { Name = label })).ToBeFocusedAsync();
                }

                await Expect(page.Locator(form).GetByRole(AriaRole.Textbox, new() { Name = "Name" })).ToHaveAccessibleDescriptionAsync("As it stands on the parcel.");
            }
        });
        await journey.StepAsync("the sheet opened, its choices are read, and a pick there is the filter's and no form's", async () =>
        {
            Assert.DoesNotContain("Filtered", await Read(page, app), StringComparison.Ordinal);
            await page.GetByRole(AriaRole.Button, new() { Name = "Filters" }).ClickAsync();
            var sheet = page.GetByRole(AriaRole.Dialog, new() { Name = "Filters" });
            await sheet.GetByText("Name", new() { Exact = true }).ClickAsync();
            await Expect(sheet.GetByRole(AriaRole.Textbox, new() { Name = "Name" })).ToBeFocusedAsync();

            await sheet.GetByRole(AriaRole.Combobox, new() { Name = "Town" }).ClickAsync();
            await page.GetByRole(AriaRole.Option, new() { Name = "Filtered 0002" }).ClickAsync();

            await page.WaitForURLAsync("**/same-names?town=2");
            await Expect(page.Locator("#sender [role=combobox]")).ToHaveValueAsync("");
            Assert.Single((await Read(page, app)).Split(' '), "Filtered");
            Assert.Equal("", await page.EvaluateAsync<string>(Twice));
        });
    }

    [Theory]
    [InlineData("opened by its address", true)]
    [InlineData("opened from the list", false)]
    public async Task A_form_over_a_list_whose_filters_ask_the_same_has_its_own(string way, bool byAddress)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(SameNamesTests) + (byAddress ? "-address" : "-list"));
        var page = journey.Page;
        var sheet = page.GetByRole(AriaRole.Dialog, new() { Name = "Change depot" });

        await journey.StepAsync(way, async () =>
        {
            await page.GotoAsync(app.BaseUrl + (byAddress ? "/depots/3/update" : "/depots"));
            await page.WaitForRask();
            await Expect(page.GetByText("North")).ToHaveCountAsync(1); // the list's rows are in: it has been drawn again
            if (!byAddress)
            {
                await page.GetByRole(AriaRole.Link, new() { Name = "Change" }).ClickAsync();
            }

            await Expect(sheet.GetByRole(AriaRole.Textbox, new() { Name = "Name" })).ToBeVisibleAsync();
            Assert.Equal("", await page.EvaluateAsync<string>(Twice));
            Assert.Equal("", await page.EvaluateAsync<string>(Astray));
        });
        await journey.StepAsync("its label goes to its own field, and only its own choices were read", async () =>
        {
            await sheet.GetByRole(AriaRole.Combobox, new() { Name = "Town" }).FocusAsync();
            await sheet.GetByText("Name", new() { Exact = true }).ClickAsync();
            await Expect(sheet.GetByRole(AriaRole.Textbox, new() { Name = "Name" })).ToBeFocusedAsync();
            var read = await Read(page, app);
            Assert.Contains("Town", read, StringComparison.Ordinal);
            Assert.DoesNotContain("Filtered", read, StringComparison.Ordinal);
        });
    }

    // What the pickers have read so far, said by a page that reads nothing itself.
    private static async Task<string> Read(IPage page, SampleApp app)
    {
        var words = await (await page.APIRequest.GetAsync(app.BaseUrl + "/filters/read")).TextAsync();
        var from = words.IndexOf('>', words.IndexOf("<output", StringComparison.Ordinal)) + 1;
        return words[from..words.IndexOf("</output>", from, StringComparison.Ordinal)];
    }
}
