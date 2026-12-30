namespace Rask;

/// <summary>shadcn's <c>AlertDialogAction</c>: yes. It runs its handler and closes the question.</summary>
public sealed partial class UiAlertDialogAction : UiButtonBase
{
    private protected override (string Name, string? Value)[] Asks => ModalScope.Here?.Closes ?? [];
}
