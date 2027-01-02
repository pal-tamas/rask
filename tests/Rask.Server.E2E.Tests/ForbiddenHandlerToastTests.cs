using Microsoft.AspNetCore.Authorization;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // a small test page; its <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A kit button whose handler carries <c>[Authorize(Roles = "admin")]</c>, clicked in a real browser by someone
///     who is not an admin: a toast says they may not, the row is still there, and the page goes on working.
/// </summary>
/// <remarks>
///     One journey, a step for the handler given as a method group and one for it given as a lambda, each on a page
///     loaded afresh. The frame's toast and its danger tone are <c>GuardedHandlerFramesTests</c>' in
///     <c>Rask.Server.Tests</c>.
/// </remarks>
public sealed class ForbiddenHandlerToastTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_handler_the_user_may_not_run_says_so_in_a_toast_and_changes_nothing()
    {
        await using var session = await HookSession.OpenAsync<GuardedTrailersPage>(
            playwright, environment: "Production", journey: nameof(ForbiddenHandlerToastTests));
        var page = session.Page;

        foreach (var (button, given, fresh) in new[] { ("#by-method-group", "a method group", false), ("#by-lambda", "a lambda", true) })
        {
            await session.StepAsync($"a guarded handler given as {given} says so in a toast and the page goes on", async () =>
            {
                if (fresh)
                {
                    // A page of its own, so the toast seen is this press's.
                    await page.GotoAsync(session.BaseUrl + "/");
                }

                await Expect(page.Locator("li")).ToHaveCountAsync(1);

                await page.ClickAsync(button);

                await Expect(page.Locator("[data-slot=toast]").Filter(new() { HasText = "You do not have permission to do that." })).ToBeVisibleAsync();
                await Expect(page.Locator("li")).ToHaveCountAsync(1);
                await Expect(page.Locator(".rask-error-boundary")).ToHaveCountAsync(0);
                await page.ClickAsync("#count");
                await Expect(page.Locator("#counted")).ToHaveTextAsync("1");
            });
        }
    }
}

/// <summary>A list whose remove only an admin may run, on a page anyone may open.</summary>
public sealed partial class GuardedTrailersPage : Component
{
    private readonly List<string> _plates = ["ABC-123"];
    private int _counted;

    protected override Component? HeadAssets => Markup.Title["a handler the user may not run"];

    protected override Component? Render() => Div[Main[
        Ul[_plates.Select(static plate => (Component)Li.Key(plate)[plate])],
        Ui.Button.Destructive.Id("by-method-group").OnClick(Remove)["Remove"],
        Ui.Button.Destructive.Id("by-lambda").OnClick(() => Remove())["Remove"],
        Ui.Button.Id("count").OnClick(() => _counted++)["Count"],
        Span.Id("counted")[$"{_counted}"]
    ], Ui.Toaster
    ];

    [Authorize(Roles = "admin")]
    private async Task Remove()
    {
        await Task.Delay(1);
        _plates.Clear();
    }
}
