using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Rask.Server.Tests.App;

namespace Rask.Server.Tests.SignOut;

/// <summary>
///     The frame's sign-out as the server sees it: one plain form POST from the page, echoing the page cookie in its
///     <c>rask-page</c> field (rask-post.ts), is let through the own-page check and the app's endpoint signs out and
///     redirects — and a POST without the echo, or from another site, is not.
/// </summary>
/// <remarks>
///     The check is Rask.Server's copy of the shared <c>OwnPage</c>, reached by reflection: Rask.Auth and
///     Rask.Spa.Hosting compile the same internal type, so a test that names it would not know which it meant.
/// </remarks>
public sealed class FormPostSignOutTests
{
    private const string SignedIn = "signed-in";

    private static readonly Func<HttpRequest, Task<bool>> AllowsPost = (Func<HttpRequest, Task<bool>>)typeof(RaskEndpointExtensions).Assembly
        .GetType("Rask.Hosting.Shared.OwnPage", throwOnError: true)!
        .GetMethod("AllowsPostAsync", BindingFlags.Static | BindingFlags.NonPublic)!
        .CreateDelegate(typeof(Func<HttpRequest, Task<bool>>));

    [Fact]
    public async Task One_form_post_with_the_page_proof_signs_out_and_redirects()
    {
        await using var app = await Host();
        var proof = await PageCookieAsync(app);

        using var response = await PostAsync(app, proof, field: proof);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/signed-out", response.Headers.Location?.OriginalString);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie => cookie.StartsWith(SignedIn + "=;", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_form_post_without_the_echo_or_with_another_value_signs_no_one_out()
    {
        await using var app = await Host();
        var proof = await PageCookieAsync(app);

        using var missing = await PostAsync(app, proof, field: null);
        using var forged = await PostAsync(app, proof, field: "guessed");

        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, forged.StatusCode);
        Assert.False(missing.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task A_form_post_another_site_made_signs_no_one_out_even_with_the_echo()
    {
        await using var app = await Host();
        var proof = await PageCookieAsync(app);

        using var crossSite = await PostAsync(app, proof, field: proof, request => request.Headers.Add("Sec-Fetch-Site", "cross-site"));
        using var otherOrigin = await PostAsync(app, proof, field: proof, request => request.Headers.Add("Origin", "https://evil.test"));

        Assert.Equal(HttpStatusCode.NotFound, crossSite.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, otherOrigin.StatusCode);
    }

    // The page cookie a page load hands the browser: what the page's script echoes.
    private static async Task<string> PageCookieAsync(WebApplication app)
    {
        using var page = await app.GetTestClient().GetAsync("/", TestContext.Current.CancellationToken);
        var cookie = page.Headers.GetValues("Set-Cookie").Single(value => value.StartsWith("rask-page=", StringComparison.Ordinal));
        return cookie["rask-page=".Length..cookie.IndexOf(';', StringComparison.Ordinal)];
    }

    // The plain form the frame's row submits: the browser's own POST, its cookies, and the proof in a field.
    private static Task<HttpResponseMessage> PostAsync(
        WebApplication app, string cookie, string? field, Action<HttpRequestMessage>? from = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/sign-out")
        {
            Content = new FormUrlEncodedContent(field is null ? [] : [new("rask-page", field)]),
        };
        request.Headers.Add("Cookie", $"rask-page={cookie}; {SignedIn}=ada");
        request.Headers.Add("Sec-Fetch-Site", "same-origin");
        from?.Invoke(request);
        return app.GetTestClient().SendAsync(request, TestContext.Current.CancellationToken);
    }

    // The app's own sign-out endpoint, as TA maps its /kilepes, behind the own-page check.
    private static async Task<WebApplication> Host()
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddRask();
        var app = builder.Build();
        app.MapPost("/sign-out", async context =>
        {
            if (!await AllowsPost(context.Request))
            {
                context.Response.StatusCode = StatusCodes.Status404NotFound;
                return;
            }

            context.Response.Cookies.Delete(SignedIn);
            context.Response.Redirect("/signed-out");
        });
        app.MapRask<MinimalApp>();
        await app.StartAsync(TestContext.Current.CancellationToken);
        return app;
    }
}
