using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     A paged Rask list read as a person reads it, page after page: <c>await page.Rows(2)</c> is every row's first two
///     cells, <c>await page.RowOf("Ann")</c> the row holding "Ann" on whichever page it is.
/// </summary>
/// <remarks>
///     A row is a data <c>tbody tr</c> of the table — the open dialog's or flyout's when one is open, the page's otherwise.
///     Every read first waits until the page has settled and the table's skeleton rows (Rask's loading placeholders, which
///     an app never types) are gone, within the site's <see cref="RaskSite.Patience" />; the next page is the pager's
///     <c>next</c> button.
/// </remarks>
public static class PageLists
{
    // The skeleton rows Rask draws while a table loads, and its "nothing here" row: neither is data.
    private const string Placeholders = ":not([data-rask-key^=ui-skeleton]):not([data-rask-key=ui-empty])";

    private const string Row = "table tbody tr" + Placeholders;

    // Only what is shown: a closed dialog's table is in the page too.
    private const string Shown = Row + ":visible";

    private const string Skeleton = "table tbody tr[data-rask-key^=ui-skeleton]";

    private const string Next = "[data-rask-key=next]:visible:not([disabled]):not([aria-disabled=true])";

    // A row's cells' words, the controls in them (the ⋯, a tooltip, a popover) left out.
    private const string Cells = """
        (rows, count) => rows.map(row =>
          [...row.querySelectorAll('td')].slice(0, count).map(cell => {
            const words = cell.cloneNode(true);
            words.querySelectorAll('button, [role=tooltip], [popover]').forEach(control => control.remove());
            return words.textContent.trim();
          }).join(' | '))
        """;

    /// <summary>
    ///     Every row of the list, from the page it shows on to its last: each row's first <paramref name="columns" /> cells'
    ///     words, joined by <c>" | "</c> — <c>"Ann | Red"</c>.
    /// </summary>
    /// <param name="page">The page.</param>
    /// <param name="columns">How many of each row's cells to read.</param>
    /// <returns>The rows, in the list's order.</returns>
    public static async Task<IReadOnlyList<string>> Rows(this IPage page, int columns)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(columns);
        List<string> rows = [];
        do
        {
            rows.AddRange(await (await page.Loaded().ConfigureAwait(false)).EvaluateAllAsync<string[]>(Cells, columns).ConfigureAwait(false));
        }
        while (await page.NextPage().ConfigureAwait(false));

        return rows;
    }

    /// <summary>The row holding <paramref name="text" />, on whichever page of the list it is: an empty locator when none does.</summary>
    /// <param name="page">The page, showing the list from the page to look from.</param>
    /// <param name="text">Text the row holds.</param>
    /// <returns>The row, on the page now shown; its count is 0 when no page holds it.</returns>
    public static async Task<ILocator> RowOf(this IPage page, string text)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        var row = (await page.Loaded().ConfigureAwait(false)).Filter(new() { HasText = text }).First;
        var more = true;
        while (more && await row.CountAsync().ConfigureAwait(false) == 0)
        {
            more = await page.NextPage().ConfigureAwait(false);
            row = (await page.Loaded().ConfigureAwait(false)).Filter(new() { HasText = text }).First;
        }

        return row;
    }

    /// <summary>Shows the list's next page when there is one, and waits until its rows are there.</summary>
    /// <param name="page">The page.</param>
    /// <returns><c>true</c> when it moved on; <c>false</c> on the last page.</returns>
    public static async Task<bool> NextPage(this IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var next = page.Locator(Next).First;
        if (await next.CountAsync().ConfigureAwait(false) == 0)
        {
            return false;
        }

        var shown = await (await page.Loaded().ConfigureAwait(false)).First.TextContentAsync().ConfigureAwait(false);
        await next.ClickAsync().ConfigureAwait(false);
        var moved = await page.WaitForFunctionAsync(
                "([was, row]) => ([...document.querySelectorAll(row)].find(r => r.offsetParent !== null)?.textContent ?? null) !== was", new object?[] { shown, Row })
            .ConfigureAwait(false);
        await moved.DisposeAsync().ConfigureAwait(false);
        await page.Loaded().ConfigureAwait(false);
        return true;
    }

    // Waits until the page has settled and no skeleton row is left, then names the data rows of the table in view: the open
    // dialog's (an editor, a flyout) when it holds one, the page's otherwise.
    private static async Task<ILocator> Loaded(this IPage page)
    {
        await page.Settled().ConfigureAwait(false);
        var gone = await page.WaitForFunctionAsync("selector => !document.querySelector(selector)", Skeleton,
            new PageWaitForFunctionOptions { PollingInterval = 100 }).ConfigureAwait(false);
        await gone.DisposeAsync().ConfigureAwait(false);
        await page.Settled().ConfigureAwait(false);
        return await page.Locator("dialog[open] table").CountAsync().ConfigureAwait(false) > 0
            ? page.Locator("dialog[open] " + Shown)
            : page.Locator(Shown);
    }
}
