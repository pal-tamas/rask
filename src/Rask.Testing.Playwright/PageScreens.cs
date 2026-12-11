using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     A page on a phone and on a wide screen, and what scrolls on it though it need not:
///     <c>await page.AsPhone(); Assert.Empty(await page.ScrollingSideways());</c>.
/// </summary>
/// <remarks>
///     A walk already fails a page wider than a phone (<see cref="RaskSite.Walk" />); these are for what a journey opens on
///     the page — a form in a dialog, a row added — and measures where it comes to rest.
/// </remarks>
public static class PageScreens
{
    // What scrolls sideways (overflow-x auto or scroll, and wider than its box), in the document or in the open dialog.
    private const string Sideways = """
        within => [...document.querySelectorAll(within)]
          .filter(found => ['auto', 'scroll'].includes(getComputedStyle(found).overflowX) && found.scrollWidth > found.clientWidth + 1)
          .map(found => `${found.tagName.toLowerCase()}.${String(found.className).slice(0, 24)} ${found.scrollWidth}>${found.clientWidth}`)
        """;

    // What makes the page wider than the window: the page itself, and, to show where, every box reaching past the window
    // that no scroller (a table's own, a code block's) holds. A scroller that scrolls sideways on purpose is not reported.
    private const string PageSideways = """
        () => {
          const width = document.documentElement.clientWidth;
          if (document.documentElement.scrollWidth <= width + 1) return [];
          const scrolls = found => ['auto', 'scroll', 'hidden', 'clip'].includes(getComputedStyle(found).overflowX);
          const held = found => { for (let up = found.parentElement; up && up !== document.body; up = up.parentElement) if (scrolls(up)) return true; return false; };
          const reaching = [...document.body.querySelectorAll('*')]
            .filter(found => found.getBoundingClientRect().width > 0 && found.getBoundingClientRect().right > width + 1 && !held(found))
            .map(found => `${found.tagName.toLowerCase()}.${String(found.className).slice(0, 24)} ${Math.round(found.getBoundingClientRect().right)}>${width}`);
          return [`page ${document.documentElement.scrollWidth}>${width}`, ...reaching];
        }
        """;

    // A scroll area either way, or a box clipping its own content — but the page and a dialog, which hold what is taller
    // than the window by scrolling down it.
    private const string Needless = """
        () => [...document.querySelectorAll('*')]
          .filter(found => {
            const style = getComputedStyle(found);
            return (['auto', 'scroll'].includes(style.overflowX) && found.scrollWidth > found.clientWidth + 1)
              || (['auto', 'scroll'].includes(style.overflowY) && found !== document.documentElement && found !== document.body
                  && found.tagName !== 'DIALOG' && found.scrollHeight > found.clientHeight + 1);
          })
          .map(found => `${found.tagName.toLowerCase()}.${String(found.className).slice(0, 24)} ${found.scrollWidth}x${found.scrollHeight}>${found.clientWidth}x${found.clientHeight}`)
        """;

    // Every animation that ends (an endless one, a skeleton's pulse, never does), finished.
    private const string Animations = """
        () => Promise.all(document.getAnimations()
          .filter(running => running.effect?.getComputedTiming().iterations !== Infinity)
          .map(running => running.finished.catch(() => {})))
        """;

    /// <summary>A phone held upright: 390 × 844 CSS pixels.</summary>
    public static ViewportSize Phone => new() { Width = 390, Height = 844 };

    /// <summary>A wide desktop screen: 1600 × 1000 CSS pixels.</summary>
    public static ViewportSize Wide => new() { Width = 1600, Height = 1000 };

    /// <summary>Shows the page as a phone does (<see cref="Phone" />), and waits for it to settle at that size.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task that completes once the page has settled.</returns>
    public static Task AsPhone(this IPage page) => page.Resize(Phone);

    /// <summary>Shows the page on a wide screen (<see cref="Wide" />), and waits for it to settle at that size.</summary>
    /// <param name="page">The page.</param>
    /// <returns>A task that completes once the page has settled.</returns>
    public static Task AsWide(this IPage page) => page.Resize(Wide);

    /// <summary>Shows the page at <paramref name="size" />, and waits for it to settle there and for its animations to end.</summary>
    /// <param name="page">The page.</param>
    /// <param name="size">The window's size in CSS pixels: <c>new() { Width = 768, Height = 900 }</c>.</param>
    /// <returns>A task that completes once the page has come to rest.</returns>
    public static async Task Resize(this IPage page, ViewportSize size)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(size);
        await page.SetViewportSizeAsync(size.Width, size.Height).ConfigureAwait(false);
        await page.Settled().ConfigureAwait(false);
        await page.AnimationsDone().ConfigureAwait(false);
    }

    /// <summary>
    ///     Waits for every animation on the page that ends to end — a sheet sliding in, a field scrolled into view — so what
    ///     is measured next is where it comes to rest. An endless one (a skeleton's pulse) is not waited for.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>A task that completes once they have ended.</returns>
    public static Task AnimationsDone(this IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page.EvaluateAsync(Animations);
    }

    /// <summary>
    ///     What makes the page scroll sideways: the page itself when it is wider than the window, and each box reaching past
    ///     the window that no scroller holds. A table or a code block that scrolls sideways within its own box on purpose
    ///     is not reported.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>Each such element — its tag, its first classes and its right edge — or none.</returns>
    public static async Task<IReadOnlyList<string>> ScrollingSideways(this IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return await page.EvaluateAsync<string[]>(PageSideways).ConfigureAwait(false);
    }

    /// <summary>Everything in the open dialog, the dialog too, that scrolls sideways.</summary>
    /// <param name="page">The page.</param>
    /// <returns>Each such element, or none.</returns>
    public static async Task<IReadOnlyList<string>> ScrollingSidewaysInDialog(this IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return await page.EvaluateAsync<string[]>(Sideways, "dialog[open], dialog[open] *").ConfigureAwait(false);
    }

    /// <summary>
    ///     What scrolls either way though it need not: a scroll area or a box clipping its own content. The page itself and
    ///     a dialog are left out — they hold what is taller than the window by scrolling down it.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <returns>Each such element — its tag, its first classes and its sizes — or none.</returns>
    public static async Task<IReadOnlyList<string>> ScrollingNeedlessly(this IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return await page.EvaluateAsync<string[]>(Needless).ConfigureAwait(false);
    }
}
