using System.Linq.Expressions;

namespace Rask;

/// <summary><c>Ui.Switch.ShowsArchived(() =&gt; Archived)</c>: a list's "Archived" filter.</summary>
public static class UiSwitchArchived
{
    /// <summary>
    ///     The list's "Archiváltak" filter over an <c>IArchivable</c> aggregate: on, the list shows its archived rows —
    ///     <c>Ui.Switch.ShowsArchived(() =&gt; Archived)</c> in a <see cref="UiFilters" />, and
    ///     <c>Vehicle.Where(…).Archived(Archived)</c> for the rows.
    /// </summary>
    /// <param name="entry">The switch's entry.</param>
    /// <param name="bind">The page's <c>[QueryParam] bool</c> the filter is kept in.</param>
    /// <returns>The switch.</returns>
    public static UiSwitch ShowsArchived(this RaskSeed_UiSwitch entry, Expression<Func<bool>> bind)
    {
        ArgumentNullException.ThrowIfNull(bind);
        UiSwitch filter = entry.Bind(bind);
        filter.Label = RaskStrings.Get(RaskString.FilterArchived, "Archived");
        return filter;
    }
}
