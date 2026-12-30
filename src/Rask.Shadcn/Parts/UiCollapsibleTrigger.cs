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

        return button.Drawn("collapsible-trigger", null).Disabled(button.Disabled == true || scope.Disabled).OnClick(scope.Turn)
            .Asking(("aria-expanded", scope.Open ? "true" : "false"), ("aria-controls", scope.ContentId), (scope.Open ? "data-panel-open" : "data-panel-closed", ""));
    }
}
