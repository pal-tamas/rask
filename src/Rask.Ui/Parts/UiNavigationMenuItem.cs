namespace Rask;

public sealed partial class UiNavigationMenuItem : UiBlock
{
    private string? _own;

    private Component Scoped(Component whole) =>
        Context.Provide(new PopupScope(_own ??= "ui-navigation-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)))[whole];
}
