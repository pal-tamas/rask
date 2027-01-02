using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A <c>Ui.Combobox</c> that asks a store, in a real browser over the real socket: the first key in a closed one opens its list, and one with
///     chips takes what is typed once at the kit's pause, adds the lit row on Enter during it, and takes a chip off only from an empty input.
/// </summary>
/// <remarks>
///     The page's clock is the test's (<see cref="PageClock" />): it stands still while the browser types and moves only by what the test runs it for.
///     Every journey is on a load of its own, as each counts the searches the page has heard. <see cref="SelectSearchDebounceTests" /> holds the rest.
/// </remarks>
public sealed class SearchDebounceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const int Pause = SearchDebouncePage.PauseMilliseconds;

    private static ILocator Input(IPage page, string control) => page.Locator($"#{control} input[role=combobox]");

    private static ILocator Chips(IPage page) => page.Locator("#pills [data-slot=combobox-chip]");

    private async Task<HookSession> OpenAsync()
    {
        var session = await HookSession.OpenAsync<SearchDebouncePage>(playwright, beforeLoad: async page =>
        {
            await SentFrames.Count(page);
            await PageClock.Install(page);
        }, journey: nameof(SearchDebounceTests));
        await session.Page.ClickAsync("#ready");
        await Expect(session.Page.Locator("#presses")).ToHaveTextAsync("1");
        return session;
    }

    private static async Task<string?> OpenChipsAsync(IPage page)
    {
        await Input(page, "pills").ClickAsync();
        await Expect(Input(page, "pills")).ToHaveAttributeAsync("aria-expanded", "true");
        await PageClock.StopAsync(page);
        // What the opening itself sends is sent by the page's timers: let them run before anything is counted.
        await page.Clock.RunForAsync(Pause);
        return await page.Locator("#searches").TextContentAsync();
    }

    [Fact]
    public async Task The_first_key_in_a_closed_combobox_opens_its_list_and_the_store_is_asked_once_at_the_pause()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await Input(page, "combo").FocusAsync();
        await PageClock.StopAsync(page);
        await page.Clock.RunForAsync(Pause);
        var heard = await page.Locator("#searches").TextContentAsync();
        Assert.DoesNotContain("[b", heard, StringComparison.Ordinal);

        await page.Keyboard.PressAsync("b");
        await Expect(Input(page, "combo")).ToHaveAttributeAsync("aria-expanded", "true");
        await page.Clock.RunForAsync(Pause - 1);
        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard!);
        await page.Clock.RunForAsync(1);
        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard + "[b]");
    }

    [Fact]
    public async Task Typing_into_a_chips_input_sends_nothing_until_the_pause_and_then_the_final_text_once()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        var heard = await OpenChipsAsync(page);
        var before = await SentFrames.SoFarAsync(page);

        await Input(page, "pills").PressSequentiallyAsync("ber");
        await page.Clock.RunForAsync(Pause - 1);
        var whileTyping = await SentFrames.SoFarAsync(page) - before;
        await page.Clock.RunForAsync(1);
        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard + "[ber]");
        await page.Clock.RunForAsync(Pause * 3);
        var afterPause = await SentFrames.SoFarAsync(page) - before;

        Assert.Equal(0, whileTyping);
        Assert.Equal(1, afterPause);
    }

    [Fact]
    public async Task Enter_during_a_chips_inputs_pause_adds_the_lit_row_and_the_text_is_never_searched_for()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        var heard = await OpenChipsAsync(page);

        await Input(page, "pills").PressSequentiallyAsync("col");
        var lit = (await page.Locator("#pills-list [role=option][data-active]").TextContentAsync())!.Trim();
        await Input(page, "pills").PressAsync("Enter");

        await Expect(Chips(page)).ToHaveTextAsync([lit]);
        await page.Clock.RunForAsync(Pause * 3);
        // The list stays open for more picks and locks the page behind it: Escape lets the round trip be asked for.
        await page.Keyboard.PressAsync("Escape");
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard!);
    }

    [Fact]
    public async Task Backspace_takes_a_letter_off_what_is_typed_and_a_chip_off_only_from_an_empty_input()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        await OpenChipsAsync(page);
        await page.Locator("#pills-list [role=option]").Filter(new() { HasText = "Glock" }).ClickAsync();
        await Expect(Chips(page)).ToHaveTextAsync(["Glock"]);
        await Input(page, "pills").FocusAsync();

        await Input(page, "pills").PressSequentiallyAsync("be");
        await Input(page, "pills").PressAsync("Backspace");
        await Expect(Input(page, "pills")).ToHaveValueAsync("b");
        await Expect(Chips(page)).ToHaveTextAsync(["Glock"]);
        await Input(page, "pills").PressAsync("Backspace");
        await Expect(Input(page, "pills")).ToHaveValueAsync(string.Empty);
        await Expect(Chips(page)).ToHaveTextAsync(["Glock"]);
        await Input(page, "pills").PressAsync("Backspace");

        await Expect(Chips(page)).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task Escape_during_a_chips_inputs_pause_empties_it_and_the_text_is_never_searched_for()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        var heard = await OpenChipsAsync(page);

        await Input(page, "pills").PressSequentiallyAsync("ber");
        await page.Keyboard.PressAsync("Escape");
        await page.Clock.RunForAsync(Pause * 3);
        await page.ClickAsync("#ready");

        await Expect(Input(page, "pills")).ToHaveValueAsync(string.Empty);
        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard!);
    }
}

/// <summary>A combobox and one with chips, each over a store that answers what is typed and remembers what it was asked.</summary>
public sealed partial class SearchDebouncePage : Component
{
    internal const int PauseMilliseconds = 150;

    private static readonly string[] Shelves = ["Glock", "Beretta", "Walther", "Bersa", "Colt"];

    private readonly List<string> _searches = [];
    private string? _picked;
    private List<string> _chips = [];
    private int _presses;

    protected override Component? HeadAssets => Markup.Title["search debounce"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Main.Class("grid max-w-64 gap-6")[
            Div.Id("combo")[Ui.Combobox.Value(_picked).OnChange(Pick).Items(new Store(_searches))],
            Div.Id("pills")[
                Ui.Combobox.Value(_chips).OnChange(Chip).Items(new Store(_searches))[
                    Ui.ComboboxChips[Ui.ComboboxValue[_chips.Select(item => Ui.ComboboxChip.Key(item)[item])], Ui.ComboboxChipsInput.Placeholder("Add")],
                    Ui.ComboboxContent[Ui.ComboboxEmpty["No items found."], Ui.ComboboxList.Id("pills-list")]
                ]
            ],
            P.Id("searches")[string.Concat(_searches.Select(text => $"[{text}]"))],
            P.Id("picked")[_picked ?? string.Empty]
        ],
        Footer[Button.Id("ready").OnClick(() => _presses++)["ready"], P.Id("presses")[_presses.ToString(System.Globalization.CultureInfo.InvariantCulture)]]
    ];

    private void Pick(string picked) => _picked = picked;

    private void Chip(List<string> chips) => _chips = chips;

    private sealed class Store(List<string> searches) : IChoiceSource<string>
    {
        public Task<ChoiceRowPage<string>> Page(string typed, int skip, int take, IReadOnlyCollection<string>? picked = null, CancellationToken cancellationToken = default)
        {
            searches.Add(typed);
            ChoiceRow<string>[] found = [.. Shelves.Where(shelf => shelf.Contains(typed, StringComparison.OrdinalIgnoreCase)).Select(shelf => new ChoiceRow<string>(shelf, shelf))];
            return Task.FromResult(new ChoiceRowPage<string>([.. found.Skip(skip).Take(take)], found.Length, [.. (picked ?? []).Select(shelf => new ChoiceRow<string>(shelf, shelf))]));
        }

        public Task<ChoiceRow<string>?> Find(string id, CancellationToken cancellationToken = default) =>
            Task.FromResult<ChoiceRow<string>?>(Shelves.Contains(id, StringComparer.Ordinal) ? new ChoiceRow<string>(id, id) : null);
    }
}
