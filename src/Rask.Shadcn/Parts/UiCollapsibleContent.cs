namespace Rask.Shadcn;

/// <summary>shadcn's <c>CollapsibleContent</c>: what is shown and hidden.</summary>
public sealed partial class UiCollapsibleContent : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = CollapsibleScope.Here;
        var open = scope?.Open != false;
        Id ??= scope?.ContentId;
        return Box("collapsible-content", null, (open ? "open" : "closed", "")).Hidden(!open)[Children ?? []];
    }
}
