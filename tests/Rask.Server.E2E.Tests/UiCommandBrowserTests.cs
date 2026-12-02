using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     <c>Ui.Command</c> on a live SERVER page: the palette is narrowed by typing, walked by the arrows and the pointer
///     and left in the browser, and the server hears only the command that is pressed — as Flux's palette asks its
///     server nothing until then.
/// </summary>
/// <remarks>
///     One journey over one host: focus, type, walk and leave; then, on a fresh load, the arrows, a query without
///     accents, the clear button; then, on another, Enter on the lit command.
/// </remarks>
public sealed class UiCommandBrowserTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Box = "#palette input";

    private const string Lit = "() => [...document.querySelectorAll('[role=option][data-active]')].map(o => o.dataset.raskMatch).join(', ')";

    private const string Named = "() => document.getElementById(document.querySelector('#palette input').getAttribute('aria-activedescendant') || '')?.dataset.raskMatch || ''";

    private const string Shown = "() => [...document.querySelectorAll('[role=option]')].filter(o => !o.hasAttribute('data-hidden')).map(o => o.dataset.raskMatch).join(', ')";

    [Fact]
    public async Task A_palette_is_narrowed_walked_and_left_in_the_browser_and_the_server_hears_only_the_command_pressed()
    {
        Socket? watch = null;
        await using var session = await HookSession.OpenAsync<CommandBrowserPage>(playwright, beforeLoad: page =>
        {
            watch = new Socket(page);
            return Task.CompletedTask;
        }, journey: nameof(UiCommandBrowserTests));
        var page = session.Page;
        var socket = watch!;

        await session.StepAsync("focusing, typing, walking and leaving a palette sends the server nothing", async () =>
        {
            await socket.SettledAsync(session);

            await page.ClickAsync(Box);
            var focused = await page.EvaluateAsync<string>(Lit);
            await page.Keyboard.TypeAsync("g");
            var narrowed = await page.EvaluateAsync<string>(Shown);
            await page.Keyboard.PressAsync("ArrowDown");
            var walked = await page.EvaluateAsync<string>(Named);
            await page.HoverAsync("[role=option]:not([data-hidden]) >> nth=0");
            await page.Mouse.MoveAsync(2, 2);
            await page.Keyboard.PressAsync("Tab");

            Assert.Equal("New invoice", focused);
            Assert.Equal("Réglages, Sign out", narrowed);
            Assert.Equal("Sign out", walked);
            Assert.Equal("", await page.EvaluateAsync<string>(Lit));
            Assert.Equal((0, 0), socket.Frames());
        });

        await session.StepAsync("on a fresh load the arrows light the commands shown and stop at the ends", async () =>
        {
            await socket.LoadAsync(session);
            await page.ClickAsync(Box);

            var lit = new List<string>();
            foreach (var key in new[] { "ArrowUp", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowDown", "ArrowUp" })
            {
                await page.Keyboard.PressAsync(key);
                lit.Add(await page.EvaluateAsync<string>(Lit));
            }

            Assert.Equal(["New invoice", "Archive", "Réglages", "Sign out", "Sign out", "Réglages"], lit);
            Assert.Equal("Réglages", await page.EvaluateAsync<string>(Named));
            Assert.Equal((0, 0), socket.Frames());
        });

        await session.StepAsync("a query matches without accents and says so when nothing is left", async () =>
        {
            socket.Mark();
            await page.ClickAsync(Box);

            await page.Keyboard.TypeAsync("REGL");
            var accents = await page.EvaluateAsync<string>(Shown);
            await page.Keyboard.TypeAsync("zzz");

            Assert.Equal("Réglages", accents);
            await Expect(page.GetByText("No results found")).ToBeVisibleAsync();
            await Expect(page.Locator("#palette [aria-label='Clear command input']")).ToBeVisibleAsync();
            Assert.Equal("", await page.EvaluateAsync<string>(Lit));
            Assert.Equal((0, 0), socket.Frames());
        });

        await session.StepAsync("the clear button empties the box and every command is back", async () =>
        {
            socket.Mark();
            await page.ClickAsync(Box);
            await page.Keyboard.TypeAsync("sign");

            await page.ClickAsync("#palette [aria-label='Clear command input']");

            await Expect(page.Locator(Box)).ToHaveValueAsync("");
            Assert.Equal("New invoice, Archive, Réglages, Sign out", await page.EvaluateAsync<string>(Shown));
            Assert.Equal((0, 0), socket.Frames());
        });

        await session.StepAsync("on a fresh load Enter presses the lit command, which is the page's own action, and the box starts over", async () =>
        {
            await socket.LoadAsync(session);
            await page.ClickAsync(Box);
            await page.Keyboard.TypeAsync("sign");

            await page.Keyboard.PressAsync("Enter");

            await Expect(page.Locator("#ran")).ToHaveTextAsync("Sign out");
            Assert.Equal(1, socket.Frames().Sent);
            await Expect(page.Locator(Box)).ToHaveValueAsync("");
            Assert.Equal("New invoice, Archive, Réglages, Sign out", await page.EvaluateAsync<string>(Shown));
            Assert.Equal("New invoice", await page.EvaluateAsync<string>(Lit));
        });
    }

    // The page's socket, counted from the moment the page and its hooks are in, across the loads of a journey.
    private sealed class Socket
    {
        private readonly int[] _counts = new int[2];
        private SocketHello _hello;
        private (int Sent, int Received) _before;

        // Before the page loads anything: the counter first, so a hello is in the count once it is said to have gone.
        public Socket(IPage page)
        {
            page.WebSocket += (_, socket) =>
            {
                socket.FrameSent += (_, _) => Interlocked.Increment(ref _counts[0]);
                socket.FrameReceived += (_, _) => Interlocked.Increment(ref _counts[1]);
            };
            _hello = SocketHello.Watch(page);
        }

        /// <summary>Waits for the hooks and the socket's hello, and counts from there.</summary>
        public async Task SettledAsync(HookSession session)
        {
            await session.HooksLoadedAsync();
            await _hello.SentAsync();
            Mark();
        }

        /// <summary>Loads the page afresh, on a socket of its own, and counts from once it has settled.</summary>
        public async Task LoadAsync(HookSession session)
        {
            _hello = SocketHello.Watch(session.Page);
            await session.Page.GotoAsync(session.BaseUrl + "/");
            await SettledAsync(session);
        }

        /// <summary>Counts from here.</summary>
        public void Mark() => _before = (Volatile.Read(ref _counts[0]), Volatile.Read(ref _counts[1]));

        /// <summary>Frames sent and received since the count was last started.</summary>
        public (int Sent, int Received) Frames() =>
            (Volatile.Read(ref _counts[0]) - _before.Sent, Volatile.Read(ref _counts[1]) - _before.Received);
    }
}

/// <summary>A palette of four commands on a Server page.</summary>
public sealed partial class CommandBrowserPage : Component
{
    private string _ran = "";

    protected override Component? HeadAssets => [Markup.Title["a command palette"], Markup.Style[Raw.Value(UiStylesheet.Css)]];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Style("width:480px;margin:16px")[
            P.Id("ran")[_ran],
            Div.Id("palette")[Ui.Command[
                Ui.CommandInput.Placeholder("Search..."),
                Ui.CommandItems[
                    Ui.CommandItem.OnClick(() => _ran = "New invoice")["New invoice"],
                    Ui.CommandItem["Archive"],
                    Ui.CommandItem.OnClick(() => _ran = "Réglages")["Réglages"],
                    Ui.CommandItem.OnClick(() => _ran = "Sign out")["Sign out"]
                ]
            ]]
        ];
}
