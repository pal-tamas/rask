using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     <c>Ui.SelectSearch.Debounce(…)</c> in a real browser over the real socket: a search that asks a store
///     hears one text once typing has paused, and a pick made during the pause is the row that was pressed.
/// </summary>
/// <remarks>
///     The pause is counted by the page's own timers, so the page's clock is the test's (<see cref="PageClock" />):
///     it stands still while the browser types and moves only by what the test runs it for. "Nothing was sent" is
///     counted on the socket itself.
///     <para>
///         One journey on one host: every step on a load of its own, as each counts the searches the page has heard
///         from none. The clock is set going for the load and stopped again once the list is open, for the nth time
///         in the context, so later than it has reached.
///     </para>
/// </remarks>
public sealed class SelectSearchDebounceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const int Pause = SelectSearchDebouncePage.PauseMilliseconds;

    private static ILocator Field(IPage page, string select) => page.Locator($"#{select} [data-ui-select-search] input");

    private static ILocator Option(IPage page, string select, string name) =>
        page.Locator($"#{select} [data-ui-option]:not([data-hidden])").Filter(new() { HasText = name });

    // The list open and its search field focused, with the page's time stopped (for the `nth` time) from then on.
    private static async Task OpenListAsync(IPage page, string select, int nth)
    {
        await OpenWhileTimeRunsAsync(page, select);
        await PageClock.StopAsync(page, nth);
    }

    private static async Task OpenWhileTimeRunsAsync(IPage page, string select)
    {
        await page.ClickAsync($"#{select} [data-ui-select-button]");
        await Expect(page.Locator($"#{select} [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "true");
        await Expect(Field(page, select)).ToBeFocusedAsync();
    }

    [Fact]
    public async Task A_searched_select_hears_one_text_at_the_pause_and_a_pick_during_it_is_the_row_pressed()
    {
        await using var session = await HookSession.OpenAsync<SelectSearchDebouncePage>(playwright, beforeLoad: async page =>
        {
            await SentFrames.Count(page);
            await PageClock.Install(page);
        }, journey: nameof(SelectSearchDebounceTests));
        var page = session.Page;
        var loads = 0;

        // A load of the page with its time running, and a press the page answers: the socket is up before the page's
        // time is stopped (SearchDebounceTests says why). The session's own load is the first step's. Hands back how
        // many times the page's time will have been stopped in this context once the step stops it.
        async Task<int> LoadAsync()
        {
            if (loads > 0)
            {
                await page.Clock.ResumeAsync();
                await page.GotoAsync(session.BaseUrl + "/");
            }

            await page.ClickAsync("#ready");
            await Expect(page.Locator("#presses")).ToHaveTextAsync("1");
            return ++loads;
        }

        await session.StepAsync("typing a search the page answers sends nothing until the pause and then the final text once", async () =>
        {
            await OpenListAsync(page, "store", await LoadAsync());
            var before = await SentFrames.SoFarAsync(page);

            await Field(page, "store").PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause - 1);
            var whileTyping = await SentFrames.SoFarAsync(page) - before;
            await page.Clock.RunForAsync(1);
            await Expect(page.Locator("#searches")).ToHaveTextAsync("[ber]");
            await page.Clock.RunForAsync(Pause * 3);
            var afterPause = await SentFrames.SoFarAsync(page) - before;

            Assert.Equal(0, whileTyping);
            Assert.Equal(1, afterPause);
            await Expect(page.Locator("#store [data-ui-option]")).ToHaveTextAsync(["Beretta", "Bersa"]);
        });

        // The pointer coming over the row is a render of its own, and the press that follows it at once was read
        // from the page before that render: the row is found again among the few the store answered with.
        await session.StepAsync("a row of the store's answer pressed as the pointer arrives is the row picked", async () =>
        {
            await OpenListAsync(page, "store", await LoadAsync());
            await Field(page, "store").PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause);
            await Expect(page.Locator("#store [data-ui-option]")).ToHaveTextAsync(["Beretta", "Bersa"]);

            await Option(page, "store", "Bersa").ClickAsync();

            await Expect(page.Locator("#picked")).ToHaveTextAsync("Bersa");
            await Expect(page.Locator("#store [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "false");
            // The list shut and its field emptied: the page's search follows the field, as Flux's does.
            await Expect(page.Locator("#searches")).ToHaveTextAsync("[ber][]");
        });

        await session.StepAsync("a row pressed during the pause is the row picked and the text is never searched for", async () =>
        {
            await OpenListAsync(page, "store", await LoadAsync());
            await Field(page, "store").PressSequentiallyAsync("ber");

            await Option(page, "store", "Walther").ClickAsync();
            await Expect(page.Locator("#picked")).ToHaveTextAsync("Walther");
            await page.Clock.RunForAsync(Pause * 3);
            await page.ClickAsync("#ready");

            // The list never changed under the press, and the pause that ended after it found the list shut.
            await Expect(page.Locator("#searches")).ToHaveTextAsync(string.Empty);
            await Expect(page.Locator("#store [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(Field(page, "store")).ToHaveValueAsync(string.Empty);
            await Expect(page.Locator("#store [data-ui-option]")).ToHaveCountAsync(5);
        });

        await session.StepAsync("Enter during the pause picks the row the reader sees lit and the text is never searched for", async () =>
        {
            await OpenListAsync(page, "store", await LoadAsync());
            await Field(page, "store").PressSequentiallyAsync("col");

            await Field(page, "store").PressAsync("Enter");
            await Expect(page.Locator("#picked")).ToHaveTextAsync("Glock");
            await page.Clock.RunForAsync(Pause * 3);
            await page.ClickAsync("#ready");

            await Expect(page.Locator("#searches")).ToHaveTextAsync(string.Empty);
            await Expect(page.Locator("#store [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(Field(page, "store")).ToHaveValueAsync(string.Empty);
        });

        await session.StepAsync("Escape during the pause empties the field and the text is never searched for", async () =>
        {
            await OpenListAsync(page, "store", await LoadAsync());
            await Field(page, "store").PressSequentiallyAsync("ber");

            await page.Keyboard.PressAsync("Escape");
            await Expect(page.Locator("#store [data-ui-select-button]")).ToHaveAttributeAsync("aria-expanded", "false");
            await page.Clock.RunForAsync(Pause * 3);
            await page.ClickAsync("#ready");

            await Expect(Field(page, "store")).ToHaveValueAsync(string.Empty);
            await Expect(page.Locator("#searches")).ToHaveTextAsync(string.Empty);
        });

        await session.StepAsync("the clear button empties the field and tells the page at once when it had heard a search", async () =>
        {
            await OpenListAsync(page, "store", await LoadAsync());
            await Field(page, "store").PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause);
            await Expect(page.Locator("#searches")).ToHaveTextAsync("[ber]");
            await Field(page, "store").PressSequentiallyAsync("s");

            await page.Locator("#store [data-ui-select-search] button").ClickAsync();
            await Expect(page.Locator("#searches")).ToHaveTextAsync("[ber][]");
            await page.Clock.RunForAsync(Pause * 3);
            // The list is still open, and locks the page behind it: a key in it is the round trip that follows.
            await Field(page, "store").PressAsync("ArrowDown");
            await Expect(page.Locator("#store [data-ui-option][data-active]")).ToHaveTextAsync("Beretta");

            await Expect(page.Locator("#searches")).ToHaveTextAsync("[ber][]");
            await Expect(Field(page, "store")).ToHaveValueAsync(string.Empty);
            await Expect(page.Locator("#store [data-ui-option]")).ToHaveCountAsync(5);
        });

        await session.StepAsync("the arrows walk the list as drawn during the pause and the search still arrives at its end", async () =>
        {
            await OpenListAsync(page, "store", await LoadAsync());
            await Field(page, "store").PressSequentiallyAsync("ber");

            await Field(page, "store").PressAsync("ArrowDown");
            await Expect(page.Locator("#store [data-ui-option][data-active]")).ToHaveTextAsync("Beretta");
            var searchesAtTheArrow = await page.Locator("#searches").TextContentAsync();
            await page.Clock.RunForAsync(Pause);

            Assert.Equal(string.Empty, searchesAtTheArrow);
            await Expect(page.Locator("#searches")).ToHaveTextAsync("[ber]");
            await Expect(page.Locator("#store [data-ui-option]")).ToHaveTextAsync(["Beretta", "Bersa"]);
        });

        await session.StepAsync("the button goes on saying the answer when the store answers a search with other rows", async () =>
        {
            var nth = await LoadAsync();
            var button = page.Locator("#store [data-ui-select-button]");
            await OpenWhileTimeRunsAsync(page, "store");
            await Option(page, "store", "Walther").ClickAsync();
            await Expect(button).ToHaveTextAsync("Walther");
            await OpenListAsync(page, "store", nth);

            await Field(page, "store").PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause);
            await Expect(page.Locator("#store [data-ui-option]")).ToHaveTextAsync(["Beretta", "Bersa"]);
            await page.Keyboard.PressAsync("Escape");

            await Expect(button).ToHaveAttributeAsync("aria-expanded", "false");
            await Expect(button).ToHaveTextAsync("Walther");
            await Expect(page.Locator("#picked")).ToHaveTextAsync("Walther");
        });

        await session.StepAsync("a list the select filters hides rows as the reader types and tells the page at the pause", async () =>
        {
            await OpenListAsync(page, "kit", await LoadAsync());

            await Field(page, "kit").PressSequentiallyAsync("ber");
            await page.Clock.RunForAsync(Pause / 4);
            await Expect(page.Locator("#kit [data-ui-option]:not([data-hidden])")).ToHaveTextAsync(["Beretta", "Bersa"]);
            var heardWhileTyping = await page.Locator("#heard").TextContentAsync();
            await page.Clock.RunForAsync(Pause);

            Assert.Equal(string.Empty, heardWhileTyping);
            await Expect(page.Locator("#heard")).ToHaveTextAsync("[ber]");
        });
    }
}

/// <summary>Two searchable listboxes whose search waits for a pause: one the page answers from a store, one the select filters itself.</summary>
public sealed partial class SelectSearchDebouncePage : Component
{
    internal const int PauseMilliseconds = 400;

    private static readonly string[] Shelves = ["Glock", "Beretta", "Walther", "Bersa", "Colt"];

    private readonly List<string> _searches = [];
    private readonly List<string> _heard = [];
    private string[] _found = Shelves;
    private string? _picked;
    private string? _narrowed;
    private int _presses;

    protected override Component? HeadAssets => Markup.Title["select search"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Main[
            Div.Id("store")[
                Ui.Select.Value(_picked).OnChange(value => _picked = value).Listbox.Searchable().Filter(false).Placeholder("Choose…")[
                    Ui.SelectSearch.OnInput(Search).Debounce(PauseMilliseconds.Milliseconds),
                    _found.Select(shelf => Ui.SelectOption.Key(shelf).Value(shelf)[shelf])
                ]
            ],
            Div.Id("kit")[
                Ui.Select.Value(_narrowed).OnChange(value => _narrowed = value).Listbox.Searchable().Placeholder("Choose…")[
                    Ui.SelectSearch.OnInput(_heard.Add).Debounce(PauseMilliseconds.Milliseconds),
                    Shelves.Select(shelf => Ui.SelectOption.Key(shelf).Value(shelf)[shelf])
                ]
            ],
            P.Id("searches")[string.Concat(_searches.Select(text => $"[{text}]"))],
            P.Id("heard")[string.Concat(_heard.Select(text => $"[{text}]"))],
            P.Id("picked")[_picked ?? string.Empty]
        ],
        // Pressed after the page's time has run: the round trip that brings back whatever a late pause changed.
        Footer[Button.Id("ready").OnClick(() => _presses++)["ready"], P.Id("presses")[_presses.ToString(System.Globalization.CultureInfo.InvariantCulture)]]
    ];

    // The store's answer: the rows drawn stay the ones before it until it is here.
    private void Search(string text)
    {
        _searches.Add(text);
        _found = [.. Shelves.Where(shelf => shelf.Contains(text, StringComparison.OrdinalIgnoreCase))];
    }
}
