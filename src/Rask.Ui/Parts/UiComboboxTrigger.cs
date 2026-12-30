namespace Rask;

/// <summary>shadcn's <c>ComboboxTrigger</c>: a button that opens the list, for a combobox whose input stands inside it.</summary>
public sealed partial class UiComboboxTrigger : Component
{
    // The arrow is put in once, whatever the button is drawn again for.
    private readonly LucideIcon _arrow = Lucide.ChevronDown.Class(UiLook.ComboboxTriggerIcon);

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = PickerScope.Of("ComboboxTrigger");
        var picker = scope.Picker;
        var button = TriggerButton.Of(Children);
        if (button.Children?.Contains(_arrow) != true)
        {
            button.Children = [.. button.Children ?? [], _arrow];
        }

        button.Id ??= picker.Ask.ControlId;
        button.Role = "combobox";
        button.Aria = picker.Names(button.Aria);
        if (button is UiButtonBase own && picker.Ask.Locked)
        {
            own.Disabled = true;
        }

        return TriggerButton.Asked(button, "combobox-trigger", [("popovertarget", picker.PanelId)], "anchor-name:--" + picker.ListId);
    }
}
