namespace Rask.Shadcn;

/// <summary>shadcn's <c>CollapsibleTrigger</c>: the button written inside, or an outlined one around its words.</summary>
public sealed partial class UiCollapsibleTrigger : Component
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var button = TriggerButton.Of(Children);
        if (CollapsibleScope.Here is not { } scope)
        {
            return button;
        }

        if (scope.Disabled && button is UiButton own)
        {
            own.Disabled = true;
        }

        button.OnClick = new Callback<PointerEvent>(_ => scope.Turn());
        // The data-* is Base UI's mark for an open one, which a class at the call site may read.
        var marks = Pairs.With(button.Data);
        marks.Remove("panel-open");
        if (scope.Open)
        {
            marks["panel-open"] = "";
        }

        button.Data = marks;

        return TriggerButton.Asked(button, "collapsible-trigger", [("aria-expanded", scope.Open ? "true" : "false"), ("aria-controls", scope.ContentId)]);
    }
}
