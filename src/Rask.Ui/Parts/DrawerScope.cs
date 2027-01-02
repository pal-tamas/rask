namespace Rask;

/// <summary>What shadcn's <c>useDrawer()</c> hands the parts inside a drawer.</summary>
internal sealed record DrawerScope(Ui.SwipeDirection SwipeDirection, bool ShowSwipeHandle, bool HasSnapPoints, bool Modal)
{
    internal static DrawerScope Here => Context.Get<DrawerScope>() ?? throw new InvalidOperationException("A part of a drawer stands inside Ui.Drawer.");
}
