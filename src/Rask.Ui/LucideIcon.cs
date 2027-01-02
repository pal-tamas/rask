namespace Rask;

/// <summary>One of Lucide's icons, hidden from assistive tech.</summary>
[RaskChainGroup(typeof(Lucide), "Named")]
public sealed partial class LucideIcon : UiDrawing
{
    private string _name = "";
    private string _drawing = "";

    private protected override string Drawing => _drawing;

    private protected override string? Look => "lucide lucide-" + _name;

    internal static LucideIcon Of(string name, string drawing)
    {
        var icon = Lucide.Named;
        (icon._name, icon._drawing) = (name, drawing);
        BuilderRuntime.MarkChanged(icon);
        return icon;
    }

    /// <summary>The same drawing once more: a component stands in one place.</summary>
    internal LucideIcon Again() => Of(_name, _drawing);

    private protected override void Say(Dictionary<string, string?> data, Dictionary<string, string?> aria)
    {
        base.Say(data, aria);
        aria["hidden"] = "true";
    }
}
