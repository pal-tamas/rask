using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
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
///     Signing out from a layout laid out of Flux's parts: the profile's dropdown, its "Kijelentkezés" item, one press —
///     no question, no page between — and the reader lands on the sign-in page with the cookie gone, so the page they
///     were on now sends them back to sign in.
/// </summary>
/// <remarks>
///     The item runs the sign-out as an app's does (<c>Ui.DropdownMenuItem.OnClick(() =&gt; User.SignOut())</c>; this app keeps
///     no accounts, so <c>Auth.SignOut</c>): on the Server host the socket cannot write a <c>Set-Cookie</c>, so the browser
///     redeems the sign-out over HTTP and only then goes on. Only a browser proves the halves meet. That Rask.Auth's
///     session row ends at the press is <c>ServerAuthTests</c>.
/// </remarks>
public sealed class ProfileMenuSignOutTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private static readonly LocatorAssertionsToHaveTextOptions Settled = new() { Timeout = 15_000 };
    private static readonly PageAssertionsToHaveURLOptions Arrived = new() { Timeout = 15_000 };

    [Fact]
    public async Task One_press_on_the_profile_menus_sign_out_lands_on_the_sign_in_page_signed_out()
    {
        await using var host = await LiveServerHost.StartAsync<SignOutApp>(
            blockWebSockets: false, cookieSignIn: true, beside: IssuesCookie, services: SignInAtLogin);
        await using var journey = await Journey.StartAsync(playwright.Browser, "server", nameof(ProfileMenuSignOutTests));
        var page = journey.Page;

        await journey.StepAsync("signed in, the layout names the reader at the sidebar's foot", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/token?user=Mara");

            await Expect(page.Locator("#desk")).ToHaveTextAsync("desk of Mara", Settled);
            await Expect(page.Locator("#profile")).ToContainTextAsync("Mara");
        });

        await journey.StepAsync("Kijelentkezés is one press: no question, straight to the sign-in page", async () =>
        {
            await page.Locator("#profile").ClickAsync();
            await page.GetByRole(Microsoft.Playwright.AriaRole.Menuitem, new() { Name = "Kijelentkezés" }).ClickAsync();

            await Expect(page).ToHaveURLAsync(host.BaseUrl + "/login", Arrived);
            await Expect(page.Locator("#sign-in-page")).ToHaveTextAsync("sign in here", Settled);
            Assert.Equal(0, await page.GetByRole(Microsoft.Playwright.AriaRole.Dialog).CountAsync());
            Assert.DoesNotContain(await journey.Context.CookiesAsync(), cookie => cookie.Name.Contains("Cookies", StringComparison.Ordinal));
        });

        await journey.StepAsync("the page the reader was on sends them back to sign in", async () =>
        {
            await page.GotoAsync(host.BaseUrl + "/profile-desk");

            await Expect(page.Locator("#sign-in-page")).ToHaveTextAsync("sign in here", Settled);
            Assert.StartsWith(host.BaseUrl + "/login", page.Url, StringComparison.Ordinal);
        });
    }

    // Where the cookie scheme sends a reader it challenges, as an app's own sign-in does: the bare test host's cookie
    // would send them to ASP.NET's default /Account/Login, which no page here answers.
    private static void SignInAtLogin(IServiceCollection services) =>
        services.Configure<CookieAuthenticationOptions>(LiveServerHost.CookieScheme, o => o.LoginPath = "/login");

    // How the reader comes to be signed in: a plain endpoint of the host writes the cookie and goes to the desk.
    private static void IssuesCookie(WebApplication app) =>
        app.MapGet("/token", async context =>
        {
            var name = context.Request.Query["user"].ToString();
            await context.SignInAsync(
                LiveServerHost.CookieScheme,
                new ClaimsPrincipal(new ClaimsIdentity(
                    [new Claim(ClaimTypes.NameIdentifier, name), new Claim(ClaimTypes.Name, name)], LiveServerHost.CookieScheme)));
            context.Response.Redirect("/profile-desk");
        });
}

public sealed partial class SignOutApp : Component
{
    // The page carries no kit stylesheet, and the sidebar's container is a popover that only that sheet shows: this is all of it the journey needs.
    protected override Component? HeadAssets => [Title["sign out"], Markup.Style[Raw.Value("[data-slot=sidebar-container]:not(:popover-open) { display: block; }")]];

    protected override string? HtmlLang => "hu";

    protected override Component? Render() => Router;
}

/// <summary>The layout of the recipe, cut to what signing out needs: the sidebar's profile and its menu.</summary>
[Route("/profile-desk")]
[Authorize]
public sealed partial class SignOutDeskPage(IUserProvider users) : Component
{
    protected override Component? Render() =>
        Ui.SidebarProvider[
            Ui.Sidebar[
                Ui.SidebarContent[Ui.SidebarGroup[Ui.SidebarMenu[Ui.SidebarMenuItem.Key("desk")[Ui.SidebarMenuButton.Href(Routes.SignOutDeskPage())["Desk"]]]]],
                Ui.SidebarFooter[
                    Ui.SidebarMenu[
                        Ui.SidebarMenuItem[
                            Ui.DropdownMenu[
                                Ui.DropdownMenuTrigger[Ui.SidebarMenuButton.Id("profile")[Span[users.Current.Identity?.Name ?? ""]]],
                                Ui.DropdownMenuContent.Side(Ui.Side.Top).Align(Ui.Align.Start)[
                                    Ui.DropdownMenuItem.Key("sign-out").OnClick(() => Rask.Core.Auth.SignOut("/login"))["Kijelentkezés"]
                                ]
                            ]
                        ]
                    ]
                ]
            ],
            Ui.SidebarInset[P.Id("desk")[$"desk of {users.Current.Identity?.Name}"]]
        ];
}
