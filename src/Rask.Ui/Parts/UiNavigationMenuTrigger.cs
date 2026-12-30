namespace Rask;

public sealed partial class UiNavigationMenuTrigger : UiBlock
{
    /// <summary>Whether it opens nothing now.</summary>
    public bool? Disabled { get; set; }

    // The browser opens the panel on a press; the runtime under the pointer and by the arrow down (rask-hooks/navigation.ts).
    private HTMLButtonElement Trigger(HTMLButtonElement button) => button.Type(Rask.Core.ButtonType.Button).Disabled(Disabled == true)
        .Style("anchor-name:--" + PopupScope.Here?.Id).Attributes(Pairs.Of(("popovertarget", PopupScope.Here?.Id), ("aria-expanded", "false")));
}
