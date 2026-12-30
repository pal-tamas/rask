namespace Rask.Shadcn;

/// <summary>shadcn's <c>CollapsibleTrigger</c>: the button written inside, or an outlined one around its words.</summary>
public sealed partial class UiCollapsibleTrigger : Component
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        Component?[] children = [.. Children ?? []];
        var button = children is [UiButton own] ? own : (UiButton)Ui.Button.Outline[children];
        if (CollapsibleScope.Here is not { } scope)
        {
            return button;
        }

        return button.Drawn("collapsible-trigger", null).Disabled(button.Disabled == true || scope.Disabled).OnClick(scope.Turn)
            .Asking(("aria-expanded", scope.Open ? "true" : "false"), ("aria-controls", scope.ContentId), (scope.Open ? "data-panel-open" : "data-panel-closed", ""));
    }
}
