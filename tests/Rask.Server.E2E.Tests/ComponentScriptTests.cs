using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

using Ui = Rask.Old.Ui;

/// <summary>
///     A behaviour one component needs is a script of its own (<c>rask-hook-table.ts</c>): the calendar's arrives with the
///     first calendar, whichever way that comes, and what the reader did to it meanwhile is not lost.
/// </summary>
/// <remarks>
///     Three journeys over <see cref="CalendarElsewherePage" />, whose first page has a tooltip and no calendar: over the
///     socket and over the HTTP stream with the script held back, and under a policy that runs only scripts of the app's own
///     origin. How the hooks themselves arrive is <see cref="RuntimeHookLoadingTests" />.
/// </remarks>
public sealed class ComponentScriptTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Calendar = "**/rask/rask-hooks/calendar.js*";
    private const string Policy = "default-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self'";
    private const string Fifteenth = "#calendar td[data-date='2026-01-15'] button";
    private const string Twentieth = "#calendar td[data-date='2026-01-20'] button";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_first_calendar_a_page_move_brings_brings_its_script_and_loses_nothing_pressed_meanwhile(bool overHttp)
    {
        var held = new Held();
        await using var session = await HookSession.OpenAsync<CalendarElsewherePage>(
            playwright, beforeLoad: page => page.RouteAsync(Calendar, held.HoldAsync), blockWebSockets: overHttp,
            journey: nameof(ComponentScriptTests) + (overHttp ? ".Http" : ".Socket"));
        var page = session.Page;

        await session.StepAsync("a page with a tooltip and no calendar loads the hooks and no component's script", async () =>
        {
            await session.HooksLoadedAsync();
            await page.HoverAsync("#tip-trigger");

            Assert.True(await session.ShownAsync("#bubble"));
            Assert.Equal([""], await ScriptsAsync(page));
        });

        await session.StepAsync("a day pressed while the calendar's script is on its way is picked when it arrives", async () =>
        {
            await page.ClickAsync("#to-calendar");
            await page.ClickAsync(Fifteenth);
            Assert.True(held.Asked);
            await Expect(page.Locator("#day")).ToHaveTextAsync("day=");
            held.Release();

            await Expect(page.Locator("#day")).ToHaveTextAsync("day=2026-01-15");
            Assert.Equal(["", "calendar"], await ScriptsAsync(page));
        });

        await session.StepAsync("back and forward find the calendar working, its script still there once and asked for once", async () =>
        {
            await page.GoBackAsync();
            await Expect(page.Locator("#calendar")).ToHaveCountAsync(0);
            await page.GoForwardAsync();
            await page.ClickAsync(Twentieth);

            await Expect(page.Locator("#day")).ToHaveTextAsync("day=2026-01-20");
            Assert.Equal(["", "calendar"], await ScriptsAsync(page));
            Assert.Equal(1, held.Requests);
        });
    }

    [Fact]
    public async Task A_calendar_in_the_first_response_works_without_a_round_trip_of_its_own()
    {
        await using var session = await HookSession.OpenAsync<CalendarElsewherePage>(
            playwright, path: "/calendar", journey: nameof(ComponentScriptTests) + ".First");
        var page = session.Page;

        await session.StepAsync("both scripts stand in the response, in the order they run in", async () =>
        {
            var html = await (await page.Context.APIRequest.GetAsync(session.BaseUrl + "/calendar")).TextAsync();

            Assert.Matches("rask-hooks\\.js\\?v=([0-9a-f]+)\" data-rask-hooks=\"\" data-rask-managed></script><script src=\"/rask/rask-hooks/calendar\\.js\\?v=\\1\"", html);
        });

        await session.StepAsync("a day is picked, and the renders after it ask for nothing again", async () =>
        {
            await page.ClickAsync(Fifteenth);
            await Expect(page.Locator("#day")).ToHaveTextAsync("day=2026-01-15");
            await page.ClickAsync(Twentieth);
            await Expect(page.Locator("#day")).ToHaveTextAsync("day=2026-01-20");

            Assert.Equal(["", "calendar"], await ScriptsAsync(page));
            Assert.Equal(1, await session.HookBundleRequestsAsync());
        });
    }

    [Fact]
    public async Task Under_a_policy_that_runs_the_apps_own_scripts_only_the_calendars_is_one_of_them()
    {
        await using var session = await HookSession.OpenAsync<CalendarElsewherePage>(
            playwright, beforeLoad: RecordViolationsAsync, services: static services => services.AddSingleton<IStartupFilter, StrictPolicy>(),
            journey: nameof(ComponentScriptTests) + ".Policy");
        var page = session.Page;

        await session.StepAsync("the calendar a page move brings works and nothing broke the policy", async () =>
        {
            await page.ClickAsync("#to-calendar");
            await page.ClickAsync(Fifteenth);

            await Expect(page.Locator("#day")).ToHaveTextAsync("day=2026-01-15");
            Assert.Equal(Policy, (await page.Context.APIRequest.GetAsync(session.BaseUrl + "/")).Headers["content-security-policy"]);
            // The script that starts a dark page dark stands in the head itself, and this policy names no such script: it is refused, and nothing else is.
            Assert.Equal(["script-src-elem inline"], await page.EvaluateAsync<string[]>("() => window.__violations"));
        });

        // An app that admits scripts by nonce writes it on the runtime's own tag; what the runtime adds carries it on.
        await session.StepAsync("under a policy by nonce the scripts the runtime adds carry the runtime's own", async () =>
        {
            await page.RouteAsync(session.BaseUrl + "/", async route =>
            {
                var answer = await route.FetchAsync();
                var html = (await answer.TextAsync()).Replace("<script ", "<script nonce=\"n1\" ", StringComparison.Ordinal);
                var headers = new Dictionary<string, string>(answer.Headers, StringComparer.OrdinalIgnoreCase) { ["content-security-policy"] = "script-src 'nonce-n1'" };
                await route.FulfillAsync(new() { Response = answer, Body = html, Headers = headers });
            });
            await page.GotoAsync(session.BaseUrl + "/");
            await page.ClickAsync("#to-calendar");
            await page.ClickAsync(Fifteenth);

            await Expect(page.Locator("#day")).ToHaveTextAsync("day=2026-01-15");
            Assert.Empty(await page.EvaluateAsync<string[]>("() => window.__violations"));
        });
    }

    // The hook scripts the page holds, by name: those of the first response stand in <body>, later ones in <head>.
    private static Task<string[]> ScriptsAsync(IPage page) =>
        page.EvaluateAsync<string[]>("() => [...document.querySelectorAll('script[data-rask-hooks]')].map(s => s.getAttribute('data-rask-hooks')).sort()");

    private static Task RecordViolationsAsync(IPage page) =>
        page.AddInitScriptAsync("window.__violations = []; document.addEventListener('securitypolicyviolation', e => window.__violations.push(e.violatedDirective + ' ' + e.blockedURI));");

    // One file, held until the test lets it go.
    private sealed class Held
    {
        private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly ConcurrentQueue<string> _requests = [];

        public bool Asked => !_requests.IsEmpty;

        public int Requests => _requests.Count;

        public void Release() => _released.TrySetResult();

        public async Task HoldAsync(IRoute route)
        {
            _requests.Enqueue(route.Request.Url);
            await _released.Task;
            await route.ContinueAsync();
        }
    }

    private sealed class StrictPolicy : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(static (http, rest) =>
            {
                http.Response.Headers.ContentSecurityPolicy = Policy;
                return rest(http);
            });
            next(app);
        };
    }
}

/// <summary>A page with a tooltip, and at <c>/calendar</c> a calendar beside it.</summary>
public sealed partial class CalendarElsewherePage(RouteState route) : Component
{
    private DateOnly _day;

    protected override Component? HeadAssets => Markup.Title["a calendar elsewhere"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        P.Id("day")[_day == default ? "day=" : $"day={_day:yyyy-MM-dd}"],
        NavLink.Href("/calendar").Id("to-calendar")["calendar"],
        Span.Data("rask-tooltip", "bubble")[
            Button.Id("tip-trigger")["?"],
            Div.Id("bubble").Popover(Popover.Manual).Role("tooltip")["Help"]
        ],
        route.Path == "/calendar"
            ? Ui.Calendar.Value(_day).Id("calendar").Locale("en-US").OpenTo(new DateOnly(2026, 1, 1)).OnChange(d => _day = d)
            : null
    ];
}
