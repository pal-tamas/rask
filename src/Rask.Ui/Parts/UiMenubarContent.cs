namespace Rask;

/// <summary>shadcn's <c>MenubarContent</c>: the menu under its word.</summary>
public sealed partial class UiMenubarContent : UiMenuContent
{
    private protected override string PanelSlot => "menubar-content";

    private protected override string PanelLook => UiLook.DropdownMenuContent + " " + UiLook.MenubarContent;

    private protected override (Ui.Side Side, Ui.Align Align, int Gap, int Shift) Lies => (Ui.Side.Bottom, Ui.Align.Start, 8, -4);

    // The other words of the bar are one move away.
    private protected override bool Locks => false;
}
