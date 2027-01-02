using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Playwright;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     The app that reported a whole page a pick, rebuilt from its sources: a sidebar layout, a page that reads
///     what it edits, the editor as its keyed child, a listbox over a table of rows with mixed keyed cells.
///     One journey, signed in once: a step for each page of the app the listbox is picked from.
/// </summary>
[Collection(PathBaseCollection.Name)]
public sealed class ReportedYardFormTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    private const string Trigger = "[data-slot=select-trigger]";

    // The new yard, a stored one, and the page that asks why a yard is in.
    private static readonly string[] Paths = ["yards/new", "yards/7", "why-in"];

    private static ILocator Option(IPage page, string name) =>
        page.Locator("[role=option]").Filter(new() { HasText = name });

    [Fact]
    public async Task Every_pick_in_the_reported_yard_form_is_answered_with_a_diff()
    {
        SocketFrames? frames = null;
        await using var session = await HookSession.OpenAsync<YardApp>(
            playwright, path: "/signin?to=/uj/yard/" + Paths[0], pathBase: "/uj", environment: "Development", cookieSignIn: true, beside: SignsIn,
            journey: nameof(ReportedYardFormTests),
            beforeLoad: opened =>
            {
                frames = SocketFrames.Of(opened);
                return Task.CompletedTask;
            });
        var page = session.Page;
        // The next step's page is loaded over a form the last one typed into: the browser asks before it unloads
        // (beforeunload), and the reader leaves.
        page.Dialog += (_, dialog) => _ = string.Equals(dialog.Type, "beforeunload", StringComparison.Ordinal)
            ? dialog.AcceptAsync()
            : dialog.DismissAsync();

        foreach (var path in Paths)
        {
            await session.StepAsync($"every pick on {path} is answered with a diff", async () =>
            {
                if (!page.Url.EndsWith("/uj/yard/" + path, StringComparison.Ordinal))
                {
                    await page.GotoAsync(session.BaseUrl + "/signin?to=/uj/yard/" + path);
                }

                await Expect(page.Locator("#ready")).ToHaveTextAsync("ready");
                frames!.Clear();

                if (path.StartsWith("yards", StringComparison.Ordinal))
                {
                    await page.GetByLabel("Megnevezés").FillAsync("Keleti");
                    await page.GetByLabel("Méret (L)").FillAsync("600");
                }

                await page.ClickAsync(Trigger);
                await Expect(page.Locator(Trigger)).ToHaveAttributeAsync("aria-expanded", "true");
                await Option(page, "Glock").ClickAsync();
                await Expect(page.Locator(Trigger)).ToHaveTextAsync("Glock");
                await Option(page, "Beretta").ClickAsync();
                await Expect(page.Locator(Trigger)).ToHaveTextAsync("Glock, Beretta");
                await page.Keyboard.PressAsync("Escape");
                await Expect(page.Locator(Trigger)).ToHaveAttributeAsync("aria-expanded", "false");

                Assert.True(
                    frames.FullPages.Count == 0,
                    "A step was answered with the whole document:" + Environment.NewLine + frames.Trace());
            });
        }
    }

    // The older application's sign-in beside the app: a cookie for an administrator, then on to the page asked for.
    private static void SignsIn(WebApplication app) =>
        app.MapGet("/signin", async context =>
        {
            var identity = new ClaimsIdentity([new Claim(ClaimTypes.Name, "Ada"), new Claim(ClaimTypes.Role, "admin")], LiveServerHost.CookieScheme);
            await context.SignInAsync(LiveServerHost.CookieScheme, new ClaimsPrincipal(identity));
            context.Response.Redirect(context.Request.Query["to"].ToString());
        });
}
