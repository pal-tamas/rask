namespace Rask.Shadcn;

/// <summary>shadcn's <c>TabsTrigger</c>: a tab, which shows the content of the same <see cref="Value" />.</summary>
public sealed partial class UiTabsTrigger : UiPart
{
    /// <summary>What the tab and its content are called.</summary>
    public string? Value { get; set; }

    /// <summary>Whether it can't be chosen.</summary>
    public bool? Disabled { get; set; }

    /// <inheritdoc />
    protected override bool BypassRenderCache => true;

    /// <inheritdoc />
    protected override string? TagName => "button";

    private protected override string Slot => "tabs-trigger";

    private protected override string? PartRole => "tab";

    private protected override string? Look => Shadcn.Look.TabsTrigger;

    private protected override string? PartId => TabsScope.Here?.TabId(Value ?? "");

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        UiDrawing.Space(Children);
        var name = Value ?? "";
        data["rask-tab"] = name;
        if (TabsScope.Here is not { } scope)
        {
            return;
        }

        if (Disabled != true)
        {
            scope.Offer(name);
        }

        var shown = scope.Shows(name);
        aria["selected"] = shown ? "true" : "false";
        aria["controls"] = scope.PanelId(name);
        TabIndex = shown ? 0 : -1;
        if (shown)
        {
            data["selected"] = "";
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        AppendAttr(sb, "type", "button");
        if (Disabled == true)
        {
            AppendAttr(sb, "disabled", null);
        }
    }
}
