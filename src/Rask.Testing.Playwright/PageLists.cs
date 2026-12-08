using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     A paged Rask list read as a person reads it, page after page: <c>await page.Rows(2)</c> is every row's first two
///     cells, <c>await page.RowOf("Ann")</c> the row holding "Ann" on whichever page it is.
/// </summary>
/// <remarks>A row is a <c>tbody tr</c> of the page's table; the next page is the pager's <c>next</c> button.</remarks>
public static class PageLists
{
    private const string Row = "table tbody tr";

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
            rows.AddRange(await page.Locator(Row).EvaluateAllAsync<string[]>(Cells, columns).ConfigureAwait(false));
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
        var row = page.Locator(Row).Filter(new() { HasText = text }).First;
        var more = true;
        while (more && await row.CountAsync().ConfigureAwait(false) == 0)
        {
            more = await page.NextPage().ConfigureAwait(false);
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

        var shown = await page.Locator(Row).First.TextContentAsync().ConfigureAwait(false);
        await next.ClickAsync().ConfigureAwait(false);
        var moved = await page.WaitForFunctionAsync(
                "was => document.querySelector('table tbody tr')?.textContent !== was", shown)
            .ConfigureAwait(false);
        await moved.DisposeAsync().ConfigureAwait(false);
        await page.Settled().ConfigureAwait(false);
        return true;
    }
}
