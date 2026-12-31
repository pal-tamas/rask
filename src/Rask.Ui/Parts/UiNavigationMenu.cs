namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>
///         shadcn's <c>NavigationMenu</c>: the site's own links in a row, some of which open a panel of more. The pointer opens it, and so do a press and
///         the arrow down.
///     </para>
/// </remarks>
public sealed partial class UiNavigationMenu : UiBlock
{
    private static HTMLElement Root(HTMLElement nav) => nav.Data("rask-navigation", "");

    private Component Scoped(Component whole) => Context.Provide(new NavigationMenuScope(Align ?? Ui.Align.Start))[whole];
}
