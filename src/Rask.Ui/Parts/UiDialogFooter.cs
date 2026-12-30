namespace Rask;

/// <summary>shadcn's <c>DialogFooter</c>.</summary>
public sealed partial class UiDialogFooter : UiPart
{
    /// <inheritdoc />
    protected override string? TagName => "div";

    private protected override string Slot => "dialog-footer";

    private protected override string? Look => UiLook.DialogFooter;
}
