using Rask.Testing;

namespace Rask.Dashboard.Tests;

/// <summary>The one button at the end of a queue's row, and what it offers.</summary>
internal static class QueueRow
{
    public const string Actions = "tbody [aria-haspopup=\"menu\"]";

    /// <summary>Opens the row's menu and reads it; a row with nothing to offer would fail here, so "no Stop" says something.</summary>
    public static async Task<List<string>> OfferedAsync(Rendered page)
    {
        await page.On(Actions).Click();
        var offered = page.FindAll("tbody [role=\"menuitem\"]").Select(item => item.TextContent.Trim()).ToList();
        Assert.Contains("Details", offered);
        return offered;
    }
}
