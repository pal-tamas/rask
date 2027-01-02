using System.Diagnostics;
using Microsoft.Playwright;

namespace Rask.Testing.Playwright.Tests;

/// <summary>
///     <c>page.Submit()</c> over Rask.Testing.Fixture.App's <c>/submit/{how}</c> in Chromium: it returns once the save's answer
///     is on the page, whichever way the save ended — a line redrawn and nothing else, another page, the dialog closed, a
///     field refused, a toast, a handler that threw, a file sent first — and never waits out the site's patience.
/// </summary>
public sealed class SubmitTests(RaskSite<Program> site) : IClassFixture<RaskSite<Program>>
{
    // Well under the site's patience (a minute): a submit that waited for an end that never came took all of it.
    private static readonly TimeSpan Quick = TimeSpan.FromSeconds(5);

    [Fact]
    public async Task A_save_that_only_redraws_a_line_returns_once_the_line_is_drawn()
    {
        await using var journey = await site.Journey(nameof(SubmitTests) + "Said");
        var page = journey.Page;
        var took = TimeSpan.Zero;
        await journey.Step("opens the form", () => Open(page, "said"));
        await journey.Step("fills it", () => page.Fill(("Text", "Ann")));

        await journey.Step("saves it", async () => took = await Timed(page.Submit));

        Assert.True(took < Quick, $"Submit took {took}");
        Assert.Equal("Saved Ann.", await page.Locator("#said").TextContentAsync());
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_save_that_moves_to_another_page_returns_on_that_page()
    {
        await using var journey = await site.Journey(nameof(SubmitTests) + "Moves");
        var page = journey.Page;
        var took = TimeSpan.Zero;
        await journey.Step("opens the form", () => Open(page, "moves"));

        await journey.Step("saves it", async () => took = await Timed(page.Submit));

        Assert.True(took < Quick, $"Submit took {took}");
        Assert.Equal("/", new Uri(page.Url).AbsolutePath);
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_save_in_a_dialog_that_closes_it_returns_with_the_dialog_gone()
    {
        await using var journey = await site.Journey(nameof(SubmitTests) + "Closes");
        var page = journey.Page;
        var took = TimeSpan.Zero;
        await journey.Step("opens the form in its dialog", () => Open(page, "closes"));
        await journey.Step("fills it", () => page.Fill(("Text", "Bob")));

        await journey.Step("saves it", async () => took = await Timed(page.Submit));

        Assert.True(took < Quick, $"Submit took {took}");
        Assert.Equal(0, await page.Locator("dialog[open]").CountAsync());
        Assert.Equal("Saved Bob.", await page.Locator("#said").TextContentAsync());
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_save_a_field_refuses_returns_with_the_fields_message_shown()
    {
        await using var journey = await site.Journey(nameof(SubmitTests) + "Refused");
        var page = journey.Page;
        var took = TimeSpan.Zero;
        IReadOnlyList<string> refused = [];
        await journey.Step("opens the form", () => Open(page, "refused"));

        await journey.Step("saves it empty", async () =>
        {
            took = await Timed(page.Submit);
            refused = await page.FormErrors();
        });

        Assert.True(took < Quick, $"Submit took {took}");
        Assert.Equal(["Fill this in."], refused);
        Assert.Equal("", await page.Locator("#said").TextContentAsync());
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_save_that_says_so_in_a_toast_returns_with_the_toast_shown()
    {
        await using var journey = await site.Journey(nameof(SubmitTests) + "Toast");
        var page = journey.Page;
        var took = TimeSpan.Zero;
        await journey.Step("opens the form", () => Open(page, "toast"));
        await journey.Step("fills it", () => page.Fill(("Text", "Cy")));

        await journey.Step("saves it", async () => took = await Timed(page.Submit));

        Assert.True(took < Quick, $"Submit took {took}");
        Assert.True(await page.Locator("[data-slot=toast]").Filter(new() { HasText = "Saved Cy." }).First.IsVisibleAsync());
        Assert.Empty(journey.Problems);
    }

    [Fact]
    public async Task A_save_whose_handler_throws_returns_with_the_failure_shown()
    {
        await using var journey = await site.Journey(nameof(SubmitTests) + "Fails");
        var page = journey.Page;
        var took = TimeSpan.Zero;
        await journey.Step("opens the form", () => Open(page, "fails"));
        await journey.Step("fills it", () => page.Fill(("Text", "Di")));

        // What the page logs of the failure is the failure under test.
        await journey.Step("saves it", async () => took = await Timed(page.Submit), _ => true);

        Assert.True(took < Quick, $"Submit took {took}");
        Assert.True(await page.Locator("[data-slot=toast], [role=alert]").Filter(new() { HasText = "save failed" }).First.IsVisibleAsync());
        Assert.Equal("Di", await page.Locator("input[name=Text]").InputValueAsync());
        Assert.Equal("", await page.Locator("#said").TextContentAsync());
    }

    [Fact]
    public async Task A_save_that_sends_a_slow_file_first_returns_once_the_save_is_on_the_page()
    {
        await using var journey = await site.Journey(nameof(SubmitTests) + "Uploads");
        var page = journey.Page;
        await journey.Step("opens the form", () => Open(page, "uploads"));
        await journey.Step("fills it and picks a file sent at 100 kB a second", async () =>
        {
            await page.Fill(("Text", "Ed"));
            await page.Locator("input[name=paper]").SetInputFilesAsync(
                new FilePayload { Name = "paper.bin", MimeType = "application/octet-stream", Buffer = new byte[200_000] });
            var cdp = await page.Context.NewCDPSessionAsync(page);
            await cdp.SendAsync("Network.enable");
            await cdp.SendAsync("Network.emulateNetworkConditions", new Dictionary<string, object>
            {
                ["offline"] = false,
                ["latency"] = 0,
                ["downloadThroughput"] = -1,
                ["uploadThroughput"] = 100_000,
            });
        });

        await journey.Step("saves it", page.Submit);

        Assert.Equal("Saved Ed.", await page.Locator("#said").TextContentAsync());
        Assert.Empty(journey.Problems);
    }

    private static async Task Open(IPage page, string how)
    {
        await page.GotoAsync(global::Rask.Testing.Fixture.App.Routes.SubmitPage(how));
        await page.Settled();
    }

    private static async Task<TimeSpan> Timed(Func<Task> act)
    {
        var watch = Stopwatch.StartNew();
        await act();
        return watch.Elapsed;
    }
}
