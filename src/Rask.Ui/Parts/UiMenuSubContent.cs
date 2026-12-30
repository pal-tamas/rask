namespace Rask;

/// <summary>The menu beside the row.</summary>
public abstract partial class UiMenuSubContent : UiBlock
{
    private protected abstract string PanelSlot { get; }

    private protected abstract string PanelLook { get; }

    /// <inheritdoc />
    protected override Component? Render() =>
        Box(PanelSlot, "ui-menu-flyout " + PanelLook, ("open", ""), ("side", "right"), ("rask-menu-pointer", "")).Role("menu").TabIndex(-1)
            .Style("position-anchor:--" + MenuSubScope.Here?.Anchor + (Style is null ? "" : ";" + Style))[Children ?? []];
}
