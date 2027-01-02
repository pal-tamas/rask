namespace Rask;

/// <summary>shadcn's <c>TabsContent</c>: what the tab of the same <see cref="Value" /> shows.</summary>
public sealed partial class UiTabsContent : UiBlock
{
    /// <summary>What the content and its tab are called.</summary>
    public string? Value { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    private HTMLDivElement Panel(HTMLDivElement panel)
    {
        var (name, scope) = (Value ?? "", TabsScope.Here);
        var shown = scope?.Shows(name) != false;
        return panel.Id(scope?.PanelId(name)).TabIndex(shown ? 0 : -1).Hidden(!shown).Data(Pairs.Of(Pairs.When(shown, "selected", "")))
            .Aria(Pairs.Of(Pairs.When(scope is not null, "labelledby", scope?.TabId(name))));
    }
}
