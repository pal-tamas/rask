namespace Rask;

/// <summary>shadcn's <c>AlertDialogCancel</c>: no. Outlined, and it closes the question.</summary>
public sealed partial class UiAlertDialogCancel : UiButtonBase
{
    private protected override (string Name, string? Value)[] Asks => ModalScope.Here?.Closes ?? [];
}
