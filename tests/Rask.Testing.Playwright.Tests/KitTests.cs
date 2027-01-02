using Microsoft.Playwright;

namespace Rask.Testing.Playwright.Tests;

/// <summary>The helpers over a page drawn with <c>Rask.Ui</c> (Rask.Testing.Fixture.App's <c>/kit/{all}</c>), in Chromium.</summary>
public sealed class KitTests(RaskSite<Program> site) : IClassFixture<RaskSite<Program>>
{
    [Fact]
    public async Task A_form_is_refused_filled_chosen_in_and_saved()
    {
        await using var journey = await site.Journey(nameof(KitTests) + "Form");
        var page = journey.Page;
        IReadOnlyList<string> refused = [];
        await journey.Step("opens the form", () => Open(page));

        await journey.Step("saves it empty", async () =>
        {
            await page.Submit();
            refused = await page.FormErrors();
        });
        await journey.Step("fills it", () => page.Fill(("Name", "Ann")));
        await journey.Step("picks a size by the label", () => Listbox.Choose(page, "Size", "Large"));
        await journey.Step("picks a depot by the member", () => Listbox.Choose(page.Locator("form"), "Depot", "South depot"));
        await journey.Step("saves it", () => page.Submit());

        Assert.Equal(["Fill this in."], refused);
        Assert.Equal("Ann, Large, 2", await page.Locator("#said").TextContentAsync());
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_rows_menu_is_chosen_from_and_its_question_answered()
    {
        await using var journey = await site.Journey(nameof(KitTests) + "Row");
        var page = journey.Page;
        var ann = page.Locator("tbody tr").Filter(new() { HasText = "Ann" });
        await journey.Step("opens the list", () => Open(page));

        await journey.Step("edits a row", async () =>
        {
            await ann.ChooseInMenu("edit");
            await Controls.Said(page, "Editing Ann.");
        });
        await journey.Step("keeps it", async () =>
        {
            await ann.ChooseInMenu("remove");
            await Controls.Answer(page, "No");
            await page.Settled();
        });
        var kept = await ann.CountAsync();
        await journey.Step("deletes it", async () =>
        {
            await ann.ChooseInMenu("remove");
            await Controls.Answer(page);
            await ann.WaitForAsync(new() { State = WaitForSelectorState.Detached });
        });

        Assert.Equal(1, kept);
        Assert.Equal(1, await page.Locator("tbody tr").CountAsync());
        Assert.Equal(1, await page.Locator("[data-slot=table-cell] [data-rask-key=remove]").CountAsync());
        Assert.Empty(journey.Problems);
    }

    private static async Task Open(IPage page)
    {
        await page.GotoAsync(global::Rask.Testing.Fixture.App.Routes.KitPage("all"));
        await page.Settled();
    }
}
