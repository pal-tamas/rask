using Microsoft.Playwright;
using Rask.Core;
using Rask.Server.E2E.Tests.Infrastructure;
using Rask.Site.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

#pragma warning disable RASK019 // small test pages; their <head> is not what is under test

namespace Rask.Server.E2E.Tests;

/// <summary>
///     A <c>NavLink</c> to a section of its own page (<c>/#contact</c>) on a live Server page: the server cannot see
///     the fragment, so the runtime lights the link while its section is the one being read (rask-hooks/nav-spy.ts) —
///     its active class and <c>aria-current</c> — and none above the first section. One journey down the page: the
///     top, a section scrolled to, the bottom, then a link clicked.
/// </summary>
public sealed class NavSpyTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public async Task The_link_of_the_section_being_read_is_lit_as_the_reader_moves_down_the_page()
    {
        await using var session = await HookSession.OpenAsync<NavSpyPage>(playwright, journey: nameof(NavSpyTests));
        var page = session.Page;

        await session.StepAsync("above the first section no section link is lit", async () =>
        {
            await page.WaitForTimeoutAsync(300);

            await Expect(page.Locator("a[aria-current=true]")).ToHaveCountAsync(0);
            await Expect(page.Locator("#to-about")).Not.ToHaveClassAsync(
                new System.Text.RegularExpressions.Regex("lit", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)));
        });

        await session.StepAsync("the link of the section scrolled to is lit and the others are not", async () =>
        {
            await page.EvaluateAsync("() => document.getElementById('services').scrollIntoView()");

            await Expect(page.Locator("#to-services")).ToHaveAttributeAsync("aria-current", "true");
            await Expect(page.Locator("#to-services")).ToHaveClassAsync("link lit");
            await Expect(page.Locator("#to-about")).ToHaveClassAsync("link");
            await Expect(page.Locator("#to-about")).Not.ToHaveAttributeAsync("aria-current", "true");
        });

        await session.StepAsync("at the bottom a short last section is lit", async () =>
        {
            await page.EvaluateAsync("() => window.scrollTo(0, document.documentElement.scrollHeight)");

            await Expect(page.Locator("#to-contact")).ToHaveAttributeAsync("aria-current", "true");
            await Expect(page.Locator("#to-services")).Not.ToHaveAttributeAsync("aria-current", "true");
        });

        await session.StepAsync("clicking a section link lights it", async () =>
        {
            await page.ClickAsync("#to-about");

            await Expect(page.Locator("#to-about")).ToHaveAttributeAsync("aria-current", "true");
        });

        // A section of the page on show is the browser's own fragment move: no in-app navigation writes the entry
        // (rask-clicks.ts), so the server is asked for nothing and the page stays the one it was.
        await session.StepAsync("a section link of the page on show moves within it without navigating", async () =>
        {
            await page.EvaluateAsync("() => addEventListener('hashchange', () => window.__browserMoved = true)");
            await page.ClickAsync("#to-services");

            await Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex(
                "#services$", System.Text.RegularExpressions.RegexOptions.None, TimeSpan.FromSeconds(1)));
            await Expect(page.Locator("#services")).ToBeInViewportAsync();
            await page.WaitForTimeoutAsync(300);
            Assert.True(await page.EvaluateAsync<bool>("() => window.__browserMoved === true")); // an entry Rask writes raises none
        });
    }
}

/// <summary>A fixed header of section links over a hero and three sections, the last one short.</summary>
public sealed partial class NavSpyPage : Component
{
    protected override Component? HeadAssets => Markup.Title["nav spy"];

    protected override string? HtmlLang => "en";

    protected override Component? Render() =>
    [
        Header.Style("position:fixed;top:0;left:0;right:0;background:#fff")[
            NavLink.Id("to-about").Class("link").ActiveClass("lit").Href("/#about")["About"],
            NavLink.Id("to-services").Class("link").ActiveClass("lit").Href("/#services")["Services"],
            NavLink.Id("to-contact").Class("link").ActiveClass("lit").Href("/#contact")["Contact"]
        ],
        Section.Id("hero").Style("height:1200px")["hero"],
        Section.Id("about").Style("height:1200px")["about"],
        Section.Id("services").Style("height:1200px")["services"],
        Section.Id("contact").Style("height:200px")["contact"]
    ];
}
