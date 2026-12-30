namespace Rask;

/// <summary>shadcn's <c>ComboboxEmpty</c>: what the list says when nothing matches.</summary>
public sealed partial class UiComboboxEmpty : Component
{
    /// <summary>Classes for it.</summary>
    public string? Class { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("ComboboxEmpty");
        var waiting = RaskStrings.Get(RaskString.SelectLoading, "Loading...");
        var row = Div.Class(UiLook.ComboboxEmpty, Class).Data(Pairs.Of(
            ("slot", "combobox-empty"), ("rask-list-empty", ""), Pairs.When(view.Rows.Count > 0, "hidden", ""), Pairs.When(picker.Asks, "rask-list-loading", waiting)));
        return row[picker.AwaitsFirstAnswer ? [waiting] : Children ?? [RaskStrings.Get(RaskString.SelectEmpty, "No results found")]];
    }
}
