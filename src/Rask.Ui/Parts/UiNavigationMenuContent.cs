namespace Rask;

public sealed partial class UiNavigationMenuContent : UiBlock
{
    // Base UI moves it to the end of the page, into the one box of the menu. Here the box is drawn around each, where the keyboard meets it: after its trigger.
    private static Component Scoped(Component content) =>
        Context.Provide((NavigationMenuScope.Here ?? new NavigationMenuScope(Ui.Align.Start)) with { Panel = content })[Ui.NavigationMenuPositioner.Align(NavigationMenuScope.Here?.Align)];
}
