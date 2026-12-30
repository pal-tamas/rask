namespace Rask.Shadcn;

/// <summary>shadcn's <c>TooltipTrigger</c>: the element written inside, or an outlined button around its words.</summary>
public sealed partial class UiTooltipTrigger : Component
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] children = [.. Children ?? []];
        var element = children is [Element own] ? own : (UiButton)Ui.Button.Outline[children];
        if (TooltipScope.Here is { Place.Id: var id })
        {
            var hangs = "anchor-name:--" + id;
            element.Style = element.Style is { } said && !said.Contains(hangs, StringComparison.Ordinal) ? said + ";" + hangs : element.Style ?? hangs;
            element.Aria = Pairs.With(element.Aria, ("describedby", id));
        }

        if (element is UiButton button)
        {
            button.Drawn("tooltip-trigger", null);
        }

        BuilderRuntime.MarkChanged(element);
        return element;
    }
}
