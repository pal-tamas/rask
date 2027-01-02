using System.Collections.Concurrent;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Values;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A form pressed before the page's runtime is there: kept, and sent once it comes; never written into the address, whether it comes or not. In
///     WebAssembly: <c>EarlyFormJourneyTests</c>.
/// </summary>
public sealed class EarlyFormTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private readonly ConcurrentQueue<string> _asked = new();

    [Fact]
    public async Task A_form_pressed_while_the_script_is_three_seconds_away_is_sent_once_when_it_is_there()
    {
        await using var session = await OpenAsync(async route =>
        {
            await Task.Delay(3000);
            await route.ContinueAsync();
        });

        await EarlyFormJourneys.SignInTwiceAsync(session.Page);
        EarlyFormJourneys.NothingTypedIsInAnAddress(session.Page, _asked);
        await EarlyFormJourneys.ItIsTakenOnceAsync(session.Page, 30_000);

        // From here on it is a form like any other.
        await session.Page.ClickAsync("#send");
        await Expect(session.Page.Locator("#said")).ToHaveTextAsync("2 as Ada with 13 characters");
        EarlyFormJourneys.NothingTypedIsInAnAddress(session.Page, _asked);
    }

    [Fact]
    public async Task A_radio_nobody_listens_to_is_sent_as_it_was_chosen_once_the_script_is_there()
    {
        var mayLoad = new TaskCompletionSource();
        await using var session = await HookSession.OpenAsync<EarlyChoicePage>(playwright, journey: nameof(EarlyFormTests) + ".Choices", path: "/early-choice", waitUntil: WaitUntilState.Commit, beforeLoad: page =>
            page.RouteAsync("**/rask/rask.js*", async route =>
            {
                await mayLoad.Task;
                await route.ContinueAsync();
            }));

        await EarlyFormJourneys.ChoosesAndSendsAsync(session.Page, opensTheSelect: false);
        mayLoad.SetResult();

        await EarlyFormJourneys.TheChoicesAreTakenAsync(session.Page, 30_000, openedTheSelect: false);
    }

    [Fact]
    public async Task A_form_changed_after_it_was_pressed_is_not_sent_and_the_page_holds_what_was_typed()
    {
        var mayLoad = new TaskCompletionSource();
        await using var session = await OpenAsync(async route =>
        {
            await mayLoad.Task;
            await route.ContinueAsync();
        });

        await EarlyFormJourneys.SignInTwiceAsync(session.Page);
        await session.Page.FillAsync("#name", "Grace");
        mayLoad.SetResult();
        await session.Page.WaitForFunctionAsync("() => window.__raskLive === true");
        await EarlyFormJourneys.ItSaysThatNothingWasSentAsync(session.Page);
        await session.Page.ClickAsync("#send");

        await Expect(session.Page.Locator("#said")).ToHaveTextAsync("1 as Grace with 13 characters");
    }

    [Fact]
    public async Task What_is_said_of_a_form_that_is_not_sent_is_in_the_readers_language()
    {
        await using var session = await HookSession.OpenAsync<EarlyFormPage>(
            playwright, new() { Locale = "hu-HU" }, journey: nameof(EarlyFormTests) + ".Hungarian", path: "/early-form", cultures: static o => o.SupportedCultures.Add(Culture.Hu),
            beforeLoad: static page => page.RouteAsync("**/rask/rask.js*", static route => route.AbortAsync()));

        await session.Page.ClickAsync("#send");

        Assert.Equal("Az oldal még nem tudta fogadni, amit elküldött, ezért semmi sem változott.", await session.Page.Locator("#send").EvaluateAsync<string>("b => b.validationMessage"));
    }

    [Fact]
    public async Task A_form_whose_script_never_comes_stays_on_the_page()
    {
        await using var session = await OpenAsync(static route => route.AbortAsync());

        await EarlyFormJourneys.SignInTwiceAsync(session.Page);

        Assert.Equal("Ada", await session.Page.InputValueAsync("#name"));
        await session.Page.WaitForLoadStateAsync(LoadState.Load);
        await EarlyFormJourneys.EveryPressIsAnsweredAsync(session.Page);
        EarlyFormJourneys.NothingTypedIsInAnAddress(session.Page, _asked);
    }

    [Fact]
    public async Task With_no_script_at_all_it_is_posted_and_the_reader_is_told_that_nothing_changed()
    {
        await using var session = await OpenAsync(null, new() { JavaScriptEnabled = false });

        await session.Page.FillAsync("#name", "Ada");
        await session.Page.FillAsync("#password", EarlyFormJourneys.Secret);
        await session.Page.ClickAsync("#send");

        await Expect(session.Page.Locator("p").First).ToHaveTextAsync("The page wasn't ready to take what you sent, so nothing was changed.");
        EarlyFormJourneys.NothingTypedIsInAnAddress(session.Page, _asked);
        await session.Page.ClickAsync("a");
        await Expect(session.Page.Locator("#said")).ToHaveTextAsync("0 as nobody");
    }

    [Fact]
    public async Task A_search_form_of_the_browsers_own_goes_to_its_address_as_ever()
    {
        await using var session = await OpenAsync(static route => route.AbortAsync());

        await session.Page.FillAsync("#q", "lamps");
        await session.Page.ClickAsync("#find");

        await session.Page.WaitForURLAsync("**/early-form?q=lamps");
    }

    private Task<HookSession> OpenAsync(Func<IRoute, Task>? script, BrowserNewContextOptions? options = null) =>
        HookSession.OpenAsync<EarlyFormPage>(playwright, options, journey: nameof(EarlyFormTests), path: "/early-form", waitUntil: WaitUntilState.Commit, beforeLoad: async page =>
        {
            page.Request += (_, request) => _asked.Enqueue(request.Url);
            if (script is not null)
            {
                await page.RouteAsync("**/rask/rask.js*", script);
            }
        });
}
