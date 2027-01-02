namespace Rask;

/// <summary>shadcn's <c>ComboboxTrigger</c>: a button that opens the list: the combobox itself where its input stands inside the list, else only an arrow beside that input.</summary>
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

        if (!picker.HasButton)
        {
            // The keyboard and a screen reader have the input.
            return Opener(Kit.Off(opener.TabIndex(-1).Aria("hidden", "true"), picker.Ask.Locked), slot, look, null, [("popovertarget", picker.PanelId)]);
        }

        opener = Kit.Off(picker.Marked(opener).Id(opener.Id ?? picker.Ask.ControlId).Role("combobox").Aria(picker.Names(opener.Aria)), picker.Ask.Locked);
        return Opener(opener, slot, look, "anchor-name:--" + picker.ListId, [("popovertarget", picker.PanelId)]);
    }
}
