namespace Rask;

public sealed partial class UiDrawerOverlay : UiBlock
{
    // The page is dimmed once, however many drawers stand over it.
    private static bool IsDrawn => ModalScope.Here?.IsNested != true;
}
