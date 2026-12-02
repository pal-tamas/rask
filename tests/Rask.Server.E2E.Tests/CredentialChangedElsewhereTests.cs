using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Routing;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a test app; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     Two tabs of one browser. The browser's credential changes in one — through a plain endpoint of the host that
///     Rask knows nothing about, or through Rask's own sign-in — and the other, whose socket was opened with the old
///     one, acts under the new one at its next action.
/// </summary>
/// <remarks>
///     One journey on one host, a step for each way the credential changes (another tenant, another user, a question
///     held or failed, nobody, Rask's own sign-in, a question never answered); each step opens the tab afresh with no
///     cookie, as a browser new to the app.
///     <para>
///         A request per update gets this from the cookie it carries. A socket sees the cookie once, so the tab asks
///         when it becomes the reader's again and opens its connection anew before it sends (rask-auth-watch.ts). Only
///         a browser proves the halves meet: that the question carries the cookie, that the upgrade after it does, and
///         that what the reader typed and pressed meanwhile is neither lost nor run for the user before.
///     </para>
/// </remarks>
public sealed class CredentialChangedElsewhereTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly LocatorAssertionsToHaveTextOptions Settled = new() { Timeout = 15_000 };

    [Fact]
    public async Task A_tab_acts_as_whoever_its_browser_carries_now_however_the_credential_changed_elsewhere()
    {
        await using var host = await LiveServerHost.StartAsync<WhoApp>(blockWebSockets: false, cookieSignIn: true, beside: IssuesTokens);
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(CredentialChangedElsewhereTests));
        // The tab this journey is about: each step opens it afresh, with no cookie, no route and nothing acted yet.
        var desk = journey.Page;

        await journey.StepAsync("a tab acts in the tenant its user chose in another tab and keeps what was typed in it", async () =>
        {
            await OpenDeskAsync(desk, host, "/token?user=alice&tenant=7");
            await desk.FillAsync("#note", "half a thought");

            await ElsewhereAsync(desk, host, "/token?user=alice&tenant=8");
            await ComeBackToAsync(desk);
            await desk.ClickAsync("#act");

            await Expect(desk.Locator("#acted")).ToHaveTextAsync("acted=alice:8", Settled);
            await Expect(desk.Locator("#who")).ToHaveTextAsync("who=alice:8");
            await Expect(desk.Locator("#mounts")).ToHaveTextAsync("mounts=1");
            await Expect(desk.Locator("#note")).ToHaveValueAsync("half a thought");
            Assert.Equal(["alice:8"], WhoDeskPage.Acted);
        });
        await journey.StepAsync("a tab whose browser now carries another user loads again as them and runs nothing for the one before", async () =>
        {
            await OpenDeskAsync(desk, host, "/token?user=alice&tenant=7");

            await ElsewhereAsync(desk, host, "/token?user=bob&tenant=7");
            await ComeBackAndPressAsync(desk);

            // The press is held while the tab asks and leaves only on a connection opened again — at the answer, or
            // after HOLD_MS without one, whichever comes first — which bob's cookie opens: it is dropped with alice's
            // page, nothing ran for anybody, and what the tab shows is bob's.
            await Expect(desk.Locator("#who")).ToHaveTextAsync("who=bob:7", Settled);
            Assert.Empty(WhoDeskPage.Acted);
        });
        // The question never comes back in time. The press is not sent on alice's socket after a moment, as it once was:
        // the tab opens its connection again with the cookie as it is now, and loads again as bob.
        await journey.StepAsync("a tab whose question is held past the moment loads again as the user its browser now carries and runs nothing", async () =>
        {
            await OpenDeskAsync(desk, host, "/token?user=alice&tenant=7");
            // Held, never answered: only the page's own give-up ends it, long after the moment a press waits.
            await desk.RouteAsync("**/_rask/auth/who**", static _ => Task.CompletedTask);

            await ElsewhereAsync(desk, host, "/token?user=bob&tenant=7");
            await ComeBackAndPressAsync(desk);

            await Expect(desk.Locator("#who")).ToHaveTextAsync("who=bob:7", Settled);
            Assert.Empty(WhoDeskPage.Acted);
        });
        // Fail closed: a question that fails outright — offline, refused, cut off — is no "the same" either.
        await journey.StepAsync("a tab whose question fails and whose browser carries nobody goes to the sign-in page and runs nothing", async () =>
        {
            await OpenDeskAsync(desk, host, "/token?user=alice&tenant=7");
            await desk.RouteAsync("**/_rask/auth/who**", static route => route.AbortAsync("internetdisconnected"));

            await ElsewhereAsync(desk, host, "/gone");
            await ComeBackAndPressAsync(desk);

            await Expect(desk.Locator("#sign-in-page")).ToHaveTextAsync("sign in here", Settled);
            await Expect(desk).ToHaveURLAsync(host.BaseUrl + "/login?returnUrl=%2Fwhose");
            Assert.Empty(WhoDeskPage.Acted);
        });
        await journey.StepAsync("a tab whose browser no longer carries anybody goes to the sign-in page with the way back", async () =>
        {
            await OpenDeskAsync(desk, host, "/token?user=alice&tenant=7");

            await ElsewhereAsync(desk, host, "/gone");
            await ComeBackAndPressAsync(desk);

            await Expect(desk.Locator("#sign-in-page")).ToHaveTextAsync("sign in here", Settled);
            await Expect(desk).ToHaveURLAsync(host.BaseUrl + "/login?returnUrl=%2Fwhose");
            Assert.Empty(WhoDeskPage.Acted);
        });
        // Rask's own sign-in changes the cookie through its handoff, and the tab that did it tells the others.
        await journey.StepAsync("a tab open beside the one that signed in acts as the signed-in user without being touched first", async () =>
        {
            await OpenDeskAsync(desk, host, "/whose");
            await desk.FillAsync("#note", "half a thought");

            var other = await desk.Context.NewPageAsync();
            await other.GotoAsync(host.BaseUrl + "/whose");
            await other.ClickAsync("#sign-in");
            await Expect(other.Locator("#who")).ToHaveTextAsync("who=carol:3", Settled);

            await Expect(desk.Locator("#who")).ToHaveTextAsync("who=carol:3", Settled);
            await desk.ClickAsync("#act");
            await Expect(desk.Locator("#acted")).ToHaveTextAsync("acted=carol:3", Settled);
            await Expect(desk.Locator("#mounts")).ToHaveTextAsync("mounts=1");
            await Expect(desk.Locator("#note")).ToHaveValueAsync("half a thought");
        });
        // A loaded host can be slow to answer the question. Late or never is no answer, and not "the same" either: after
        // a moment the tab opens its socket again, once, and what the reader pressed leaves on the new one — whose
        // upgrade carried alice's cookie, so it runs for her, on the page she had. The late give-up opens nothing more.
        // The LAST step: the listeners it puts on the tab stay there.
        await journey.StepAsync("a tab whose question is never answered opens its socket again once and acts for the same user", async () =>
        {
            await OpenDeskAsync(desk, host, "/token?user=alice&tenant=7");
            var sockets = 0;
            desk.WebSocket += (_, _) => Interlocked.Increment(ref sockets);
            var gaveUp = new TaskCompletionSource();
            desk.RequestFailed += (_, request) =>
            {
                if (request.Url.Contains("/_rask/auth/who", StringComparison.Ordinal))
                {
                    gaveUp.TrySetResult();
                }
            };
            // Held, never answered: the request stays open until the page gives up on it.
            await desk.RouteAsync("**/_rask/auth/who**", static _ => Task.CompletedTask);

            await ComeBackToAsync(desk);
            await desk.ClickAsync("#act");
            await Expect(desk.Locator("#acted")).ToHaveTextAsync("acted=alice:7", Settled);
            await gaveUp.Task.WaitAsync(TimeSpan.FromSeconds(60), TestContext.Current.CancellationToken);
            await desk.ClickAsync("#act");

            // The second press renders what the first did, so its arrival is read off the server, bounded.
            for (var waited = 0; WhoDeskPage.Acted.Count < 2 && waited < 150; waited++)
            {
                await Task.Delay(100, TestContext.Current.CancellationToken);
            }

            Assert.Equal(["alice:7", "alice:7"], WhoDeskPage.Acted);
            Assert.Equal(1, Volatile.Read(ref sockets));
            await Expect(desk.Locator("#mounts")).ToHaveTextAsync("mounts=1");
        });
    }

    // The app's own endpoints, as an older API in the same host has them: one issues the cookie — again, with
    // another tenant or for another user — and one takes it away. Neither goes through Rask.
    private static void IssuesTokens(WebApplication app)
    {
        app.MapGet("/token", async context =>
        {
            await context.SignInAsync(
                LiveServerHost.CookieScheme,
                WhoDeskPage.Principal(context.Request.Query["user"].ToString(), context.Request.Query["tenant"].ToString()));
            context.Response.Redirect("/whose");
        });
        app.MapGet("/gone", async context =>
        {
            await context.SignOutAsync(LiveServerHost.CookieScheme);
            await context.Response.WriteAsync("gone");
        });
    }

    // Opens the desk afresh, as a browser that never saw this app would: the tabs a step before opened beside it are
    // closed, its cookie and its routes are gone, and nothing has acted yet.
    private static async Task OpenDeskAsync(IPage desk, LiveServerHost host, string path)
    {
        foreach (var beside in desk.Context.Pages.Where(page => page != desk).ToList())
        {
            await beside.CloseAsync();
        }

        await desk.UnrouteAllAsync();
        await desk.Context.ClearCookiesAsync();
        WhoDeskPage.Acted.Clear();
        await desk.GotoAsync(host.BaseUrl + path);
        await Expect(desk.Locator("#mounts")).ToHaveTextAsync("mounts=1", Settled);

        // Connected before anything changes elsewhere: the socket this journey is about is the one opened now.
        await desk.WaitForFunctionAsync("() => document.body.inert === false && !document.querySelector('.rask-overlay[data-show]')");
    }

    // Another tab of the same browser goes to one of the app's own endpoints, which changes the cookie.
    private static async Task ElsewhereAsync(IPage desk, LiveServerHost host, string path)
    {
        var elsewhere = await desk.Context.NewPageAsync();
        await elsewhere.GotoAsync(host.BaseUrl + path);
    }

    // The reader comes back and presses at once, as a hand already on the mouse does. Both in ONE script: the focus
    // asks the server before the script ends, so the press always lands while the question is out — and the page,
    // which the answer replaces, cannot be replaced under a second evaluation that would race its reload.
    private static async Task ComeBackAndPressAsync(IPage page)
    {
        await page.BringToFrontAsync();
        await page.EvaluateAsync("() => { window.dispatchEvent(new Event('focus')); document.getElementById('act').click(); }");
    }

    // The reader comes back to the tab. A headless page never loses the focus it never had to take, so the event a
    // real window raises is raised here.
    private static async Task ComeBackToAsync(IPage page)
    {
        await page.BringToFrontAsync();
        await page.EvaluateAsync("() => window.dispatchEvent(new Event('focus'))");
    }
}

public sealed partial class WhoApp : Component
{
    protected override Component? HeadAssets => Title["who"];
    protected override string? HtmlLang => "en";

    protected override Component? Render() => Router;
}

/// <summary>Shows who the page is for, who its last handler ran for, and how often it was mounted.</summary>
[Route("/whose")]
[AllowAnonymous]
public sealed partial class WhoDeskPage(IUserProvider users, AuthSignIn auth) : Component
{
    /// <summary>Who each handler ran for, across every tab of the test in progress.</summary>
    public static ConcurrentQueue<string> Acted { get; } = new();

    private string _acted = "none";
    private int _mounts;

    public static ClaimsPrincipal Principal(string user, string tenant) =>
        new(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, user), new Claim(ClaimTypes.Name, user), new Claim("tenant", tenant)],
            LiveServerHost.CookieScheme));

    protected override Task OnMount()
    {
        _mounts++;
        return Task.CompletedTask;
    }

    protected override Component? Render() =>
    [
        P.Id("who")[$"who={Who()}"],
        P.Id("acted")[$"acted={_acted}"],
        P.Id("mounts")[$"mounts={_mounts}"],
        Input.Value(string.Empty).Id("note"),
        Button.Id("act").OnClick(Act)["act"],
        Button.Id("sign-in").OnClick(() => auth.SignIn(Principal("carol", "3"), "/whose", LiveServerHost.CookieScheme))["sign in"]
    ];

    private void Act()
    {
        _acted = Who();
        Acted.Enqueue(_acted);
    }

    private string Who() =>
        users.Current.Identity is { IsAuthenticated: true, Name: var name }
            ? $"{name}:{users.Current.FindFirst("tenant")?.Value}"
            : "nobody";
}

[Route("/login")]
[AllowAnonymous]
public sealed partial class WhoLoginPage : Component
{
    protected override Component? Render() => P.Id("sign-in-page")["sign in here"];
}
