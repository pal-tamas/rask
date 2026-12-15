using Microsoft.Playwright;

namespace Rask.Testing.Playwright.Tests;

/// <summary>
///     <c>page.AnimationsDone()</c> (and so <c>AsPhone</c>) in Chromium: it returns once the animations that end have
///     ended, and an animation that never ends fails it within the site's patience, naming what it waited for.
/// </summary>
public sealed class AnimationsDoneTests : IClassFixture<RaskSite<Program>>
{
    private const string Style = "<style>@keyframes slide { to { margin-left: 40px } }</style>";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(3);

    private readonly RaskSite<Program> _site;

    public AnimationsDoneTests(RaskSite<Program> site)
    {
        _site = site;
        _site.Patience = Patience;
    }

    [Fact]
    public async Task A_page_whose_animations_end_settles_when_they_have()
    {
        var page = await Blank($"{Style}<div id=\"box\" style=\"animation: slide 200ms forwards\">box</div>");

        await page.AnimationsDone();

        var running = await page.EvaluateAsync<int>("() => document.getAnimations().filter(a => a.playState === 'running').length");
        Assert.Equal(0, running);
    }

    [Fact]
    public async Task A_page_with_no_animation_settles_at_once()
    {
        var page = await Blank("<p>still</p>");

        await page.AnimationsDone();

        Assert.Equal("still", await page.Locator("p").TextContentAsync());
    }

    [Fact]
    public async Task An_endless_animation_is_not_waited_for()
    {
        var page = await Blank($"{Style}<div style=\"animation: slide 200ms infinite alternate\">pulse</div>");

        await page.AnimationsDone();

        Assert.Equal("pulse", await page.Locator("div").TextContentAsync());
    }

    [Fact]
    public async Task A_phone_screen_settles_with_its_animations()
    {
        var page = await Blank($"{Style}<div style=\"animation: slide 200ms forwards\">box</div>");

        await page.AsPhone();

        Assert.Equal(PageScreens.Phone.Width, page.ViewportSize?.Width);
    }

    [Fact]
    public async Task An_animation_that_never_ends_fails_within_the_patience_and_names_what_it_waited_for()
    {
        var page = await Blank($"{Style}<div id=\"stuck\" style=\"animation: slide 3600s forwards\">stuck</div>");
        var started = DateTime.UtcNow;

        var failure = await Assert.ThrowsAsync<TimeoutException>(page.AnimationsDone);

        Assert.True(DateTime.UtcNow - started < Patience + TimeSpan.FromSeconds(30), "AnimationsDone waited far past the patience");
        Assert.Contains("AnimationsDone", failure.Message, StringComparison.Ordinal);
        Assert.Contains("slide on div", failure.Message, StringComparison.Ordinal);
    }

    private async Task<IPage> Blank(string html)
    {
        var context = await _site.Context();
        var page = await context.NewPageAsync();
        await page.SetContentAsync(html);
        return page;
    }
}
