using Microsoft.Playwright;

namespace Rask.Testing;

/// <summary>
///     A list row's ⋯ — <c>Ui.RowActions</c>, the row's last cell, or a <c>Ui.Dropdown</c> menu of the page's own, its items
///     grouped or not — opened, and one of its items chosen by its key: <c>await RowMenu.Choose(row, "edit");</c>. Rask's
///     own items are <c>"view"</c>, <c>"edit"</c> and <c>"remove"</c>; an item the page adds is chosen by its own key, bare
///     or keyed by the row (<c>"choose"</c> finds <c>choose-17</c>).
/// </summary>
public static class RowMenu
{
    /// <summary>A row's ⋯ button.</summary>
    public const string Opener = "[data-ui-row-actions] button[data-rask-key=more]";

    /// <summary>A row's edit item — never an editor's own buttons, whose keys say which row they are for.</summary>
    public const string Edit = "[data-ui-row-actions] [data-rask-key=edit]";

    /// <summary>A row's delete item — never an editor's bin (<c>remove-row-…</c>).</summary>
    public const string Remove = "[data-ui-row-actions] [data-rask-key=remove]";

    /// <summary>
    ///     Opens the menu of <paramref name="row" /> that holds the item keyed <paramref name="item" /> and clicks the item. A
    ///     delete then asks in the layout's <c>Ui.Confirm</c>: <c>await Controls.Answer(page)</c> says yes.
    /// </summary>
    /// <param name="row">The row: <c>page.Locator("tbody tr").Filter(new() { HasText = "Ann" })</c>.</param>
    /// <param name="item">The item's key: <c>"view"</c>, <c>"edit"</c>, <c>"remove"</c>, or one the page added.</param>
    /// <returns>A task that completes once the item is clicked.</returns>
    public static async Task Choose(ILocator row, string item)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentException.ThrowIfNullOrWhiteSpace(item);
        // Every menu of the row is on the page, closed: the item says which one to open. Its key bare first, then keyed by
        // the row; a group's own key (ask-17 over ask-missing-17) is never an item.
        var exact = row.Locator($"[role=menu] [data-rask-key=\"{item}\"]:not([role=group])");
        var keyed = row.Locator($"[role=menu] [data-rask-key^=\"{item}-\"]:not([role=group])");
        await exact.Or(keyed).First.WaitForAsync(new() { State = WaitForSelectorState.Attached }).ConfigureAwait(false);
        var target = await exact.CountAsync().ConfigureAwait(false) > 0 ? exact.First : keyed.First;
        var menu = await target.EvaluateAsync<string>("found => found.closest('[role=menu]').id").ConfigureAwait(false);
        await row.Locator($"[popovertarget=\"{menu}\"]").First.ClickAsync().ConfigureAwait(false);
        await target.ClickAsync().ConfigureAwait(false);
    }
}
