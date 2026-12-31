using System.Text;
using Rask.Site.E2E.Tests.Infrastructure;
using Rask.Wasm.E2E.Tests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace Rask.Wasm.E2E.Tests;

/// <summary><c>Rask.Ui</c> holds every icon of Lucide's, and a trimmed publish keeps the ones the app draws.</summary>
public sealed class TrimmedIconsTests(PlaywrightFixture playwright) : IClassFixture<PlaywrightFixture>
{
    [Fact]
    public void A_trimmed_publish_holds_the_icon_the_app_draws_and_none_of_the_others()
    {
        var framework = Path.Combine(SignInHost.Published, "_framework");
        var kit = new DirectoryInfo(framework).GetFiles("Rask.Ui.*.wasm").MaxBy(static file => file.LastWriteTimeUtc)!;

        var published = File.ReadAllBytes(kit.FullName);

        Assert.True(Holds(published, "ferris-wheel"));
        Assert.All(["accessibility", "volleyball", "zodiac-aries", "washing-machine"], other => Assert.False(Holds(published, other), other));
        // The drawings alone are a megabyte.
        Assert.True(published.Length < 300_000, $"{kit.Name} is {published.Length} bytes");
    }

    [Fact]
    public async Task The_icon_that_was_kept_is_drawn()
    {
        await using var host = await SignInHost.StartAsync();
        await using var journey = await Journey.StartAsync(playwright.Browser, "wasm", nameof(TrimmedIconsTests));

        await journey.StepAsync("the page with the icon", async () =>
        {
            await journey.Page.GotoAsync(host.BaseUrl + "/icon");
            await Expect(journey.Page.Locator("#icon svg.lucide-ferris-wheel path")).Not.ToHaveCountAsync(0, new() { Timeout = 90_000 });
        });
    }

    // A string of an assembly's is UTF-16.
    private static bool Holds(byte[] assembly, string text) => assembly.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;
}
