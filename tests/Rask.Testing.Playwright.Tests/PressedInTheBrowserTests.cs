using Rask.Testing.Fixture.App;

namespace Rask.Testing.Playwright.Tests;

/// <summary>What a journey presses in the app it started, a process of its own, counts as pressed.</summary>
public sealed class PressedInTheBrowserTests(RaskSite<Program> site) : IClassFixture<RaskSite<Program>>
{
    [Fact]
    public async Task What_a_journey_pressed_and_asked_for_is_not_listed_and_what_it_only_drew_is_drawn()
    {
        var page = await site.SignedOut();
        await page.GotoAsync("/save");
        await page.WaitForRask();
        await page.GetByRole(Microsoft.Playwright.AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await page.GetByText("Saved", new() { Exact = true }).WaitForAsync();
        await page.GotoAsync("/roster");
        await page.WaitForRask();
        await page.Context.APIRequest.GetAsync("/api/auth/me");

        var never = Pressed.Never(typeof(App).Assembly);

        Assert.DoesNotContain(never, static line => line.Contains(" SavePage.", StringComparison.Ordinal));
        // One no journey of this project presses: another's, side by side in this process, is pressed for this one too.
        Assert.Contains(never, static line => line.EndsWith(" RosterPage.CloseStaff", StringComparison.Ordinal));
    }
}
