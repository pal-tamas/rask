namespace Rask;

/// <summary>shadcn's <c>ComboboxValue</c>: what is chosen. In the button of a combobox its words; among <c>Ui.ComboboxChips</c> a chip for each answer.</summary>
public sealed partial class UiComboboxValue : Component
{
    /// <summary>Shown while nothing is chosen.</summary>
    public string? Placeholder { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("ComboboxValue");
        if (Children is { } written)
        {
            return Fragment[written];
        }

        if (picker.Ask.Many)
        {
            return Fragment[view.Faces.Select(static face => Ui.ComboboxChip.Key(face.Value ?? "").Value(face.Value)[face.Text])];
        }

        // Marked, so the browser can say a pick in it before the page has.
        var words = view.Says ?? Placeholder ?? picker.Ask.Placeholder ?? RaskStrings.Get(RaskString.SelectChoose, "Choose...");
        return Span.Class("ui-no-box").Data("rask-list-words", words)[words];
    }
}
