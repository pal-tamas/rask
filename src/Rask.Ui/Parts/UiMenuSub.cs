namespace Rask;

/// <summary>A row and the menu that opens beside it.</summary>
public abstract partial class UiMenuSub : UiBlock
{
    private string? _own;

    // The runtime marks this box data-open while the menu beside is, and finds that menu right after its row.
    private protected static HTMLDivElement SubmenuRoot(HTMLDivElement box) => box.Class("ui-menu-sub");

    private protected Component Inside(IEnumerable<Component?> children) =>
        Context.Provide(new MenuSubScope(_own ??= "ui-menu-sub-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)))[children];
}
