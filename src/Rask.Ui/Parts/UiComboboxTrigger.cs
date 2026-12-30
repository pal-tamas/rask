namespace Rask;

/// <summary>shadcn's <c>ComboboxTrigger</c>: a button that opens the list, for a combobox whose input stands inside it.</summary>
public sealed partial class UiComboboxTrigger : UiBlock
{
    // The arrow is put in once, whatever the button is drawn again for.
    private Component? _arrow;

    private Element Trigger(Element opener, string slot, string look, Component arrow)
    {
        var picker = PickerScope.Of("ComboboxTrigger").Picker;
        if (_arrow is null || opener.Children?.Contains(_arrow) != true)
        {
            _arrow = arrow;
            opener.Children = [.. opener.Children ?? [], arrow];
        }

        opener = Kit.Off(opener.Id(opener.Id ?? picker.Ask.ControlId).Role("combobox").Aria(picker.Names(opener.Aria)), picker.Ask.Locked);
        return Opener(opener, slot, look, "anchor-name:--" + picker.ListId, [("popovertarget", picker.PanelId)]);
    }
}
