namespace Rask;

/// <summary>shadcn's <c>ResizablePanel</c>: one of the panels, as large as the reader made it.</summary>
public sealed partial class UiResizablePanel : UiBlock
{
    /// <summary>How much of the group it takes at first, in hundredths: 25. An equal share of what is left when unset.</summary>
    public double? DefaultSize { get; set; }

    /// <summary>The least of the group it can be made, in hundredths; 0 when unset.</summary>
    public double? MinSize { get; set; }

    /// <summary>The most of the group it can be made, in hundredths; 100 when unset.</summary>
    public double? MaxSize { get; set; }

    private HTMLDivElement Panel(HTMLDivElement box) =>
        box.Style(string.Create(CultureInfo.InvariantCulture, $"flex:{DefaultSize ?? ResizableScope.Here?.Share ?? 1} 1 0px;min-width:0;min-height:0;overflow:auto"))
            .Data("rask-panel", string.Create(CultureInfo.InvariantCulture, $"{MinSize ?? 0} {MaxSize ?? 100}"));
}
