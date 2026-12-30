namespace Rask.Shadcn;

/// <summary>shadcn's <c>DropdownMenuSubContent</c>: the menu beside the row.</summary>
public sealed partial class UiDropdownMenuSubContent : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render() =>
        Box("dropdown-menu-sub-content", "ui-menu-flyout " + Look.DropdownMenuContent + " " + Look.DropdownMenuSubContent, ("open", ""), ("side", "right"), ("rask-menu-pointer", "")).Role("menu").TabIndex(-1)
            .Style("position-anchor:--" + MenuSubScope.Here?.Anchor + (Style is null ? "" : ";" + Style))[Children ?? []];
}
