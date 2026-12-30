namespace Rask.Shadcn;

/// <summary>A drawing of Lucide's: an <c>&lt;svg&gt;</c> in the colour of the words around it, as large as what holds it says.</summary>
public abstract partial class UiDrawing : UiPart
{
    /// <summary>Set by a button or a badge: which side of its words the drawing stands on.</summary>
    internal string? Side { get; set; }

    /// <summary>What is inside the <c>&lt;svg&gt;</c>.</summary>
    private protected abstract string Drawing { get; }

    /// <inheritdoc />
    protected override string? TagName => "svg";

    /// <summary>Tells the first and the last drawing of <paramref name="children" /> which side of the words it is on. shadcn writes this data-icon by hand.</summary>
    internal static void Space(IEnumerable<Component?>? children)
    {
        Component?[] all = [.. children ?? []];
        if (all.Length < 2)
        {
            return;
        }

        if (all[0] is UiDrawing first)
        {
            first.Side = "inline-start";
        }

        if (all[^1] is UiDrawing last)
        {
            last.Side = "inline-end";
        }
    }

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        if (Side is not null)
        {
            data["icon"] = Side;
        }
    }

    /// <inheritdoc />
    protected override IEnumerable<Component?> RenderChildren() => [Markup.Raw.Value(Drawing)];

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
