using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A reader quicker than the link (rask-hooks/lib/list-sent.ts): what they picked stands until the page has answered all of it, whatever its answer to
///     an earlier pick draws meanwhile. The page's answers are held here and let through one by one.
/// </summary>
public sealed class PicksBeforeTheAnswerTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Chosen = "[role=option][aria-selected=true]";
    private readonly ConcurrentQueue<Action> _held = new();
    private volatile bool _holds;

    [Fact]
    public async Task A_list_opened_again_starts_on_what_was_just_picked()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/select-demo");
        var page = journey.Page;

        await journey.StepAsync("picked and opened again: no answer has come", async () =>
        {
            await Press(page, "ArrowDown", "End", "Enter", "ArrowDown");

            await Expect(page.Locator("[role=option][data-active]")).ToHaveTextAsync("Pineapple");
            await Expect(page.Locator(Chosen)).ToHaveCountAsync(0);
        });

        await journey.StepAsync("and stays there once it has", async () =>
        {
            LetGo();

            await Expect(page.Locator(Chosen)).ToHaveTextAsync("Pineapple");
            await Expect(page.Locator("[role=option][data-active]")).ToHaveTextAsync("Pineapple");
        });
    }

    [Fact]
    public async Task The_answer_to_an_earlier_pick_does_not_put_its_words_over_the_later_one()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/select-demo");
        var page = journey.Page;
        var select = page.GetByRole(AriaRole.Combobox);

        await journey.StepAsync("two picks, and the answer to the first", async () =>
        {
            await Press(page, "ArrowDown", "End", "Enter");
            await Answered(1);
            await Press(page, "ArrowDown", "b", "Enter");
            await Answered(2);
            LetGo(1);

            await Expect(page.Locator(Chosen)).ToHaveTextAsync("Pineapple");
            await Expect(select).ToHaveTextAsync("Banana");
        });

        await journey.StepAsync("and the answer to the second", async () =>
        {
            LetGo();

            await Expect(page.Locator(Chosen)).ToHaveTextAsync("Banana");
            await Expect(select).ToHaveTextAsync("Banana");
        });
    }

    [Fact]
    public async Task A_chip_the_page_has_drawn_takes_the_place_of_the_one_that_stood_for_it()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Open(app, "/view/combobox-multiple");
        var page = journey.Page;
        var chips = page.Locator("[data-slot=combobox-chip]:visible");

        await journey.StepAsync("two more picks, and the answer to the first", async () =>
        {
            await Press(page, "ArrowDown", "ArrowDown", "Enter");
            await Answered(1);
            await Press(page, "ArrowDown", "Enter");
            await Answered(2);
            LetGo(1);

            await Expect(page.Locator(Chosen)).ToHaveTextAsync(["Next.js", "SvelteKit"]);
            await Expect(chips).ToHaveTextAsync(["Next.js", "SvelteKit", "Nuxt.js"]);
        });

        await journey.StepAsync("and the answer to the second", async () =>
        {
            LetGo();

            await Expect(page.Locator(Chosen)).ToHaveCountAsync(3);
            await Expect(chips).ToHaveTextAsync(["Next.js", "SvelteKit", "Nuxt.js"]);
        });
    }

    private async Task<Journey> Open(SampleApp app, string path)
    {
        var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(PicksBeforeTheAnswerTests), new() { ViewportSize = new() { Width = 1280, Height = 900 }, Locale = "en-GB" });
        var page = journey.Page;
        await page.RouteWebSocketAsync(new Regex(".*"), socket => socket.ConnectToServer().OnMessage(frame =>
        {
            if (_holds)
            {
                _held.Enqueue(() => Send(socket, frame));
            }
            else
            {
                Send(socket, frame);
            }
        }));
        await page.GotoAsync(app.BaseUrl + path);
        await page.WaitForRask();
        await page.GetByRole(AriaRole.Combobox).FocusAsync();
        _holds = true;
        return journey;
    }

    // An answer is two frames: what it draws, and that it is one.
    private async Task Answered(int answers)
    {
        while (_held.Count < answers * 2)
        {
            await Task.Delay(20, TestContext.Current.CancellationToken);
        }
    }

    private void LetGo(int answers = int.MaxValue)
    {
        _holds = answers < int.MaxValue;
        for (var frames = 0L; frames < answers * 2L && _held.TryDequeue(out var send); frames++)
        {
            send();
        }
    }

    private static void Send(IWebSocketRoute socket, IWebSocketFrame frame)
    {
        if (frame.Text is { } text)
        {
            socket.Send(text);
        }
        else
        {
            socket.Send(frame.Binary!);
        }
    }

    private static async Task Press(IPage page, params string[] keys)
    {
        foreach (var key in keys)
        {
            await page.Keyboard.PressAsync(key);
        }
    }
}
