using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     The <c>Debounce</c> step of the fields that ask a store beside <c>Ui.SelectSearch</c> — the combobox's
///     <c>Ui.SelectInput</c>, <c>Ui.PillboxSearch</c>, <c>Ui.PillboxInput</c>, <c>Ui.Autocomplete</c> — in a real
///     browser over the real socket: one search for a word, and a pick made during the pause is the row pressed.
/// </summary>
/// <remarks>
///     The pause is counted by the page's own timers, so the page's clock is the test's (<see cref="PageClock" />).
///     <para>
///         One journey on one host: every step on a load of its own, as each counts the searches the page has heard
///         from none. The clock is set going for the load and stopped again once the step has the page where it wants
///         it, for the nth time in the context, so later than it has reached.
///     </para>
/// </remarks>
public sealed class SearchDebounceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const int Pause = SearchDebouncePage.PauseMilliseconds;

    // Long enough for a frame and a timer of none, and nowhere near the pause.
    private const int Settle = 20;

    private static ILocator Row(IPage page, string control, string name) =>
        page.Locator($"#{control} [role=option]:not([data-hidden])").Filter(new() { HasText = name });

    // The control's list open and its field focused, with the page's time stopped (for the `nth` time) from then on.
    private static async Task<ILocator> OpenListAsync(IPage page, string control, string press, string field, int nth)
    {
        await page.ClickAsync($"#{control} {press}");
        await Expect(page.Locator($"#{control} [popover]")).ToBeVisibleAsync();
        await Expect(page.Locator($"#{control} {field}")).ToBeFocusedAsync();
        await PageClock.StopAsync(page, nth);
        // What the open list still owed the page — its place, the lock behind it — is a frame or a timer of none.
        await page.Clock.RunForAsync(Settle);

        return page.Locator($"#{control} {field}");
    }

    private static Task<ILocator> OpenComboboxAsync(IPage page, int nth) => OpenListAsync(page, "combo", "input[role=combobox]", "input[role=combobox]", nth);

    private static Task<ILocator> OpenSearchedPillsAsync(IPage page, int nth) => OpenListAsync(page, "pills", "[data-ui-pillbox-trigger]", "[data-ui-pillbox-search] input", nth);

    private static Task<ILocator> OpenTypedPillsAsync(IPage page, int nth) => OpenListAsync(page, "typed", "[data-ui-pillbox-trigger]", "[data-ui-pillbox-input]", nth);

    // What the page was asked, once the round trip a late pause could have made is back.
    private static async Task<ILocator> SearchesAfterAsync(IPage page, string control)
    {
        await page.Clock.RunForAsync(Pause * 3);
        await RoundTripAsync(page);

        return page.Locator($"#{control}-searches");
    }

    // A round trip that brings back whatever went before it. Dispatched, not pressed: a list that stays open
    // keeps the pointer from the page behind it.
    private static async Task RoundTripAsync(IPage page)
    {
        var presses = await page.Locator("#presses").TextContentAsync();
        await page.Locator("#ready").DispatchEventAsync("click");
        await Expect(page.Locator("#presses")).Not.ToHaveTextAsync(presses!);
    }

    [Fact]
    public async Task Fields_that_ask_a_store_search_once_at_the_pause_and_a_pick_during_it_is_the_row_pressed()
    {
        await using var session = await HookSession.OpenAsync<SearchDebouncePage>(playwright, beforeLoad: async page =>
        {
            await SentFrames.Count(page);
            await PageClock.Install(page);
        }, journey: nameof(SearchDebounceTests));
        var page = session.Page;
        var loads = 0;

        // A load of the page with its time running, and a press the page answers: the socket is up before the page's
        // time is stopped. The button's text is the server's first response and says nothing of that; a socket still
        // opening when the clock stops has its open deadline run out by the journey's own RunFor, and what it then
        // sends goes over HTTP, uncounted. The session's own load is the first step's. Hands back how many times the
        // page's time will have been stopped in this context once the step stops it.
        async Task<int> LoadAsync()
        {
            if (loads > 0)
            {
                await page.Clock.ResumeAsync();
                await page.GotoAsync(session.BaseUrl + "/");
            }

            await RoundTripAsync(page);
            return ++loads;
        }

        // ----- Ui.SelectInput ---------------------------------------------------------------------------------

        await session.StepAsync("typing into an open combobox sends nothing until the pause and then the final text once", async () =>
        {
            var field = await OpenComboboxAsync(page, await LoadAsync());
            var before = await SentFrames.SoFarAsync(page);

            await field.PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause - 1);
            var whileTyping = await SentFrames.SoFarAsync(page) - before;
            await page.Clock.RunForAsync(1);
            await Expect(page.Locator("#combo-searches")).ToHaveTextAsync("[ber]");
            await page.Clock.RunForAsync(Pause * 3);
            var afterPause = await SentFrames.SoFarAsync(page) - before;

            Assert.Equal(0, whileTyping);
            Assert.Equal(1, afterPause);
            await Expect(page.Locator("#combo [role=option]")).ToHaveTextAsync(["Beretta", "Bersa"]);
        });

        await session.StepAsync("the first key in a closed combobox opens its list and the store is asked once at the pause", async () =>
        {
            var nth = await LoadAsync();
            await page.Locator("#combo input[role=combobox]").FocusAsync();
            await PageClock.StopAsync(page, nth);

            await page.Keyboard.TypeAsync("ber");
            // The keys are heard a frame after they are typed, and open the list. The pause has not begun to end.
            await page.Clock.RunForAsync(Settle);
            await Expect(page.Locator("#combo [popover]")).ToBeVisibleAsync();
            var askedBeforeThePause = await page.Locator("#combo-searches").TextContentAsync();
            await page.Clock.RunForAsync(Pause);
            await Expect(page.Locator("#combo-searches")).ToHaveTextAsync("[ber]");
            Assert.Equal(string.Empty, askedBeforeThePause);

            await Expect(page.Locator("#combo [role=option]")).ToHaveTextAsync(["Beretta", "Bersa"]);
            await Expect(page.Locator("#combo input[role=combobox]")).ToHaveValueAsync("ber");
        });

        await session.StepAsync("a row pressed during a combobox's pause is the row picked and the text is never searched for", async () =>
        {
            var field = await OpenComboboxAsync(page, await LoadAsync());
            await field.PressSequentiallyAsync("ber");
            await Row(page, "combo", "Walther").ClickAsync();
            await Expect(page.Locator("#combo-picked")).ToHaveTextAsync("Walther");
            var searches = await SearchesAfterAsync(page, "combo");

            // The input says its answer, and the page's search follows the input, as Flux's does.
            await Expect(searches).ToHaveTextAsync("[Walther]");
            await Expect(field).ToHaveValueAsync("Walther");
            await Expect(page.Locator("#combo [popover]")).ToBeHiddenAsync();
        });

        await session.StepAsync("Escape during a combobox's pause puts its answer back and the text is never searched for", async () =>
        {
            var field = await OpenComboboxAsync(page, await LoadAsync());
            await field.PressSequentiallyAsync("ber");

            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#combo [popover]")).ToBeHiddenAsync();
            var searches = await SearchesAfterAsync(page, "combo");

            await Expect(searches).ToHaveTextAsync(string.Empty);
            await Expect(field).ToHaveValueAsync(string.Empty);
        });

        await session.StepAsync("the create row is handed what the field holds when it is pressed, not what the page last heard", async () =>
        {
            var field = await OpenComboboxAsync(page, await LoadAsync());
            await field.PressSequentiallyAsync("lug");
            await page.Clock.RunForAsync(Pause);
            await Expect(page.Locator("#combo-searches")).ToHaveTextAsync("[lug]");
            await field.PressSequentiallyAsync("er");

            await page.Locator("#combo [data-ui-option-create]").ClickAsync();
            await page.Clock.RunForAsync(Settle);

            await Expect(page.Locator("#combo-picked")).ToHaveTextAsync("luger");
        });

        // ----- Ui.PillboxSearch ---------------------------------------------------------------------------------

        await session.StepAsync("typing into a pillbox's search sends nothing until the pause and then the final text once", async () =>
        {
            var field = await OpenSearchedPillsAsync(page, await LoadAsync());
            var before = await SentFrames.SoFarAsync(page);

            await field.PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause - 1);
            var whileTyping = await SentFrames.SoFarAsync(page) - before;
            await page.Clock.RunForAsync(1);
            await Expect(page.Locator("#pills-searches")).ToHaveTextAsync("[ber]");
            await page.Clock.RunForAsync(Pause * 3);
            var afterPause = await SentFrames.SoFarAsync(page) - before;

            Assert.Equal(0, whileTyping);
            Assert.Equal(1, afterPause);
            await Expect(page.Locator("#pills [role=option]")).ToHaveTextAsync(["Beretta", "Bersa"]);
        });

        await session.StepAsync("a row pressed during a pillbox search's pause is the pill added and the text is never searched for", async () =>
        {
            var field = await OpenSearchedPillsAsync(page, await LoadAsync());
            await field.PressSequentiallyAsync("ber");

            await Row(page, "pills", "Walther").ClickAsync();
            await Expect(page.Locator("#pills-picked")).ToHaveTextAsync("Walther");
            var searches = await SearchesAfterAsync(page, "pills");

            await Expect(searches).ToHaveTextAsync(string.Empty);
            await Expect(field).ToHaveValueAsync(string.Empty);
            await Expect(page.Locator("#pills [role=option]")).ToHaveCountAsync(5);
        });

        await session.StepAsync("Escape and the clear button empty a pillbox's search and only a heard search is taken back", async () =>
        {
            var field = await OpenSearchedPillsAsync(page, await LoadAsync());
            await field.PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause);
            await Expect(page.Locator("#pills-searches")).ToHaveTextAsync("[ber]");
            await field.PressSequentiallyAsync("s");

            await page.Locator("#pills [data-ui-pillbox-search] button").ClickAsync();
            await Expect(page.Locator("#pills-searches")).ToHaveTextAsync("[ber][]");
            await field.PressSequentiallyAsync("col");
            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#pills [popover]")).ToBeHiddenAsync();
            var searches = await SearchesAfterAsync(page, "pills");

            await Expect(searches).ToHaveTextAsync("[ber][]");
            await Expect(field).ToHaveValueAsync(string.Empty);
        });

        // ----- Ui.PillboxInput ----------------------------------------------------------------------------------

        await session.StepAsync("typing into a pillbox's input sends nothing until the pause and then the final text once", async () =>
        {
            var field = await OpenTypedPillsAsync(page, await LoadAsync());
            var before = await SentFrames.SoFarAsync(page);

            await field.PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause - 1);
            var whileTyping = await SentFrames.SoFarAsync(page) - before;
            await page.Clock.RunForAsync(1);
            await Expect(page.Locator("#typed-searches")).ToHaveTextAsync("[ber]");
            await page.Clock.RunForAsync(Pause * 3);
            var afterPause = await SentFrames.SoFarAsync(page) - before;

            Assert.Equal(0, whileTyping);
            Assert.Equal(1, afterPause);
            await Expect(page.Locator("#typed [role=option]")).ToHaveTextAsync(["Beretta", "Bersa"]);
        });

        await session.StepAsync("Enter during a pillbox input's pause adds the lit row and the text is never searched for", async () =>
        {
            var field = await OpenTypedPillsAsync(page, await LoadAsync());
            await field.PressSequentiallyAsync("ber");

            await field.PressAsync("Enter");
            await Expect(page.Locator("#typed-picked")).ToHaveTextAsync("Glock");
            var searches = await SearchesAfterAsync(page, "typed");

            await Expect(searches).ToHaveTextAsync(string.Empty);
            await Expect(field).ToHaveValueAsync(string.Empty);
        });

        await session.StepAsync("Backspace takes a letter off what is typed and a pill off only from an empty input", async () =>
        {
            var field = await OpenTypedPillsAsync(page, await LoadAsync());
            await field.PressAsync("Enter");
            await Expect(page.Locator("#typed-picked")).ToHaveTextAsync("Glock");
            await field.PressSequentiallyAsync("be");

            await field.PressAsync("Backspace");
            await field.PressAsync("Backspace");
            await RoundTripAsync(page);
            var afterTheLetters = await page.Locator("#typed-picked").TextContentAsync();
            await field.FocusAsync();
            await field.PressAsync("Backspace");

            Assert.Equal("Glock", afterTheLetters);
            await Expect(page.Locator("#typed-picked")).ToHaveTextAsync(string.Empty);
        });

        await session.StepAsync("Escape during a pillbox input's pause empties it and the text is never searched for", async () =>
        {
            var field = await OpenTypedPillsAsync(page, await LoadAsync());
            await field.PressSequentiallyAsync("ber");

            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#typed [popover]")).ToBeHiddenAsync();
            var searches = await SearchesAfterAsync(page, "typed");

            await Expect(searches).ToHaveTextAsync(string.Empty);
            await Expect(field).ToHaveValueAsync(string.Empty);
        });

        // ----- Ui.Autocomplete ----------------------------------------------------------------------------------

        await session.StepAsync("an autocomplete filters as the reader types and hands the page the text once at the pause", async () =>
        {
            var nth = await LoadAsync();
            var field = page.Locator("#auto input[role=combobox]");
            await field.FocusAsync();
            await PageClock.StopAsync(page, nth);

            await field.PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause / 4);
            await Expect(page.Locator("#auto [role=option]:not([data-hidden])")).ToHaveTextAsync(["Beretta", "Bersa"]);
            var heardWhileTyping = await page.Locator("#auto-searches").TextContentAsync();
            await page.Clock.RunForAsync(Pause);

            Assert.Equal(string.Empty, heardWhileTyping);
            await Expect(page.Locator("#auto-searches")).ToHaveTextAsync("[ber]");
        });

        await session.StepAsync("an item pressed during an autocomplete's pause is the text and what was typed is never handed over", async () =>
        {
            var nth = await LoadAsync();
            var field = page.Locator("#auto input[role=combobox]");
            await field.FocusAsync();
            await PageClock.StopAsync(page, nth);
            await field.PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause / 4);

            await Row(page, "auto", "Bersa").ClickAsync();
            await Expect(page.Locator("#auto-text")).ToHaveTextAsync("Bersa");
            var searches = await SearchesAfterAsync(page, "auto");

            await Expect(searches).ToHaveTextAsync("[Bersa]");
            await Expect(field).ToHaveValueAsync("Bersa");
        });

        await session.StepAsync("Escape and the clear button empty an autocomplete and the page holds nothing typed before them", async () =>
        {
            var nth = await LoadAsync();
            var field = page.Locator("#auto input[role=combobox]");
            await field.FocusAsync();
            await PageClock.StopAsync(page, nth);
            await field.PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause / 4);

            await page.Keyboard.PressAsync("Escape");
            await page.Clock.RunForAsync(Pause * 3);
            await field.PressSequentiallyAsync("col");
            await page.Clock.RunForAsync(Pause * 2);
            await Expect(page.Locator("#auto-searches")).ToHaveTextAsync("[col]");
            // Dispatched, not pressed: the open list keeps the pointer from everything behind it.
            await page.Locator("#auto [data-ui-clear-button]").DispatchEventAsync("click");
            var searches = await SearchesAfterAsync(page, "auto");

            await Expect(searches).ToHaveTextAsync("[col][]");
            await Expect(field).ToHaveValueAsync(string.Empty);
        });
    }
}

/// <summary>The four fields whose search waits for a pause, each over a store the page answers from.</summary>
public sealed partial class SearchDebouncePage : Component
{
    internal const int PauseMilliseconds = 400;

    private static readonly string[] Shelves = ["Glock", "Beretta", "Walther", "Bersa", "Colt"];

    private readonly List<string> _comboSearches = [];
    private readonly List<string> _pillSearches = [];
    private readonly List<string> _typedSearches = [];
    private readonly List<string> _autoSearches = [];
    private readonly List<string> _store = [.. Shelves];
    private List<string> _combo = [.. Shelves];
    private string[] _pills = Shelves;
    private string[] _typed = Shelves;
    private string[] _auto = Shelves;
    private string? _picked;
    private ICollection<string> _pillsPicked = [];
    private ICollection<string> _typedPicked = [];
    private string _text = string.Empty;
    private int _presses;

    // The kit's sheet: a list is pressed where it is drawn, and without it a row is as tall as its icon's box.
    protected override Component? HeadAssets => [Markup.Title["search debounce"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Main[
            Div.Id("combo")[
                Ui.Select.Value(_picked).OnChange(value => _picked = value).Combobox.Filter(false).Placeholder("Choose…")[
                    Ui.SelectInput.OnInput(text => _combo = Asked(_comboSearches, text, _store)).Debounce(PauseMilliseconds.Milliseconds),
                    _combo.Select(shelf => Ui.SelectOption.Key(shelf).Value(shelf)[shelf]),
                    Ui.SelectOptionCreate.MinLength(2).OnClick(Create)["Create new"]
                ]
            ],
            Div.Id("pills")[
                Ui.Pillbox.Values(_pillsPicked).OnChange(values => _pillsPicked = values).Filter(false).Placeholder("Choose…")[
                    Ui.PillboxSearch.OnInput(text => _pills = [.. Asked(_pillSearches, text, Shelves)]).Debounce(PauseMilliseconds.Milliseconds),
                    _pills.Select(shelf => Ui.PillboxOption.Key(shelf).Value(shelf)[shelf])
                ]
            ],
            Div.Id("typed")[
                Ui.Pillbox.Values(_typedPicked).OnChange(values => _typedPicked = values).Combobox.Filter(false)[
                    Ui.PillboxInput.OnInput(text => _typed = [.. Asked(_typedSearches, text, Shelves)]).Debounce(PauseMilliseconds.Milliseconds).Placeholder("Choose…"),
                    _typed.Select(shelf => Ui.PillboxOption.Key(shelf).Value(shelf)[shelf])
                ]
            ],
            Div.Id("auto")[
                Ui.Autocomplete.Value(_text).OnChange(Suggest).Debounce(PauseMilliseconds.Milliseconds).Clearable()[
                    _auto.Select(shelf => Ui.AutocompleteItem.Key(shelf)[shelf])
                ]
            ],
            Said("combo-searches", _comboSearches),
            Said("pills-searches", _pillSearches),
            Said("typed-searches", _typedSearches),
            Said("auto-searches", _autoSearches),
            P.Id("combo-picked")[_picked ?? string.Empty],
            P.Id("pills-picked")[string.Join(",", _pillsPicked)],
            P.Id("typed-picked")[string.Join(",", _typedPicked)],
            P.Id("auto-text")[_text]
        ],
        // Pressed after the page's time has run: the round trip that brings back whatever a late pause changed.
        Footer[Button.Id("ready").OnClick(() => _presses++)["ready"], P.Id("presses")[_presses.ToString(System.Globalization.CultureInfo.InvariantCulture)]]
    ];

    private static Component Said(string id, List<string> searches) =>
        P.Id(id)[string.Concat(searches.Select(text => $"[{text}]"))];

    // The store's answer: the rows drawn stay the ones before it until it is here.
    private static List<string> Asked(List<string> searches, string text, IEnumerable<string> store)
    {
        searches.Add(text);

        return [.. store.Where(shelf => shelf.Contains(text, StringComparison.OrdinalIgnoreCase))];
    }

    private void Create(string name)
    {
        _store.Add(name);
        _combo = [.. _store];
        _picked = name;
    }

    private void Suggest(string text)
    {
        _text = text;
        _autoSearches.Add(text);
        _auto = [.. Shelves.Where(shelf => shelf.Contains(text, StringComparison.OrdinalIgnoreCase))];
    }
}
