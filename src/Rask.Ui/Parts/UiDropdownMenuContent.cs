namespace Rask;

/// <summary>shadcn's <c>DropdownMenuContent</c>: the menu under its button.</summary>
public sealed partial class UiDropdownMenuContent : UiMenuContent
{
    private protected override string PanelSlot => "dropdown-menu-content";

    private protected override string PanelLook => UiLook.DropdownMenuContent;

    private protected override (Ui.Side Side, Ui.Align Align, int Gap, int Shift) Lies => (Ui.Side.Bottom, Ui.Align.Start, 4, 0);
}
