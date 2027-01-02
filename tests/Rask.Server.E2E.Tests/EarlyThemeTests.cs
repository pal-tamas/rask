using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A script in the head writes the reader's theme on <c>html</c> before the first paint, and so before Rask's scripts. A deploy takes the session, the
///     page is drawn anew, and the theme is still there.
/// </summary>
public sealed class EarlyThemeTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task A_theme_the_apps_own_script_wrote_outlives_a_session_that_is_gone()
    {
        await using var host = await LiveServerHost.StartAsync<ThemedApp>(blockWebSockets: false);
        await using var context = await playwright.Browser.NewContextAsync();
        var page = await context.NewPageAsync();
        await page.GotoAsync(host.BaseUrl + "/");
        await page.Locator("#count").ClickAsync();
        await Expect(page.Locator("#count")).ToHaveTextAsync("1");
        var html = page.Locator("html");
        await Expect(html).ToHaveAttributeAsync("data-theme", "night");
        var first = (await page.GetAttributeAsync("[data-rask-root]", "data-rask-root"))!;

        var store = host.Services.GetRequiredService<LiveSessionStore>();
        var closing = store.Peek(first)!.CloseForShutdownAsync(TestContext.Current.CancellationToken);
        await store.RemoveAsync(first);
        await closing;

        await page.WaitForFunctionAsync(
            "first => document.querySelector('[data-rask-root]').getAttribute('data-rask-root') !== first && document.body.inert === false", first);
        await Expect(html).ToHaveAttributeAsync("data-theme", "night");
    }
}

public sealed partial class ThemedApp : Component
{
    private int _count;

    protected override Component? HeadAssets =>
    [
        Markup.Title["themed"],
        Markup.Script[Markup.Raw.Value("document.documentElement.setAttribute('data-theme', 'night')")],
    ];

    protected override Component? Render() => Markup.Button.Id("count").OnClick(() => _count++)[_count];
}
