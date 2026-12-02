using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Rask.Site.E2E.Tests.Infrastructure;

/// <summary>The check every kit page's journey opens with: each example is on screen with a real size.</summary>
internal static class RealSize
{
    /// <summary>
    ///     Each <c>data-testid</c> in <paramref name="testids" /> (separated by <c>|</c>) is visible and has a height and a
    ///     width. A component whose classes reached no stylesheet still renders and passes every markup assertion — it is
    ///     simply a box of zero height; this is the check that catches it.
    /// </summary>
    public static async Task EveryExampleAsync(IPage page, string testids)
    {
        foreach (var id in testids.Split('|'))
        {
            var node = page.Locator($"[data-testid='{id}']");
            await Expect(node).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = 15_000 });

            var box = await node.BoundingBoxAsync();
            Assert.NotNull(box);
            Assert.True(box!.Height > 0, $"{id} rendered with zero height, which is what an unstyled kit component looks like.");
            Assert.True(box.Width > 0, $"{id} rendered with zero width.");
        }
    }
}
