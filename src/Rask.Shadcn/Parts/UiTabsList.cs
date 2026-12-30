namespace Rask.Shadcn;

/// <summary>shadcn's <c>TabsList</c>: the row, or the column, of tabs.</summary>
public sealed partial class UiTabsList : UiBlock
{
    /// <summary><c>.Line</c> underlines the chosen tab in place of a filled one.</summary>
    public Ui.TabsListVariant? Variant { get; set; }

    /// <inheritdoc />
    protected override Component? Render()
    {
        var scope = TabsScope.Here;
        var (name, look) = Variant == Ui.TabsListVariant.Line ? ("line", Look.TabsListVariantLine) : ("default", Look.TabsListVariantDefault);
        return Box("tabs-list", Look.TabsList + " " + look, ("variant", name), ("rask-tabs", scope?.Says)).Role("tablist")
            .Aria(Pairs.With(Aria, Pairs.When(scope?.Vertical == true, "orientation", "vertical")))[scope?.Field, Children ?? []];
    }
}
