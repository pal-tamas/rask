namespace Rask;

/// <summary>shadcn's <c>ContextMenuSubTrigger</c>: the row that opens a menu beside it.</summary>
public sealed partial class UiContextMenuSubTrigger : UiMenuSubTrigger
{
    private protected override string Slot => "context-menu-sub-trigger";

    private protected override string? Look => UiLook.ContextMenuSubTrigger;

    private protected override string ArrowLook => UiLook.ContextMenuSubTriggerIconPlaceholder;
}
