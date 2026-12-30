namespace Rask.Shadcn;

/// <summary>shadcn's <c>DropdownMenuSub</c>: a row and the menu that opens beside it.</summary>
public sealed partial class UiDropdownMenuSub : Component
{
    private string? _own;

    /// <inheritdoc />
    protected override Component? Render() =>
        // The runtime marks this box data-open while the menu beside is, and finds that menu right after its row.
        Div.Class("ui-menu-sub").Data("slot", "dropdown-menu-sub")[
            Context.Provide(new MenuSubScope(_own ??= "ui-menu-sub-" + UiInstanceCounter.Next().ToString(CultureInfo.InvariantCulture)))[Children ?? []]
        ];
}
