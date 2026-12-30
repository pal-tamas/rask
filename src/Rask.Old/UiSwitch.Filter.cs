using Rask.Core.Forms;

namespace Rask.Old;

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
            Id ??= FieldId.Derive(this, null, Bind, Label);
            Bind = cell.Bind;
        }

        Live ??= true;

        BuilderRuntime.MarkChanged(this);
    }
}
