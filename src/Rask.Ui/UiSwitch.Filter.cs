using System.Linq.Expressions;

namespace Rask;

// In a Ui.Filters: bound to the address, live, and said by its label alone while it is on.
public sealed partial class UiSwitch : IUiFilterField
{
    /// <inheritdoc />
    UiFilterEntry IUiFilterField.Filter()
    {
        var cell = UiFilterCell<bool>.Over(Bind, "Ui.Switch");
        return new UiFilterEntry(Label ?? cell.Name, null, cell.Value, cell.Key);
    }

    /// <inheritdoc />
    void IUiFilterField.Take(UiFilters set)
    {
        var cell = UiFilterCell<bool>.Over(Bind, "Ui.Switch").In(set);
        if (cell.IsNot(Bind))
        {
            Id ??= UiFieldId.Derive(this, null, Bind, Label);
            Bind = cell.Bind;
        }

        Live ??= true;

        BuilderRuntime.MarkChanged(this);
    }
}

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
