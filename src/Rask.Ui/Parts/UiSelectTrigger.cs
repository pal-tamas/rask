namespace Rask;

/// <summary>shadcn's <c>SelectTrigger</c>: the button that shows what is chosen and opens the list.</summary>
public sealed partial class UiSelectTrigger : UiBlock
{
    /// <summary>How tall it is.</summary>
    public Ui.SelectTriggerSize? Size { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var (picker, view, _) = PickerScope.Of("SelectTrigger");
        return Button.Id(Id ?? picker.Ask.ControlId).Type(Rask.Core.ButtonType.Button).Role("combobox").Disabled(picker.Ask.Locked).Class(UiLook.SelectTrigger, Class)
            .Style("anchor-name:--" + picker.ListId + (Style is null ? "" : ";" + Style)).Aria(picker.Names(Aria)).Attributes(("popovertarget", picker.PanelId))
            .Data(Pairs.With(Data, ("slot", "select-trigger"), ("size", Size is Ui.SelectTriggerSize.Sm ? "sm" : "default"), Pairs.When(view.Faces.Count == 0, "placeholder", "")))[
            Children ?? [Ui.SelectValue],
            Lucide.ChevronDown.Class(UiLook.SelectTriggerIcon)
        ];
    }
}
