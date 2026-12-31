using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The error panel, the build's status and the hot-reload pill are a script of their own (<c>rask-hooks/alone/dev.ts</c>): a page in
///     production never asks for it and never waits for it, and one in development has it before the server is gone.
/// </summary>
public sealed class DevHalfTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Status = "http://dev.test/status";

    // A connection the test can take away: the open socket closes, every new one goes where nobody listens, and the plain requests a
    // page falls back to fail.
    private const string Droppable =
        """
        (() => {
            const Native = window.WebSocket, open = [];
            window.WebSocket = function (url, ...rest) {
                const socket = new Native(window.__down ? "ws://127.0.0.1:9/" : url, ...rest);
                open.push(socket);
                return socket;
            };
            window.WebSocket.prototype = Native.prototype;
            Object.assign(window.WebSocket, Native);
            const ask = window.fetch;
            window.fetch = (url, ...rest) => window.__down && String(url).startsWith("/") ? Promise.reject(new TypeError("no server")) : ask(url, ...rest);
            window.__drop = () => { window.__down = true; open.forEach(socket => socket.close()); };
            // The network goes for a moment only: the page may connect again at once.
            window.__blip = () => open.forEach(socket => socket.close());
            window.__shown = 0;
            new MutationObserver(() => { if (document.querySelector(".rask-overlay[data-show]")) window.__shown++; })
                .observe(document, {subtree: true, childList: true, attributes: true, attributeFilter: ["data-show"]});
        })();
        """;

    // What the server stamps on <body> under `rask dev`, there before the runtime reads it.
    private const string InDevelopment =
        $$"""
        new MutationObserver((_, watch) => {
            if (!document.body) return;
            watch.disconnect();
            document.body.setAttribute("data-rask-dev", "");
            document.body.setAttribute("data-rask-dev-status", "{{Status}}");
        }).observe(document, {childList: true, subtree: true});
        """;

    [Fact]
    public async Task In_production_a_blip_shows_nothing_and_a_longer_drop_the_overlay_with_nothing_asked_for()
    {
        var asked = 0;
        await using var session = await HookSession.OpenAsync<OneSocketPage>(playwright, journey: nameof(DevHalfTests) + ".Production", beforeLoad: async page =>
        {
            await page.Clock.InstallAsync();
            await page.AddInitScriptAsync(Droppable);
            // Were the script asked for, it would never come: an overlay that waited for it would never show.
            await page.RouteAsync("**/rask-hooks/dev.js*", route =>
            {
                asked++;
                return Task.CompletedTask;
            });
        });

        var page = session.Page;
        Task Inert(bool value) => WaitFor.True(async () => await page.EvaluateAsync<bool>("() => document.body.inert") == value, "the page to be " + (value ? "held" : "free"));
        Task<int> Shown() => page.EvaluateAsync<int>("() => window.__shown");

        // The page's clock stands still and is moved by hand, so a slow machine cannot turn a blip into an outage.
        await session.StepAsync("a blip the page gets over within the grace shows nothing", async () =>
        {
            await Inert(false);
            await page.Clock.PauseAtAsync(DateTime.UtcNow.AddMinutes(1));
            await page.EvaluateAsync("() => window.__blip()");
            await Inert(true);
            await page.Clock.RunForAsync(600);
            await Inert(false);
            await page.Clock.RunForAsync(3000);

            Assert.Equal(0, await Shown());
        });

        await session.StepAsync("a longer drop shows the overlay after it, and the page asked for nothing", async () =>
        {
            await page.EvaluateAsync("() => window.__drop()");
            await Inert(true);
            await page.Clock.RunForAsync(600);
            Assert.Equal(0, await Shown());
            await page.Clock.RunForAsync(200);

            await Expect(page.Locator(".rask-overlay[data-show]")).ToBeVisibleAsync();
            Assert.Equal(0, asked);
        });
    }

    [Fact]
    public async Task In_development_a_build_that_broke_shows_its_errors_in_place_of_the_overlay_until_it_compiles()
    {
        var state = """{"state":"failed","html":"<div data-rask-managed data-rask-dev-error=\"build\"><p class=\"rask-deverr__title\">Shelf.cs does not compile</p></div>"}""";
        var asked = 0;
        await using var session = await HookSession.OpenAsync<OneSocketPage>(playwright, journey: nameof(DevHalfTests) + ".Development", beforeLoad: async page =>
        {
            await page.AddInitScriptAsync(Droppable);
            await page.AddInitScriptAsync(InDevelopment);
            page.Request += (_, request) => asked += request.Url.Contains("/rask-hooks/dev.js", StringComparison.Ordinal) ? 1 : 0;
            await page.RouteAsync(Status, route => route.FulfillAsync(new() { ContentType = "application/json", Body = state, Headers = [new("Access-Control-Allow-Origin", "*")] }));
        });
        var page = session.Page;

        await session.StepAsync("the script is there before anything has gone wrong", async () =>
        {
            await page.WaitForFunctionAsync("() => window.__raskDev !== undefined");

            Assert.Equal(1, asked);
        });

        await session.StepAsync("a broken build is said by its errors", async () =>
        {
            await page.EvaluateAsync("() => window.__drop()");

            await Expect(page.GetByText("Shelf.cs does not compile")).ToBeVisibleAsync();
            await Expect(page.Locator(".rask-overlay[data-show]")).ToHaveCountAsync(0);
        });

        await session.StepAsync("once it compiles, the page is reconnecting", async () =>
        {
            state = """{"state":"ok"}""";

            await Expect(page.Locator(".rask-overlay[data-show]")).ToBeVisibleAsync();
            await Expect(page.GetByText("Shelf.cs does not compile")).ToBeHiddenAsync();
            Assert.Equal(1, asked);
        });
    }
}
