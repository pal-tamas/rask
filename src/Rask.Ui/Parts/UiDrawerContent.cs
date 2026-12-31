namespace Rask;

public sealed partial class UiDrawerContent : UiModalContent
{
    private static bool HasSnapPoints => DrawerScope.Here.HasSnapPoints;

    private static bool Modal => DrawerScope.Here.Modal;

    private static bool ShowSwipeHandle => DrawerScope.Here.ShowSwipeHandle;

    private static string SwipeAxis => DrawerScope.Here.SwipeDirection is Ui.SwipeDirection.Down or Ui.SwipeDirection.Up ? "y" : "x";

    internal static string Name(Ui.SwipeDirection direction) => direction switch
    {
        Ui.SwipeDirection.Up => "up",
        Ui.SwipeDirection.Right => "right",
        Ui.SwipeDirection.Left => "left",
        _ => "down",
    };

    // The panel itself takes the focus, so the page behind it may be dimmed first, as in shadcn's.
    private static new Component Portal(Component? overlay, Component viewport) => Markup.Fragment[overlay, viewport];

    private static new HTMLDivElement Popup(HTMLDivElement popup) => popup.TabIndex(-1).Autofocus(true)
        .Data(Pairs.Of(("open", ""), ("swipe-direction", Name(DrawerScope.Here.SwipeDirection))));
}
