namespace Rask;

/// <summary>shadcn's <c>TabsList</c>: the row, or the column, of tabs.</summary>
public sealed partial class UiTabsList : UiBlock
{
    private static HTMLDivElement List(HTMLDivElement list) =>
        list.Data("rask-tabs", TabsScope.Here?.Says).Aria(Pairs.Of(Pairs.When(TabsScope.Here?.Vertical == true, "orientation", "vertical")));

    // The field a chosen tab is told by stands with the tabs.
    private static Component Inside(IEnumerable<Component?> children) => Markup.Fragment[TabsScope.Here?.Field, children];
}
