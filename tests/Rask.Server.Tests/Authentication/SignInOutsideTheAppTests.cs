using System.Net;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Authentication;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;
using Rask.Server.Tests.WebSockets;

namespace Rask.Server.Tests.Authentication;

/// <summary>
///     An app mounted under a path base beside a site that owns the sign-in page — no page of its own at
///     <c>/login</c>. A session whose sign-in ended is sent to the sign-in page the host's authentication names, as a
///     page load with the full address of the page as the way back, because the app's router has nothing there to
///     show; with none named it is sent nowhere, as Rask cannot know who serves an address outside its routes.
/// </summary>
/// <remarks>
///     In the route-registry collection: hiding the sign-in page means replacing this assembly's routes, which every
///     other test here reads.
/// </remarks>
[Collection(MountNavigationTests.Name)]
public sealed partial class SignInOutsideTheAppTests : IDisposable
{
    private const string UserHeader = "X-Test-User";

    private readonly RouteTable _routes = RouteTable.Isolate(withTheProcess: true);

    public void Dispose() => _routes.Dispose();

    [Fact]
    public async Task An_event_after_the_sign_in_ended_loads_the_cookie_scheme_s_login_page_with_the_page_s_full_address()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: "/login");
        var page = await OpenAsync(host, "/uj/open?tab=2");
        using var ws = await AttachAsync(host, page.SessionId);
        host.Services.GetRequiredService<Directory>().SignedOut = true;

        await ws.SendJsonAsync(new { id = page.Save }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(IsLocation, "the frame that loads the sign-in page");

        AssertLeavesFor(frame, "/login?ReturnUrl=%2Fuj%2Fopen%3Ftab%3D2");
        Assert.Empty(host.Services.GetRequiredService<SessionStaysItsUsersTests.Ledger>().Saves);
    }

    [Fact]
    public async Task A_navigation_after_the_sign_in_ended_loads_the_cookie_scheme_s_login_page_with_where_it_was_going()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: "/login");
        var page = await OpenAsync(host, "/uj/open");
        using var ws = await AttachAsync(host, page.SessionId);
        host.Services.GetRequiredService<Directory>().SignedOut = true;

        await ws.SendJsonAsync(new { type = "navigate", path = "/kept" }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(IsLocation, "the frame that loads the sign-in page");

        AssertLeavesFor(frame, "/login?ReturnUrl=%2Fuj%2Fkept");
    }

    [Fact]
    public async Task An_app_with_its_own_sign_in_page_still_shows_it_in_place_with_the_way_back_inside_the_app()
    {
        using var host = CreateHost(loginPath: "/login");
        var page = await OpenAsync(host, "/uj/open");
        using var ws = await AttachAsync(host, page.SessionId);
        host.Services.GetRequiredService<Directory>().SignedOut = true;

        await ws.SendJsonAsync(new { id = page.Save }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveNavigationToAsync("/login?returnUrl=%2Fopen");

        Assert.Contains("sign in here", frame, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_app_with_no_sign_in_page_anywhere_leaves_the_page_where_it_is_drawn_for_nobody()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: null);
        var page = await OpenAsync(host, "/uj/open");
        using var ws = await AttachAsync(host, page.SessionId);
        host.Services.GetRequiredService<Directory>().SignedOut = true;

        await ws.SendJsonAsync(new { id = page.Save }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(static f => f.Contains("who=anon", StringComparison.Ordinal), "the page drawn for nobody");

        Assert.DoesNotContain("/login", frame, StringComparison.Ordinal);
        Assert.False(IsLocation(frame));
    }

    [Fact]
    public async Task A_tab_that_lost_its_user_reloads_into_the_cookie_scheme_s_login_page_with_the_page_s_full_address()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: "/login");

        using var response = await ReloadAfterTheSignInEndedAsync(host, "/uj/open?tab=2");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/login?ReturnUrl=%2Fuj%2Fopen%3Ftab%3D2", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_tab_that_lost_its_user_reloads_into_the_app_s_own_sign_in_page_under_its_path_base()
    {
        using var host = CreateHost(loginPath: "/login");

        using var response = await ReloadAfterTheSignInEndedAsync(host, "/uj/open?tab=2");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/uj/login?returnUrl=%2Fopen%3Ftab%3D2", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_tab_that_lost_its_user_with_no_sign_in_page_anywhere_gets_its_page()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: null);

        using var response = await ReloadAfterTheSignInEndedAsync(host, "/uj/open?tab=2");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task An_event_after_the_sign_in_ended_loads_the_configured_sign_in_path_when_no_scheme_names_one()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: null, signInPath: "/login");
        var page = await OpenAsync(host, "/uj/open?tab=2");
        using var ws = await AttachAsync(host, page.SessionId);
        host.Services.GetRequiredService<Directory>().SignedOut = true;

        await ws.SendJsonAsync(new { id = page.Save }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(IsLocation, "the frame that loads the sign-in page");

        AssertLeavesFor(frame, "/login?returnUrl=%2Fuj%2Fopen%3Ftab%3D2");
    }

    [Fact]
    public async Task A_tab_that_lost_its_user_reloads_into_the_configured_sign_in_path_when_no_scheme_names_one()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: null, signInPath: "/login");

        using var response = await ReloadAfterTheSignInEndedAsync(host, "/uj/open?tab=2");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/login?returnUrl=%2Fuj%2Fopen%3Ftab%3D2", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task The_app_s_own_sign_in_page_wins_over_the_configured_sign_in_path()
    {
        using var host = CreateHost(loginPath: null, signInPath: "/old/login");
        var page = await OpenAsync(host, "/uj/open");
        using var ws = await AttachAsync(host, page.SessionId);
        host.Services.GetRequiredService<Directory>().SignedOut = true;

        await ws.SendJsonAsync(new { id = page.Save }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveNavigationToAsync("/login?returnUrl=%2Fopen");

        Assert.Contains("sign in here", frame, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_cookie_scheme_s_login_path_wins_over_the_configured_sign_in_path()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: "/account/login", signInPath: "/old/login");

        using var response = await ReloadAfterTheSignInEndedAsync(host, "/uj/open");

        Assert.Equal("/account/login?ReturnUrl=%2Fuj%2Fopen", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("")]
    [InlineData("login")]
    [InlineData("//evil.example/login")]
    [InlineData("https://evil.example/login")]
    public void A_sign_in_path_that_is_not_a_path_on_this_site_is_refused_at_start(string path)
    {
        var options = new RaskServerOptions { SignInPath = path };

        Assert.Throws<InvalidOperationException>(options.Validate);
    }

    // ── helpers ──────────────────────────────────────────────────────────────────────────────────

    // This assembly's routes without its page at /login: the app the site's sign-in page is beside.
    private void HideTheSignInPage() =>
        _routes.Replace(typeof(__RaskRoutesRegistry), [
            new RouteRegistration(typeof(FollowOpenPage), "/open", null),
            new RouteRegistration(typeof(FollowKeptPage), "/kept", null),
        ]);

    // A host whose default challenge scheme is a cookie scheme with that login path; with none, a host whose
    // authentication names no sign-in page.
    private static RaskTestHost CreateHost(string? loginPath, string? signInPath = null) =>
        RaskTestHost.Create<FollowApp>(
            services =>
            {
                if (loginPath is not null)
                {
                    services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                        .AddCookie(o => o.LoginPath = loginPath);
                }

                services.AddSingleton<Directory>();
                services.AddSingleton<SessionStaysItsUsersTests.Ledger>();
                services.AddSingleton<SessionStaysItsUsersTests.Ticker>();
                services.AddSingleton<ISessionRevalidator, DirectoryRevalidator>();
            },
            app => app.Use(StampUserAsync),
            pathBase: "/uj",
            configureServer: o => o.SignInPath = signInPath,
            diffMode: Rask.Core.Live.LiveDiffMode.DisabledFull);

    private static Task StampUserAsync(HttpContext ctx, RequestDelegate next)
    {
        if (ctx.Request.Headers.TryGetValue(UserHeader, out var name) && !string.IsNullOrEmpty(name))
        {
            ctx.User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, name!), new Claim(ClaimTypes.Name, name!)], "Test"));
        }

        return next(ctx);
    }

    private static async Task<(string SessionId, string Save)> OpenAsync(RaskTestHost host, string url, string user = "alice")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add(UserHeader, user);
        using var response = await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
        var html = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        var save = Regex.Match(html, "<button[^>]*data-rask-on-click=\"(h\\d+)\"[^>]*>save").Groups[1].Value;

        Assert.NotEmpty(save);
        return (MarkupAssert.SessionId(html), save);
    }

    private static async Task<WebSocket> AttachAsync(RaskTestHost host, string sessionId, string user = "alice")
    {
        var session = host.Store.Peek(sessionId)!;
        var settled = session.AttachesSettled;
        host.WebSockets.ConfigureRequest = request => request.Headers[UserHeader] = user;
        var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, TestContext.Current.CancellationToken);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);
        await WaitFor.True(() => session.AttachesSettled > settled, "the attach has asked about its user");
        await session.LastHandlerTask;
        return ws;
    }

    private static async Task<HttpResponseMessage> ReloadAfterTheSignInEndedAsync(RaskTestHost host, string url)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Add("Cookie", "rask-ended=%2Fuj");
        return await host.Http.SendAsync(request, TestContext.Current.CancellationToken);
    }

    private static bool IsLocation(string frame) => frame.StartsWith("{\"type\":\"location\"", StringComparison.Ordinal);

    // A page load of an address used as written, replacing the page the reader is on.
    private static void AssertLeavesFor(string frame, string url)
    {
        using var doc = JsonDocument.Parse(frame);
        var root = doc.RootElement;
        Assert.Equal(url, root.GetProperty("url").GetString());
        Assert.True(root.GetProperty("replace").GetBoolean());
        Assert.True(root.GetProperty("outside").GetBoolean());
    }

    // The app's user store, as far as these tests need it: whether the sign-in has ended.
    private sealed class Directory
    {
        public volatile bool SignedOut;
    }

    private sealed class DirectoryRevalidator(Directory directory) : ISessionRevalidator
    {
        public ValueTask<ClaimsPrincipal?> Revalidate(ClaimsPrincipal principal, CancellationToken cancellationToken = default) =>
            new(directory.SignedOut ? null : principal);
    }
}
