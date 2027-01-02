using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A <c>Ui.Combobox</c> over a store, in a real browser over the real socket: the page hears one text once typing has paused, and a pick
///     made during the pause is the row that was pressed.
/// </summary>
/// <remarks>
///     The pause is the kit's own (150 ms, counted by the browser); the page's clock is the test's (<see cref="PageClock" />): it stands still while the
///     browser types and moves only by what the test runs it for. "Nothing was sent" is counted on the socket itself. Every journey is on a load of its
///     own, as each counts the searches the page has heard.
/// </remarks>
public sealed class SelectSearchDebounceTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const int Pause = SelectSearchDebouncePage.PauseMilliseconds;

    private static ILocator Field(IPage page) => page.Locator("#store [role=combobox]");

    private static ILocator Option(IPage page, string name) => page.Locator("[role=option]").Filter(new() { HasText = name });

    // A load with the page's time running and the socket up, then the time stopped and the list open with its field focused.
    private async Task<HookSession> OpenAsync()
    {
        var session = await HookSession.OpenAsync<SelectSearchDebouncePage>(playwright, beforeLoad: async page =>
        {
            await SentFrames.Count(page);
            await PageClock.Install(page);
        }, journey: nameof(SelectSearchDebounceTests));
        var page = session.Page;
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#presses")).ToHaveTextAsync("1");
        await Field(page).ClickAsync();
        await Expect(Field(page)).ToHaveAttributeAsync("aria-expanded", "true");
        await PageClock.StopAsync(page);
        return session;
    }

    [Fact]
    public async Task Typing_a_search_sends_nothing_until_the_pause_and_then_the_final_text_once()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        // What the opening itself sends (its answer, the first ask) is sent by the page's timers: let them run before anything is counted.
        await page.Clock.RunForAsync(Pause);
        var before = await SentFrames.SoFarAsync(page);
        var heard = await page.Locator("#searches").TextContentAsync();

        await Field(page).PressSequentiallyAsync("ber");
        await page.Clock.RunForAsync(Pause - 1);
        var whileTyping = await SentFrames.SoFarAsync(page) - before;
        await page.Clock.RunForAsync(1);
        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard + "[ber]");
        await page.Clock.RunForAsync(Pause * 3);
        var afterPause = await SentFrames.SoFarAsync(page) - before;

        Assert.Equal(0, whileTyping);
        Assert.Equal(1, afterPause);
        await Expect(Option(page, "Beretta")).ToBeVisibleAsync();
        await Expect(Option(page, "Bersa")).ToBeVisibleAsync();
        await Expect(page.Locator("[role=option]")).ToHaveCountAsync(2);
    }

    [Fact]
    public async Task A_row_of_the_stores_answer_pressed_as_the_pointer_arrives_is_the_row_picked()
    {
        await using var session = await OpenAsync();
        var page = session.Page;

        await Field(page).PressSequentiallyAsync("ber");
        await page.Clock.RunForAsync(Pause);
        await Expect(page.Locator("[role=option]")).ToHaveCountAsync(2);
        await Option(page, "Bersa").ClickAsync();

        await Expect(page.Locator("#picked")).ToHaveTextAsync("Bersa");
        await Expect(Field(page)).ToHaveAttributeAsync("aria-expanded", "false");
    }

    [Fact]
    public async Task A_row_pressed_during_the_pause_is_the_row_picked_and_the_text_is_never_searched_for()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        var heard = await page.Locator("#searches").TextContentAsync();

        await Field(page).PressSequentiallyAsync("ber");
        await Option(page, "Walther").ClickAsync();
        await Expect(page.Locator("#picked")).ToHaveTextAsync("Walther");
        await page.Clock.RunForAsync(Pause * 3);
        await page.ClickAsync("#ready");

        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard!);
        await Expect(Field(page)).ToHaveAttributeAsync("aria-expanded", "false");
    }

    [Fact]
    public async Task Enter_during_the_pause_picks_the_row_the_reader_sees_lit_and_the_text_is_never_searched_for()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        var heard = await page.Locator("#searches").TextContentAsync();

        await Field(page).PressSequentiallyAsync("col");
        var lit = (await page.Locator("[role=option][data-active]").TextContentAsync())!.Trim();
        await Field(page).PressAsync("Enter");

        await Expect(page.Locator("#picked")).ToHaveTextAsync(lit);
        await page.Clock.RunForAsync(Pause * 3);
        await page.ClickAsync("#ready");
        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard!);
        await Expect(Field(page)).ToHaveAttributeAsync("aria-expanded", "false");
    }

    [Fact]
    public async Task Escape_during_the_pause_closes_the_list_and_the_text_is_never_searched_for()
    {
        await using var session = await OpenAsync();
        var page = session.Page;
        var heard = await page.Locator("#searches").TextContentAsync();

        await Field(page).PressSequentiallyAsync("ber");
        await page.Keyboard.PressAsync("Escape");
        await Expect(Field(page)).ToHaveAttributeAsync("aria-expanded", "false");
        await page.Clock.RunForAsync(Pause * 3);
        await page.ClickAsync("#ready");

        await Expect(page.Locator("#searches")).ToHaveTextAsync(heard!);
    }

    [Fact]
    public async Task The_field_goes_on_saying_the_answer_when_the_store_answers_a_search_with_other_rows()
    {
        await using var session = await OpenAsync();
        var page = session.Page;

        await Option(page, "Walther").ClickAsync();
        await Expect(Field(page)).ToHaveValueAsync("Walther");
        await Field(page).ClickAsync();
        await Field(page).PressSequentiallyAsync("ber");
        await page.Clock.RunForAsync(Pause);
        await Expect(page.Locator("[role=option]")).ToHaveCountAsync(2);
        await page.Keyboard.PressAsync("Escape");

        await Expect(Field(page)).ToHaveAttributeAsync("aria-expanded", "false");
        await Expect(Field(page)).ToHaveValueAsync("Walther");
        await Expect(page.Locator("#picked")).ToHaveTextAsync("Walther");
    }
}

/// <summary>A combobox over a store that answers what is typed, and remembers what it was asked.</summary>
public sealed partial class SelectSearchDebouncePage : Component
{
    internal const int PauseMilliseconds = 150;

    private static readonly string[] Shelves = ["Glock", "Beretta", "Walther", "Bersa", "Colt"];

    private readonly List<string> _searches = [];
    private string? _picked;
    private int _presses;

    protected override Component? HeadAssets => Markup.Title["select search"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() => Div[
        Main[
            Div.Id("store").Class("max-w-64")[Ui.Combobox.Value(_picked).OnChange(Pick).Items(new Store(_searches))],
            P.Id("searches")[string.Concat(_searches.Select(text => $"[{text}]"))],
            P.Id("picked")[_picked ?? string.Empty]
        ],
        // Pressed after the page's time has run: the round trip that brings back whatever a late pause changed.
        Footer[Button.Id("ready").OnClick(() => _presses++)["ready"], P.Id("presses")[_presses.ToString(System.Globalization.CultureInfo.InvariantCulture)]]
    ];

    private void Pick(string picked) => _picked = picked;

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
