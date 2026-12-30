namespace Rask.Shadcn;

/// <summary>One of Lucide's icons: an <c>&lt;svg&gt;</c>, hidden from assistive tech, as large as what holds it says.</summary>
[RaskChainGroup(typeof(Lucide), "Named")]
public sealed partial class LucideIcon : UiPart
{
    private string _name = "";
    private string _drawing = "";

    /// <summary>Set by a button: which side of its words the icon stands on.</summary>
    internal string? Side { get; set; }

    /// <inheritdoc />
    protected override string? TagName => "svg";

    private protected override string? Look => "lucide lucide-" + _name;

    internal static LucideIcon Of(string name, string drawing)
    {
        var icon = Lucide.Named;
        (icon._name, icon._drawing) = (name, drawing);
        BuilderRuntime.MarkChanged(icon);
        icon.Children = new Component?[] { Markup.Raw.Value(drawing) };
        return icon;
    }

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        aria["hidden"] = "true";
        if (Side is not null)
        {
            data["icon"] = Side;
        }
    }

    /// <inheritdoc />
    protected override void WriteAttributes(StringBuilder sb)
    {
        base.WriteAttributes(sb);
        AppendAttr(sb, "width", "24");
        AppendAttr(sb, "height", "24");
        AppendAttr(sb, "viewBox", "0 0 24 24");
        AppendAttr(sb, "fill", "none");
        AppendAttr(sb, "stroke", "currentColor");
        AppendAttr(sb, "stroke-width", "2");
        AppendAttr(sb, "stroke-linecap", "round");
        AppendAttr(sb, "stroke-linejoin", "round");
    }
}
