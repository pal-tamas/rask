namespace Rask;

/// <summary>shadcn's <c>Menubar</c>: the menus along the top of a window. The arrows go from one to the next, open or not.</summary>
public sealed partial class UiMenubar : UiBlock
{
    /// <inheritdoc />
    protected override Component? Render() => Box("menubar", UiLook.Menubar, ("rask-bar", "horizontal")).Role("menubar")[Children ?? []];
}
