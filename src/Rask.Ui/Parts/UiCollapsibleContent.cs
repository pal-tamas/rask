namespace Rask;

/// <summary>shadcn's <c>CollapsibleContent</c>: what is shown and hidden.</summary>
public sealed partial class UiCollapsibleContent : UiBlock
{
    private static HTMLDivElement Panel(HTMLDivElement panel)
    {
        var (scope, open) = (CollapsibleScope.Here, CollapsibleScope.Here?.Open != false);
        return panel.Id(scope?.ContentId).Hidden(!open).Data(open ? "open" : "closed", "");
    }
}
