namespace Rask;

/// <summary>A drawing of Lucide's: an <c>&lt;svg&gt;</c> in the colour of the words around it, as large as what holds it says.</summary>
public abstract partial class UiDrawing : UiPart
{
    /// <summary>Set by a button or a badge: which side of its words the drawing stands on.</summary>
    internal string? Side { get; set; }

    /// <summary>Where it stands in a drawing it is a part of: a dot of a chart.</summary>
    public double? X { get; set; }

    /// <summary>Where it stands in a drawing it is a part of.</summary>
    public double? Y { get; set; }

    /// <summary>How wide it is where no class says it. 24 when unset.</summary>
    public double? Width { get; set; }

    /// <summary>How high it is where no class says it. 24 when unset.</summary>
    public double? Height { get; set; }

    /// <summary>What it is filled with. Nothing when unset.</summary>
    public string? Fill { get; set; }

    /// <summary>The colour of its lines. That of the words around it when unset.</summary>
    public string? Stroke { get; set; }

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
        if (X is { } x)
        {
            AppendAttr(sb, "x", Number(x));
        }

        if (Y is { } y)
        {
            AppendAttr(sb, "y", Number(y));
        }

        AppendAttr(sb, "width", Number(Width ?? 24));
        AppendAttr(sb, "height", Number(Height ?? 24));
        AppendAttr(sb, "viewBox", "0 0 24 24");
        AppendAttr(sb, "fill", Fill ?? "none");
        AppendAttr(sb, "stroke", Stroke ?? "currentColor");
        AppendAttr(sb, "stroke-width", "2");
        AppendAttr(sb, "stroke-linecap", "round");
        AppendAttr(sb, "stroke-linejoin", "round");
    }

    private static string Number(double value) => value.ToString(CultureInfo.InvariantCulture);
}
