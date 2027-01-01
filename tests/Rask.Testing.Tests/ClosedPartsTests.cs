#pragma warning disable RASK014 // test-defined components constructed directly

namespace Rask.Testing.Tests;

using static Rask.Markup;

/// <summary>What stands closed in the markup is seen by nobody until what opens it is pressed, as in a browser.</summary>
public sealed partial class ClosedPartsTests
{
    private sealed partial class Page : Component
    {
        private readonly List<string> _heard = [];

        protected override Component? Render() =>
        [
            Button.Command(ButtonCommand.ShowModal).CommandFor("filters")["Filters"],
            Button.OnClick(() => _heard.Add("behind"))["Behind"],
            Dialog.Id("filters").AriaLabel("Filters").Data("rask-modal", "any").OnToggle(e => _heard.Add(e.NewState)).OnClose(() => _heard.Add("close"))[
                Label.For("country")["Country"], Input.Value("").Id("country").OnInput(v => _heard.Add(v)),
                Button.Command(ButtonCommand.RequestClose).CommandFor("filters")["Done"]
            ],
            Button.PopoverTarget("menu").AriaLabel("More")["…"],
            Div.Id("menu").Popover(Popover.Auto)[Button.Role("menuitem").OnClick(() => _heard.Add("copied"))["Copy"], P["Below"]],
            Details[Summary["History"], P["Made in May"]],
            Div.Hidden(true)[Button["Nobody's"]],
            Div.Inert(true)[Button.OnClick(() => _heard.Add("inert"))["Waiting"]],
            P.Id("heard")[string.Join(' ', _heard)]
        ];
    }

    private static Rendered Open() => Rendered.Render(new Page());

    [Theory]
    [InlineData("#country", "a closed dialog, which \"Filters\" opens")]
    [InlineData("#menu p", "a closed popover, which \"…\" opens")]
    [InlineData("details p", "a closed <details>, which \"History\" opens")]
    [InlineData("div[hidden] button", "a hidden part of the page")]
    public void What_is_closed_is_not_found_and_the_failure_says_what_opens_it(string selector, string where)
    {
        var page = Open();

        Assert.False(page.Exists(selector));
        Assert.Empty(page.FindAll(selector));
        Assert.Contains($"that a reader sees: it stands in {where}.", Assert.Throws<InvalidOperationException>(() => page.Find(selector)).Message, StringComparison.Ordinal);
        Assert.Contains("Made in May", page.Html, StringComparison.Ordinal); // the markup says it all
    }

    [Fact]
    public async Task The_words_and_the_controls_of_a_closed_part_are_nobodys()
    {
        var page = Open();
        page.Patience = TimeSpan.FromMilliseconds(50);

        page.DoesNotShow("Country");
        page.DoesNotShow("Made in May");
        Assert.Contains("stands in a closed <details>, which \"History\" opens", Assert.Throws<PageException>(() => page.Shows("Made in May")).Message, StringComparison.Ordinal);
        Assert.Contains("which \"Filters\" opens", (await Assert.ThrowsAsync<PageException>(() => page.Type("HU").Into("Country"))).Message, StringComparison.Ordinal);
        Assert.Contains("which \"…\" opens", (await Assert.ThrowsAsync<PageException>(async () => await page.Click("Copy"))).Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_dialog_opens_and_closes_by_its_own_buttons_and_the_page_hears_of_it()
    {
        var page = Open();

        await page.Click("Filters");
        await page.Type("HU").Into("Country");
        Assert.Equal("open HU", page.TextOf("#heard"));
        await page.Click("Done");

        Assert.False(page.Exists("#country"));
        Assert.Equal("open HU closed close", page.TextOf("#heard"));
    }

    [Fact]
    public async Task What_stands_behind_an_open_window_or_is_inert_is_seen_and_not_pressed()
    {
        var page = Open();
        page.Shows("Waiting");
        Assert.Contains("inert", (await Assert.ThrowsAsync<PageException>(async () => await page.Click("Waiting"))).Message, StringComparison.Ordinal);

        await page.On("button[commandfor=\"filters\"]").Click();

        page.Shows("Behind");
        Assert.Contains("\"Behind\" is behind the open window \"Filters\"", (await Assert.ThrowsAsync<PageException>(async () => await page.Click("Behind"))).Message, StringComparison.Ordinal);
        await page.Click("Done");
        await page.Click("Behind");
        Assert.EndsWith("behind", page.TextOf("#heard"), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_menu_closes_after_its_row_is_pressed_and_by_a_press_beside_it()
    {
        var page = Open();

        await page.Click("More");
        page.Shows("Below");
        await page.Click("Copy");
        Assert.False(page.Exists("#menu"));
        Assert.Equal("copied", page.TextOf("#heard"));

        await page.Click("More");
        await page.Click("Behind");
        Assert.False(page.Exists("#menu"));
    }

    [Fact]
    public async Task A_folded_part_opens_and_folds_by_its_summary()
    {
        var page = Open();

        await page.Click("History");
        page.Shows("Made in May");
        await page.Click("History");

        page.DoesNotShow("Made in May");
    }

    private sealed partial class Told : Component
    {
        private bool _isOpen;

        protected override Component? Render() =>
        [
            Button.OnClick(() => _isOpen = true)["Open"],
            Dialog.Id("said").Data(("rask-modal", "any"), ("rask-modal-open", _isOpen ? "true" : "false")).OnClose(() => _isOpen = false)[
                P["Said"], Button.Command(ButtonCommand.Close).CommandFor("said")["Shut"], Button.OnClick(() => _isOpen = false)["Leave"]]
        ];
    }

    [Theory]
    [InlineData("Shut")]
    [InlineData("Leave")]
    public async Task The_pages_own_word_opens_and_closes_it_whoever_closed_it_last(string way)
    {
        var page = Rendered.Render(new Told());
        for (var i = 0; i < 2; i++)
        {
            page.DoesNotShow("Said");
            await page.Click("Open");
            page.Shows("Said");
            await page.Click(way);
        }

        page.DoesNotShow("Said");
    }
}
