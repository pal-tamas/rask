namespace Rask;

/// <summary>Base UI's <c>Menubar</c>: one stop of the Tab key, whose arrows go from one menu to the next, open or not.</summary>
internal static class MenubarPrimitive
{
    internal static HTMLDivElement Root(HTMLDivElement bar) => bar.Data("rask-bar", "horizontal");
}
