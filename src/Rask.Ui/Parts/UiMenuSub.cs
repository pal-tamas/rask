namespace Rask;

/// <summary>A row and the menu that opens beside it.</summary>
public abstract partial class UiMenuSub : Component
{
    private string? _own;

    private protected abstract string BoxSlot { get; }

    /// <inheritdoc />
    protected override Component? Render() =>
        // The runtime marks this box data-open while the menu beside is, and finds that menu right after its row.
        Div.Class("ui-menu-sub").Data("slot", BoxSlot)[
            Context.Provide(new MenuSubScope(_own ??= "ui-menu-sub-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)))[Children ?? []]
        ];
}
