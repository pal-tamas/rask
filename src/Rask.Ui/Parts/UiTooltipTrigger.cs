namespace Rask;

/// <summary>shadcn's <c>TooltipTrigger</c>: the button written inside, or a plain one around its words.</summary>
public sealed partial class UiTooltipTrigger : UiBlock
{
    // The runtime opens the words while the pointer is over this element or over them.
    private Element Trigger(Element opener, string slot) => TooltipScope.Here is { Place.Id: var id }
        ? Opener(opener, slot, null, "anchor-name:--" + id, [("aria-describedby", id), ("data-rask-tooltip", id)])
        : opener;
}
