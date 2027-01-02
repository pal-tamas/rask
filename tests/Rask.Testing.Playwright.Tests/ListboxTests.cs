namespace Rask.Testing.Playwright.Tests;

/// <summary>Two selects over the same rows, one just chosen in: its list is on its way out, still seen, while the next one is asked for.</summary>
public sealed class ListboxTests(RaskSite<Program> site) : IClassFixture<RaskSite<Program>>
{
    // A press opens a list at once, as the kit's does, and one that closes stays for a while: here for good, so what a test sees is no matter of time.
    private const string Selects = """
        <form>
          <label id="from-label">From</label>
          <button type="button" role="combobox" aria-labelledby="from-label" aria-controls="from-list" aria-expanded="false">Box</button>
          <div id="from-list" role="listbox"><div role="option" data-rask-list-text="Box">Box</div><div role="option" data-rask-list-text="Crate">Crate</div></div>
          <label id="to-label">To</label>
          <button type="button" role="combobox" aria-labelledby="to-label" aria-controls="to-list" aria-expanded="false">Choose</button>
          <div id="to-list" role="listbox" hidden>
            <div role="option" data-rask-list-text="Box premium">Box premium</div>
            <div role="option" data-rask-list-text="Box"><span>Box</span><span>oak, 20 l</span></div>
            <div role="option" data-rask-list-text="Crate">Crate</div>
          </div>
        </form>
        <script>
          document.querySelectorAll('[role=combobox]').forEach(button => {
            const list = document.getElementById(button.getAttribute('aria-controls'));
            button.onclick = () => { list.hidden = false; button.setAttribute('aria-expanded', 'true'); };
            list.onclick = pressed => {
              button.textContent = pressed.target.closest('[role=option]').dataset.raskListText;
              button.setAttribute('aria-expanded', 'false');
            };
          });
        </script>
        """;

    [Fact]
    public async Task The_option_is_chosen_in_the_fields_own_list_while_another_is_still_closing()
    {
        var page = await Page();

        await Listbox.Choose(page, "To", "Crate");

        Assert.Equal(("Box", "Crate"), await Said(page));
    }

    // Called by its words, whatever stands under them, and never the longer name.
    [Fact]
    public async Task An_option_with_a_detail_is_chosen_exactly_by_its_words()
    {
        var page = await Page();

        await Listbox.ChooseExactly(page.Locator("form"), "To", "Box");

        Assert.Equal(("Box", "Box"), await Said(page));
    }

    private static async Task<(string From, string To)> Said(Microsoft.Playwright.IPage page)
    {
        var buttons = await page.Locator("[role=combobox]").AllInnerTextsAsync();
        return (buttons[0], buttons[1]);
    }

    private async Task<Microsoft.Playwright.IPage> Page()
    {
        var context = await site.Context();
        var page = await context.NewPageAsync();
        await page.SetContentAsync(Selects);
        return page;
    }
}
