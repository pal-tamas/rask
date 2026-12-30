namespace Rask.Shadcn;

/// <summary>shadcn's <c>TabsContent</c>: what the tab of the same <see cref="Value" /> shows.</summary>
public sealed partial class UiTabsContent : UiBlock
{
    /// <summary>What the content and its tab are called.</summary>
    public string? Value { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override Component? Render()
    {
        var name = Value ?? "";
        var scope = TabsScope.Here;
        var shown = scope?.Shows(name) != false;
        Id ??= scope?.PanelId(name);
        return Box("tabs-content", Look.TabsContent, Pairs.When(shown, "selected", "")).Role("tabpanel").TabIndex(shown ? 0 : -1).Hidden(!shown)
            .Aria(Pairs.With(Aria, Pairs.When(scope is not null, "labelledby", scope?.TabId(name))))[Children ?? []];
    }
}
