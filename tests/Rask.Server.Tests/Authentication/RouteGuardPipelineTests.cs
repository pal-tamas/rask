using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core;
using Rask.Core.Authentication;
using Rask.Core.Routing;
using Rask.Server.Authentication;
using Rask.Server.Tests.Infrastructure;
using Rask.Server.Tests.WebSockets;

#pragma warning disable RASK014 // test-defined Component subclasses have no generated chain entries

namespace Rask.Server.Tests.Authentication;

// End-to-end coverage of every route-guard outcome through the real Rask HTTP pipeline
// (middleware → cookie auth → RouteAuthorizationGuard → challenge/forbid), plus the cookie
// established via the genuine sign-in redeem handshake. In the route-registry collection: the not-found
// cases replace this assembly's routes, which every other test here reads.
[Collection(MountNavigationTests.Name)]
public class RouteGuardPipelineTests
{
    [Fact]
    public async Task An_anonymous_visitor_gets_a_public_page_with_200()
    {
        using var host = CreateHost();

        var resp = await host.Http.GetAsync("/e2e/public", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("public-content", await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task An_anonymous_visitor_to_a_protected_page_is_challenged_to_login()
    {
        using var host = CreateHost();

        var resp = await host.Http.GetAsync("/e2e/members", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        Assert.Equal("/login", resp.Headers.Location!.AbsolutePath);
        Assert.Contains("ReturnUrl", resp.Headers.Location!.Query);
    }

    [Fact]
    public async Task An_anonymous_visitor_to_an_admin_page_is_challenged_to_login()
    {
        using var host = CreateHost();

        var resp = await host.Http.GetAsync("/e2e/admin", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        Assert.Equal("/login", resp.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task A_signed_in_user_gets_a_protected_page_with_200_and_their_name()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "alice");

        var resp = await GetWithCookieAsync(host, "/e2e/members", cookie);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("members-content", body);
        Assert.Contains("alice", body); // SessionUserProvider seeded from the cookie principal
    }

    [Fact]
    public async Task A_signed_in_non_admin_is_forbidden_from_an_admin_page()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "alice", "user");

        var resp = await GetWithCookieAsync(host, "/e2e/admin", cookie);

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("You do not have permission to view this page.", body);
        Assert.DoesNotContain("admin-content", body);
    }

    // A browser has the page before it is read (FirstAnswerTests), and never the page of somebody else: who may open it is settled first.
    [Theory]
    [InlineData(false, HttpStatusCode.Found)]
    [InlineData(true, HttpStatusCode.Forbidden)]
    public async Task A_browser_is_sent_nothing_of_a_slow_page_its_reader_may_not_open(bool signedIn, HttpStatusCode status)
    {
        using var host = CreateHost();
        var cookie = signedIn ? await SignInAsync(host, "alice", "user") : "";

        var resp = await GetWithCookieAsync(host, "/e2e/slow-admin", cookie, asABrowser: true);

        Assert.Equal(status, resp.StatusCode);
        Assert.DoesNotContain("slow-admin-content", await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Forbidden)]
    public async Task A_browser_waits_for_who_may_open_a_page_however_long_that_takes(bool may, HttpStatusCode status)
    {
        var asked = new AskedElsewhere();
        using var host = CreateHost(asked);
        var cookie = await SignInAsync(host, "alice", "user");

        var answer = GetWithCookieAsync(host, "/e2e/asked", cookie, asABrowser: true);
        await Task.WhenAny(answer, Task.Delay(TimeSpan.FromSeconds(1.5), TestContext.Current.CancellationToken));
        var waited = !answer.IsCompleted;
        asked.Answer.SetResult(may);
        var resp = await answer;

        Assert.True(waited, "It was answered before it was settled who may open it.");
        Assert.Equal(status, resp.StatusCode);
        Assert.Equal(may, (await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Contains("asked-content", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_forbidden_page_says_so_inside_its_layout()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "alice", "user");

        var resp = await GetWithCookieAsync(host, "/e2e/vault/keys", cookie);

        Assert.Equal(HttpStatusCode.Forbidden, resp.StatusCode);
        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Matches(@"<div id=""vault"">.*You do not have permission to view this page\..*</div>", body);
        Assert.DoesNotContain("vault-keys", body);
    }

    // The scheme's AccessDeniedPath is for an endpoint that is no page: a page answers for itself, however it is opened.
    [Fact]
    public async Task A_forbidden_page_opened_from_another_page_keeps_its_address_and_says_so_inside_its_layout()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "alice", "user");
        var opened = await GetWithCookieAsync(host, "/e2e/public", cookie);
        var sessionId = MarkupAssert.SessionId(await opened.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        host.WebSockets.ConfigureRequest = request => request.Headers.Cookie = cookie;
        using var ws = await host.WebSockets.ConnectAsync(host.WebSocketUri, TestContext.Current.CancellationToken);
        await ws.SendJsonAsync(new { type = "hello", session = sessionId }, TestContext.Current.CancellationToken);
        await ws.AttachedAsync(host, sessionId);

        await ws.SendJsonAsync(new { type = "navigate", path = "/e2e/vault/keys" }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(static f => LiveFrames.HistoryUrl(f) is not null, "the frame that moves the address");

        Assert.Equal("/e2e/vault/keys", LiveFrames.HistoryUrl(frame));
        Assert.Contains("You do not have permission to view this page.", LiveFrames.Decoded(frame), StringComparison.Ordinal);
        Assert.DoesNotContain("vault-keys", frame, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_anonymous_visitor_to_a_forbidden_layouts_page_is_still_sent_to_sign_in()
    {
        using var host = CreateHost();

        var resp = await host.Http.GetAsync("/e2e/vault/keys", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        Assert.Equal("/login", resp.Headers.Location!.AbsolutePath);
    }

    [Fact]
    public async Task An_admin_gets_an_admin_page_with_200()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "root", "admin");

        var resp = await GetWithCookieAsync(host, "/e2e/admin", cookie);

        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("admin-content", await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Signing_out_clears_the_cookie_and_loses_access()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "alice");

        Assert.Equal(HttpStatusCode.OK, (await GetWithCookieAsync(host, "/e2e/members", cookie)).StatusCode);

        var cleared = await SignOutAsync(host); // ctx.SignOutAsync emits an emptied cookie
        var resp = await GetWithCookieAsync(host, "/e2e/members", cleared);

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode); // back to the challenge
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_layout_that_withholds_its_outlet_keeps_the_page_from_being_constructed_or_mounted(bool signedIn)
    {
        using var host = CreateHost();
        var cookie = signedIn ? await SignInAsync(host, "alice", "user") : "";
        var constructed = Volatile.Read(ref E2EGatedPage.Constructed);
        var mounted = Volatile.Read(ref E2EGatedPage.Mounted);

        var resp = await GetWithCookieAsync(host, "/e2e/gated/secret", cookie);

        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("admins only", body, StringComparison.Ordinal);
        Assert.DoesNotContain("secret-content", body, StringComparison.Ordinal);
        Assert.Equal(constructed, Volatile.Read(ref E2EGatedPage.Constructed));
        Assert.Equal(mounted, Volatile.Read(ref E2EGatedPage.Mounted));
    }

    [Fact]
    public async Task A_layout_that_places_its_outlet_for_an_admin_shows_the_page()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "root", "admin");

        var resp = await GetWithCookieAsync(host, "/e2e/gated/secret", cookie);

        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Contains("secret-content", body, StringComparison.Ordinal);
        Assert.DoesNotContain("admins only", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_anonymous_visitor_to_a_page_under_a_guarded_layout_never_constructs_the_page()
    {
        using var host = CreateHost();
        var before = Volatile.Read(ref E2EVaultPage.Constructed);

        var resp = await host.Http.GetAsync("/e2e/vault/mine", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        Assert.Equal("/login", resp.Headers.Location!.AbsolutePath);
        Assert.Equal(before, Volatile.Read(ref E2EVaultPage.Constructed));
    }

    [Fact]
    public async Task A_page_under_a_guarded_layout_mounts_as_the_signed_in_user()
    {
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "alice");

        var resp = await GetWithCookieAsync(host, "/e2e/vault/mine", cookie);

        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Contains("<span id=\"vault-crumb\">vault of alice</span>", body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_anonymous_visitor_to_a_path_that_falls_to_a_not_found_page_under_a_guarded_layout_is_sent_to_sign_in()
    {
        using var routes = RouteTable.Isolate(withTheProcess: true);
        PutTheNotFoundPageUnderAGuardedLayout(routes);
        using var host = CreateHost();

        var resp = await host.Http.GetAsync("/no-such-page", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        Assert.Equal("/login", resp.Headers.Location!.AbsolutePath);
        Assert.Contains("ReturnUrl", resp.Headers.Location!.Query);
    }

    [Fact]
    public async Task A_signed_in_visitor_to_a_path_that_falls_to_a_not_found_page_under_a_guarded_layout_gets_it_with_404()
    {
        using var routes = RouteTable.Isolate(withTheProcess: true);
        PutTheNotFoundPageUnderAGuardedLayout(routes);
        using var host = CreateHost();
        var cookie = await SignInAsync(host, "alice");

        var resp = await GetWithCookieAsync(host, "/no-such-page", cookie);

        var body = await resp.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, resp.StatusCode);
        Assert.Matches(@"<div id=""locked"">.*locked-not-found.*</div>", body);
    }

    [Fact]
    public async Task A_sign_in_page_challenged_again_and_again_keeps_the_same_address_instead_of_growing_until_431()
    {
        using var routes = RouteTable.Isolate(withTheProcess: true);
        PutTheNotFoundPageUnderAGuardedLayout(routes); // /login itself falls to the guarded not-found page
        using var host = CreateHost();
        var first = (await host.Http.GetAsync("/orders?tab=2", TestContext.Current.CancellationToken)).Headers.Location!;

        var location = first;
        for (var i = 0; i < 5; i++)
        {
            location = (await host.Http.GetAsync(location, TestContext.Current.CancellationToken)).Headers.Location!;
        }

        Assert.Equal("/login?ReturnUrl=%2Forders%3Ftab%3D2", first.PathAndQuery);
        Assert.Equal(first.PathAndQuery, location.PathAndQuery);
    }

    [Fact]
    public async Task A_challenge_of_an_address_past_the_cap_sends_the_reader_back_to_the_root()
    {
        using var host = CreateHost();
        var path = "/e2e/members?q=" + new string('a', LocalUrl.MaxLength);

        var resp = await host.Http.GetAsync(path, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.Found, resp.StatusCode);
        Assert.Equal("/login?ReturnUrl=%2F", resp.Headers.Location!.PathAndQuery);
    }

    // This assembly's routes as an app whose [NotFound] page sits under its [Authorize] root layout, registered the
    // way the generator registers a [NotFound] one: under the reserved fallback template, parented by its layout.
    private static void PutTheNotFoundPageUnderAGuardedLayout(RouteTable routes) =>
        routes.Replace(typeof(__RaskRoutesRegistry), [
            new RouteRegistration(typeof(LockedLayout), "/", null),
            new RouteRegistration(typeof(LockedNotFoundPage), RouteRegistry.DefaultFallbackTemplate, typeof(LockedLayout)),
        ]);

    [Authorize]
    private sealed class LockedLayout : Component
    {
        protected override Component? Render() => Div.Id("locked")[Outlet];
    }

    private sealed class LockedNotFoundPage : Component
    {
        protected override Component? Render() => P["locked-not-found"];
    }

    private static async Task<string> SignInAsync(RaskTestHost host, string name, params string[] roles)
    {
        var store = host.Server.Services.GetRequiredService<IAuthTicketStore>();
        var claims = new List<Claim> { new(ClaimTypes.Name, name), new(ClaimTypes.NameIdentifier, name) };
        foreach (var r in roles)
        {
            claims.Add(new Claim(ClaimTypes.Role, r));
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestCookie"));
        var ticket = store.Issue(AuthAction.SignIn, principal, "TestCookie", "sess");
        var resp = await host.Http.PostAsJsonAsync("/_rask/auth/redeem", new { ticket, session = "sess" });
        return CookieFrom(resp);
    }

    private static async Task<string> SignOutAsync(RaskTestHost host)
    {
        var store = host.Server.Services.GetRequiredService<IAuthTicketStore>();
        var ticket = store.Issue(AuthAction.SignOut, null, "TestCookie", "sess");
        var resp = await host.Http.PostAsJsonAsync("/_rask/auth/redeem", new { ticket, session = "sess" });
        return CookieFrom(resp);
    }

    private static string CookieFrom(HttpResponseMessage resp) =>
        resp.Headers.TryGetValues("Set-Cookie", out var values) ? values.First().Split(';')[0] : "";

    private static Task<HttpResponseMessage> GetWithCookieAsync(RaskTestHost host, string path, string cookie, bool asABrowser = false)
    {
        var req = new HttpRequestMessage(HttpMethod.Get, path);
        if (asABrowser)
        {
            req.Headers.Add("Sec-Fetch-Mode", "navigate");
        }

        if (!string.IsNullOrEmpty(cookie))
        {
            req.Headers.Add("Cookie", cookie);
        }

        return host.Http.SendAsync(req);
    }

    private static RaskTestHost CreateHost(AskedElsewhere? asked = null) =>
        RaskTestHost.Create<RouteGuardTestApp>(
            services =>
            {
                services.AddAuthentication("TestCookie").AddCookie("TestCookie", o =>
                {
                    o.Cookie.Name = "TestCookie";
                    o.LoginPath = "/login";
                    o.AccessDeniedPath = "/forbidden";
                });
                asked ??= new AskedElsewhere();
                services.AddSingleton<IAuthorizationHandler>(asked);
                services.AddAuthorization(o => o.AddPolicy(AskedElsewhere.Policy, policy => policy.AddRequirements(asked)));
            },
            app =>
            {
                app.UseAuthentication();
                app.UseAuthorization();
            });
}
