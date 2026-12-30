namespace Rask;

/// <summary>shadcn's <c>SelectTrigger</c>: the button that shows what is chosen and opens the list.</summary>
public sealed partial class UiSelectTrigger : UiBlock
{
    private static HTMLButtonElement Trigger(HTMLButtonElement button)
    {
        var (picker, view, _) = PickerScope.Of("SelectTrigger");
        return button.Id(picker.Ask.ControlId).Type(Rask.Core.ButtonType.Button).Disabled(picker.Ask.Locked).Style("anchor-name:--" + picker.ListId).Aria(picker.Names(null))
            .Attributes(("popovertarget", picker.PanelId)).Data(Pairs.Of(Pairs.When(view.Faces.Count == 0, "placeholder", "")));
    }

    private IEnumerable<Component?> Inside(IEnumerable<Component?> children) => Children is null ? [Ui.SelectValue] : children;
}
