using System.Collections.Concurrent;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     <c>Ui.AppFrame.SignOut("/sign-out")</c> in a real browser: the profile menu's sign-out row asks once, and its yes
///     POSTs to the app's own endpoint with the page's proof — no page in between, no second button — and the browser
///     follows the endpoint's redirect with the cookie gone.
/// </summary>
/// <remarks>
///     The endpoint is the app's, as TA's and Eszaf's are: it clears its own cookie and redirects. Only a browser proves
///     the halves meet — the runtime's press building the form, the page cookie read and echoed, the browser's own
///     submit and redirect.
/// </remarks>
public sealed class FrameSignOutTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Dialog = "#ui-confirm";
    private const string Yes = Dialog + " [data-rask-confirm-dialog=go]";
    private const string No = Dialog + " [data-rask-confirm-dialog=no]";
    private const string SignedIn = "signed-in";

    [Fact]
    public async Task One_press_on_the_frames_sign_out_and_a_yes_post_to_the_endpoint_and_land_where_it_redirects()
    {
        var posts = new ConcurrentQueue<string>();
        await using var session = await HookSession.OpenAsync<FrameSignOutPage>(
            playwright, beside: app => MapTheAppsSignOut(app, posts), journey: nameof(FrameSignOutTests),
            beforeLoad: page => page.Context.AddCookiesAsync([new Cookie { Name = SignedIn, Value = "ada", Url = "http://127.0.0.1" }]));
        var page = session.Page;

        await session.StepAsync("a no posts nothing and stays signed in", async () =>
        {
            await page.Locator("[data-ui-sidebar-profile]").ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" }).ClickAsync();
            await Expect(page.Locator(Dialog)).ToContainTextAsync("Are you sure you want to sign out?");

            await page.ClickAsync(No);
            await Expect(page.Locator(Dialog)).ToBeHiddenAsync();
            await page.WaitForTimeoutAsync(300);

            Assert.Empty(posts);
            Assert.Equal(session.BaseUrl + "/", page.Url);
            Assert.Contains(await page.Context.CookiesAsync(), cookie => cookie.Name == SignedIn);
        });

        await session.StepAsync("a yes posts once with the page proof and lands on the redirect, signed out", async () =>
        {
            await page.Locator("[data-ui-sidebar-profile]").ClickAsync();
            await page.GetByRole(AriaRole.Menuitem, new() { Name = "Sign out" }).ClickAsync();
            await Expect(page.Locator(Dialog)).ToBeVisibleAsync();

            await page.ClickAsync(Yes);
            await page.WaitForURLAsync(session.BaseUrl + "/signed-out");

            await Expect(page.Locator("body")).ToHaveTextAsync("signed out");
            Assert.Equal(["POST proof=held"], posts);
            Assert.DoesNotContain(await page.Context.CookiesAsync(), cookie => cookie.Name == SignedIn);
        });
    }

    // The app's own sign-out, as TA maps its /kilepes: it takes the POST only with the page's proof, clears its cookie
    // and sends the browser on.
    private static void MapTheAppsSignOut(WebApplication app, ConcurrentQueue<string> posts)
    {
        app.MapPost("/sign-out", async context =>
        {
            var form = await context.Request.ReadFormAsync();
            var proof = form["rask-page"].ToString();
            var cookie = context.Request.Cookies["rask-page"];
            var held = proof.Length > 0 && string.Equals(proof, cookie, StringComparison.Ordinal);
            posts.Enqueue($"{context.Request.Method} proof={(held ? "held" : "missing")}");
            if (!held)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }

            context.Response.Cookies.Delete(SignedIn);
            context.Response.Redirect("/signed-out");
        });
        app.MapGet("/signed-out", () => Results.Text("signed out"));
    }
}

/// <summary>An app's layout on <c>Ui.AppFrame</c> whose sign-out is the app's own endpoint.</summary>
public sealed partial class FrameSignOutPage : Component
{
    protected override Component? HeadAssets => Markup.Title["frame sign-out"];

    protected override Component? Render() =>
        Ui.AppFrame.Brand("PPTA").User("Ada Lovelace").SignOut("/sign-out")[
            Ui.SidebarNav[Ui.SidebarItem.Key("home").Icon(Ui.IconName.Home).Href("/")["Home"]],
            P.Id("page")["Home page"]
        ];
}
