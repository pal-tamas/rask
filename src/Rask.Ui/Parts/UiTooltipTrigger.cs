namespace Rask;

/// <summary>shadcn's <c>TooltipTrigger</c>: the element written inside, or an outlined button around its words.</summary>
public sealed partial class UiTooltipTrigger : Component
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var element = TriggerButton.Of(Children);
        // The runtime opens the words while the pointer is over this element or over them.
        return TooltipScope.Here is { Place.Id: var id }
            ? TriggerButton.Asked(element, "tooltip-trigger", [("aria-describedby", id), ("data-rask-tooltip", id)], "anchor-name:--" + id)
            : element;
    }
}
