namespace Rask;

/// <summary>shadcn's <c>ContextMenuItem</c>: a row that runs something, or, with an <c>Href</c>, goes somewhere.</summary>
public sealed partial class UiContextMenuItem : UiMenuRow
{
    /// <summary><c>.Destructive</c> for what can't be undone.</summary>
    public Ui.ContextMenuItemVariant? Variant { get; set; }

    private protected override string Slot => "context-menu-item";

    private protected override string? Look => UiLook.ContextMenuItem;

    private protected override (string Name, string Value)[] Marks => [("variant", Variant == Ui.ContextMenuItemVariant.Destructive ? "destructive" : "default")];
}
