using System.Globalization;
using Rask.Core.Forms;

namespace Rask.Old;

/// <summary>
///     What a <see cref="UiTabs" /> tells the tabs inside it: how they are drawn and which one is
///     selected.
/// </summary>
/// <remarks>
///     The tabs are written by the CALLER, inside the tablist's children, so there is no call site at which
///     the tablist could hand each one its state. Each tab asks as it renders, in document order, and is
///     told its name and whether it is the selected one.
/// </remarks>
internal sealed class UiTabScope(
    Ui.TabsVariant variant,
    Ui.TabsSize size,
    string? chosen,
    bool flagged)
{
    private int _count;
    private string? _shown;

    internal Ui.TabsVariant Variant => variant;

    internal Ui.TabsSize Size => size;

    /// <summary>
    ///     The names the row's field takes: each enabled tab's, added as it takes its place. A browser sends only
    ///     the name of a tab the reader could press, so anything else is refused (<c>OfferedGuard</c>).
    /// </summary>
    internal OfferedOptions? Offered { get; init; }

    /// <summary>Whether the row switches the list beneath it, so a tab pressed starts the list at its first page.</summary>
    internal bool SwitchesList { get; init; }

    /// <summary>The selected tab's name, as far as the tabs rendered so far say.</summary>
    internal string? Selected => chosen ?? _shown;

    /// <summary>
    ///     Takes a tab's place in the row and answers what it is called and whether it is selected.
    /// </summary>
    /// <param name="name">The tab's own name; a tab without one is known by its place, <c>"0"</c>, <c>"1"</c>…</param>
    /// <param name="selected">The tab's own <c>Selected</c>, which counts until a tab has been chosen.</param>
    /// <param name="first">
    ///     Whether this tab may be the one shown when nothing says which is, and a name the row's field takes: a
    ///     disabled tab is neither.
    /// </param>
    internal (string Name, bool Selected) Place(string? name, bool selected, bool first)
    {
        var known = name ?? _count.ToString(CultureInfo.InvariantCulture);
        _count++;

        // A tab that may be shown is one the reader can press: a disabled tab offers nothing.
        if (first)
        {
            Offered?.Offer(known);
        }

        if (chosen is not null)
        {
            return (known, string.Equals(chosen, known, StringComparison.Ordinal));
        }

        // A tab that says it is selected is. Otherwise the first tab is — unless a later one in this row
        // says so, which is what `flagged` reports before any of them has rendered.
        var shown = _shown is null && (selected || (!flagged && first));
        if (shown)
        {
            _shown = known;
        }

        return (known, shown);
    }
}
