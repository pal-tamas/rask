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
        SocketCount? watch = null;
        await using var session = await HookSession.OpenAsync<CommandBrowserPage>(playwright, beforeLoad: page =>
        {
            watch = new SocketCount(page);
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
            // shadcn's Command (cmdk) keeps the row it had lit when the reader leaves: the palette's own mark, which a key elsewhere does not run.
            Assert.Equal("Réglages", await page.EvaluateAsync<string>(Lit));
            await page.Keyboard.PressAsync("Enter");
            Assert.Equal("", await page.Locator("#ran").TextContentAsync());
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
            Assert.Equal("", await page.EvaluateAsync<string>(Lit));
            Assert.Equal((0, 0), socket.Frames());
        });

        await session.StepAsync("a box emptied by select-all and Delete brings every command back, the first marked", async () =>
        {
            socket.Mark();
            await page.ClickAsync(Box);
            await page.Keyboard.TypeAsync("sign");

            await page.Keyboard.PressAsync("ControlOrMeta+a");
            await page.Keyboard.PressAsync("Delete");

            await Expect(page.Locator(Box)).ToHaveValueAsync("");
            Assert.Equal("New invoice, Archive, Réglages, Sign out", await page.EvaluateAsync<string>(Shown));
            Assert.Equal("New invoice", await page.EvaluateAsync<string>(Lit));
            Assert.Equal((0, 0), socket.Frames());
        });

        await session.StepAsync("on a fresh load Enter presses the lit command, which is the page's own action, and the box keeps what was typed", async () =>
        {
            await socket.LoadAsync(session);
            await page.ClickAsync(Box);
            await page.Keyboard.TypeAsync("sign");

            await page.Keyboard.PressAsync("Enter");

            await Expect(page.Locator("#ran")).ToHaveTextAsync("Sign out");
            Assert.Equal(1, socket.Frames().Sent);
            // shadcn's Command does not empty its box when a command runs (the old kit did): what was typed stays, and so does what it narrowed to.
            await Expect(page.Locator(Box)).ToHaveValueAsync("sign");
            Assert.Equal("Sign out", await page.EvaluateAsync<string>(Shown));
            Assert.Equal("Sign out", await page.EvaluateAsync<string>(Lit));
        });
    }

    // The page's socket, counted from the moment the page and its hooks are in, across the loads of a journey.
}

/// <summary>A palette of four commands on a Server page.</summary>
public sealed partial class CommandBrowserPage : Component
{
    private string _ran = "";

    protected override Component? HeadAssets => Markup.Title["a command palette"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
        Div.Style("width:480px;margin:16px")[
            P.Id("ran")[_ran],
            Div.Id("palette")[Ui.Command[
                Ui.CommandInput.Placeholder("Search..."),
                Ui.CommandList[
                    Ui.CommandEmpty,
                    Ui.CommandItem.OnClick(() => _ran = "New invoice")["New invoice"],
                    Ui.CommandItem["Archive"],
                    Ui.CommandItem.OnClick(() => _ran = "Réglages")["Réglages"],
                    Ui.CommandItem.OnClick(() => _ran = "Sign out")["Sign out"]
                ]
            ]]
        ];
}
