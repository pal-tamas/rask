using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Testing;
using static Microsoft.Playwright.Assertions;
using Journey = Rask.Tests.Playwright.Journey;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A reader quicker than the link turns something on and off again before the page has answered the first press: what is saved is what they meant, in
///     every control that holds more than a text (<c>UnansweredPage</c> in tests/Rask.Ui.Sample). Over the socket the answers are held, over plain HTTP what goes up;
///     and once the second press comes only when a button pressed after the first says it waits, for then a button takes no second press.
/// </summary>
public sealed class PressesBeforeTheAnswerTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    // A network that refuses the socket: it fails as it opens, and the page goes on over HTTP.
    private const string NoSocket =
        """
        window.WebSocket = class extends EventTarget {
            constructor() {
                super();
                this.readyState = 0;
                setTimeout(() => {
                    this.readyState = 3;
                    for (const type of ['error', 'close']) { const e = new Event(type); this['on' + type]?.(e); this.dispatchEvent(e); }
                }, 0);
            }
            send() {}
            close() {}
        };
        """;

    // The control, what is pressed in it, and what the page saves. A row is pressed on its words; `tick` where its tick stands; `cross` is the chip's.
    private static readonly (string Box, string Presses, string Saved)[] Cases =
    [
        ("shelves", "Beretta Beretta", ""),
        ("shelves", "Beretta tick:Beretta", ""),
        ("shelves", "Glock Beretta tick:Glock", "Beretta"),
        ("shelves", "Glock Glock Glock", "Glock"),
        ("towns", "Felsőkér Felsőkér", ""),
        ("towns", "Felsőkér tick:Felsőkér", ""),
        ("towns", "Felsőkér cross", ""),
        ("towns", "Alsókér Felsőkér Alsókér Kiskér", "2,3"),
        ("kinds", "Beretta tick:Beretta", ""),
        ("kinds", "Glock Beretta Glock", "Beretta"),
        ("plan", "free pro", "pro"),
        ("agreed", "on on", "False"),
        ("alerts", "on on", "False"),
        ("bold", "Bold Bold", "False"),
        ("marks", "B I B", "i"),
        ("menu", "Ticked Free Ticked Pro", "False pro"),
        ("days", "5 6 5", "6"),
    ];

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task What_is_pressed_twice_before_the_answer_is_saved_as_the_reader_meant_it(bool overHttp, bool afterAWait)
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(PressesBeforeTheAnswerTests) + (overHttp ? "-http" : afterAWait ? "-wait" : ""));
        var page = journey.Page;
        // What goes up waits behind this; done, it waits for nothing.
        var sends = new TaskCompletionSource();
        sends.SetResult();
        await HeldReplies.Install(page);
        if (overHttp)
        {
            await page.AddInitScriptAsync(NoSocket);
            await page.RouteAsync("**/_rask/send", async route =>
            {
                await sends.Task;
                await route.ContinueAsync();
            });
        }

        foreach (var (box, presses, saved) in Cases)
        {
            await journey.StepAsync($"{box}: {presses}", async () =>
            {
                await page.GotoAsync(app.BaseUrl + "/unanswered?shown=" + box);
                await page.WaitForRask();
                var opener = page.Locator($"#{box} [role=combobox], #{box} [data-slot=dropdown-menu-trigger]");
                if (await opener.CountAsync() > 0)
                {
                    await opener.ClickAsync();
                    await Expect(page.Locator($"#{box} :is([role=option], [role=menuitemradio])").First).ToBeVisibleAsync();
                    await page.WaitForRask();
                }

                sends = overHttp ? new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) : sends;
                await HeldReplies.HoldAsync(page);
                foreach (var press in presses.Split(' '))
                {
                    await PressAsync(page, box, press);
                    if (afterAWait)
                    {
                        // By script: a pointer on it would close an open list.
                        await page.EvaluateAsync("() => document.getElementById('wait').click()");
                        await Expect(page.Locator("#wait")).ToHaveAttributeAsync("aria-busy", "true");
                    }
                }

                await HeldReplies.ReleaseAsync(page);
                sends.TrySetResult();
                await page.WaitForRask();
                await page.Keyboard.PressAsync("Escape");
                await page.ClickAsync("#save");

                await Expect(page.Locator("#saved")).ToHaveTextAsync("saved " + saved);
                await Expect(page.Locator("[data-slot=toast]")).ToHaveCountAsync(0);
            });
        }
    }

    // The unbound ones keep their own state, and no form reads it: what is drawn is what is held.
    [Fact]
    public async Task A_toggle_nobody_binds_turns_back_before_the_answer_too()
    {
        await using var app = await SampleApp.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(PressesBeforeTheAnswerTests) + "-unbound");
        var page = journey.Page;
        await HeldReplies.Install(page);

        await journey.StepAsync("one on and off, and of two the first on and off", async () =>
        {
            await page.GotoAsync(app.BaseUrl + "/unanswered?shown=loose");
            await page.WaitForRask();
            await HeldReplies.HoldAsync(page);
            foreach (var press in new[] { "Loose", "Loose", "First", "Second", "First" })
            {
                await PressAsync(page, "loose", press);
            }

            await HeldReplies.ReleaseAsync(page);
            await page.WaitForRask();

            await Expect(page.Locator("#loose [aria-pressed=true]")).ToHaveTextAsync(["Second"]);
            await Expect(page.Locator("[data-slot=toast]")).ToHaveCountAsync(0);
        });
    }

    private static async Task PressAsync(IPage page, string box, string press)
    {
        var inside = page.Locator("#" + box);
        switch (box, press)
        {
            case (_, "cross"):
                await inside.Locator("[data-rask-list-remove]:visible").ClickAsync();
                return;
            case ("plan", _):
                await inside.Locator($"input[value={press}]").ClickAsync();
                return;
            case ("agreed" or "alerts", _):
                await inside.Locator("input:not([type=hidden])").ClickAsync();
                return;
            case ("days", _):
                await inside.Locator($"td[data-date='2026-03-0{press}'] button").ClickAsync();
                return;
            case ("menu", _):
                await inside.GetByText(press, new() { Exact = true }).ClickAsync();
                return;
            case ("bold" or "marks" or "loose", _):
                await inside.GetByRole(AriaRole.Button, new() { Name = press, Exact = true }).ClickAsync();
                return;
        }

        var (name, onTick) = press.StartsWith("tick:", StringComparison.Ordinal) ? (press[5..], true) : (press, false);
        var row = inside.Locator("[role=option]").Filter(new() { HasText = name }).First;
        var width = await row.EvaluateAsync<float>("row => row.offsetWidth");
        await row.ClickAsync(new() { Position = new() { X = onTick ? width - 14 : 40, Y = 12 } });
    }
}
