using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Rask.Core.Routing;
using Rask.Server.Tests.Infrastructure;

namespace Rask.Server.Tests.Authentication;

// The sign-in page the authentication names, wherever it is: what a first request is redirected to, an open page goes to
// as well — a page of the app's own in place, the host site's as a page load.
public sealed partial class SignInOutsideTheAppTests
{
    private const string Nobody = "";

    [Fact]
    public async Task A_visitor_who_opens_a_protected_page_from_an_open_one_is_shown_the_sign_in_page_the_scheme_names()
    {
        MoveTheSignInPageTo("/signin");
        using var host = CreateHost(loginPath: "/signin");
        var page = await OpenAsync(host, "/uj/open", Nobody);
        using var ws = await AttachAsync(host, page.SessionId, Nobody);

        await ws.SendJsonAsync(new { type = "navigate", path = "/kept", query = "?tab=2" }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(static f => LiveFrames.HistoryUrl(f) is not null, "the frame that moves the address");

        Assert.Equal("/signin?returnUrl=%2Fkept%3Ftab%3D2", LiveFrames.HistoryUrl(frame));
        Assert.Contains("sign in here", frame, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_page_whose_sign_in_ended_shows_the_sign_in_page_the_scheme_names_in_place()
    {
        MoveTheSignInPageTo("/signin");
        using var host = CreateHost(loginPath: "/signin");
        var page = await OpenAsync(host, "/uj/open");
        using var ws = await AttachAsync(host, page.SessionId);
        host.Services.GetRequiredService<Directory>().SignedOut = true;

        await ws.SendJsonAsync(new { id = page.Save }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(static f => LiveFrames.HistoryUrl(f) is not null || IsLocation(f), "where the reader is sent");

        Assert.Equal("/signin?returnUrl=%2Fopen", LiveFrames.HistoryUrl(frame));
    }

    [Fact]
    public async Task A_visitor_who_opens_a_protected_page_from_an_open_one_loads_the_host_s_sign_in_page()
    {
        HideTheSignInPage();
        using var host = CreateHost(loginPath: "/account/signin");
        var page = await OpenAsync(host, "/uj/open", Nobody);
        using var ws = await AttachAsync(host, page.SessionId, Nobody);

        await ws.SendJsonAsync(new { type = "navigate", path = "/kept" }, TestContext.Current.CancellationToken);
        var frame = await ws.ReceiveUntilAsync(static f => LiveFrames.HistoryUrl(f) is not null || IsLocation(f), "where the reader is sent");

        AssertLeavesFor(frame, "/account/signin?ReturnUrl=%2Fuj%2Fkept");
    }

    [Theory]
    [InlineData("/signin")]
    [InlineData("/uj/signin")] // as a mounted app names it for the first request, whose redirect knows no path base
    public async Task A_tab_that_lost_its_user_reloads_into_the_sign_in_page_the_scheme_names(string loginPath)
    {
        MoveTheSignInPageTo("/signin");
        using var host = CreateHost(loginPath);

        using var response = await ReloadAfterTheSignInEndedAsync(host, "/uj/open?tab=2");

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/uj/signin?returnUrl=%2Fopen%3Ftab%3D2", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task A_tab_that_lost_its_user_on_the_sign_in_page_the_scheme_names_stays_there()
    {
        MoveTheSignInPageTo("/signin");
        using var host = CreateHost(loginPath: "/signin");

        using var response = await ReloadAfterTheSignInEndedAsync(host, "/uj/signin?returnUrl=%2Fopen");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    // This assembly's sign-in page at another address, with nothing at /login.
    private void MoveTheSignInPageTo(string path) =>
        _routes.Replace(typeof(__RaskRoutesRegistry), [
            new RouteRegistration(typeof(FollowOpenPage), "/open", null),
            new RouteRegistration(typeof(FollowKeptPage), "/kept", null),
            new RouteRegistration(typeof(FollowLoginPage), path, null),
        ]);
}
