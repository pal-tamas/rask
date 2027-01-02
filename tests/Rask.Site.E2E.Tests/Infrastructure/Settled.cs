using Microsoft.Playwright;

namespace Rask.Site.E2E.Tests.Infrastructure;

/// <summary>Waits for what the reader sees, and not for a time: a page that is slow to move is a page that has not moved yet.</summary>
internal static class Settled
{
    /// <summary>Waits until the page has scrolled to <paramref name="y" />, which a wheel turn does only after it has returned.</summary>
    public static Task ScrolledToAsync(IPage page, double y) =>
        page.WaitForFunctionAsync("y => Math.abs(window.scrollY - y) <= 2", y, new PageWaitForFunctionOptions { Timeout = 15_000 });

    /// <summary>
    ///     Reads <paramref name="script" /> until two readings, each two frames after the one before, are the same: nothing moves any more. Returns that reading.
    /// </summary>
    public static async Task<string> ReadingAsync(IPage page, string script)
    {
        var last = "";
        for (var i = 0; i < 100; i++)
        {
            await page.EvaluateAsync("() => new Promise(r => requestAnimationFrame(() => requestAnimationFrame(r)))");
            var now = await page.EvaluateAsync<string>(script);
            if (i > 0 && string.Equals(now, last, StringComparison.Ordinal))
            {
                return now;
            }

            last = now;
        }

        throw new TimeoutException($"The page never stood still: {last}");
    }
}
