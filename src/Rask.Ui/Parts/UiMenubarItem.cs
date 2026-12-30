namespace Rask;

/// <summary>shadcn's <c>MenubarItem</c>: a row that runs something, or, with an <c>Href</c>, goes somewhere.</summary>
public sealed partial class UiMenubarItem : UiMenuRow
{
    /// <summary><c>.Destructive</c> for what can't be undone.</summary>
    public Ui.DropdownMenuItemVariant? Variant { get; set; }

    private protected override string Slot => "menubar-item";

    private protected override string? Look => UiLook.DropdownMenuItem + " " + UiLook.MenubarItem;

    private protected override (string Name, string Value)[] Marks => [("variant", Variant == Ui.DropdownMenuItemVariant.Destructive ? "destructive" : "default")];
}
