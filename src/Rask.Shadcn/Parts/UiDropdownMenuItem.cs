namespace Rask.Shadcn;

/// <summary>shadcn's <c>DropdownMenuItem</c>: a row that runs something, or, with an <c>Href</c>, goes somewhere.</summary>
public sealed partial class UiDropdownMenuItem : UiMenuRow
{
    /// <summary><c>.Destructive</c> for what can't be undone.</summary>
    public Ui.DropdownMenuItemVariant? Variant { get; set; }

    private protected override string Slot => "dropdown-menu-item";

    private protected override string? Look => Shadcn.Look.DropdownMenuItem;

    private protected override (string Name, string Value)[] Marks => [("variant", Variant == Ui.DropdownMenuItemVariant.Destructive ? "destructive" : "default")];
}
