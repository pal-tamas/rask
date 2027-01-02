namespace Rask;

/// <summary>What is shown and hidden.</summary>
public abstract partial class UiDisclosureContent : UiBlock
{
    private protected static HTMLDivElement Panel(HTMLDivElement panel)
    {
        var (scope, open) = (CollapsibleScope.Here, CollapsibleScope.Here?.Open != false);
        return panel.Id(scope?.ContentId).Hidden(!open).Data(open ? "open" : "closed", "");
    }
}
