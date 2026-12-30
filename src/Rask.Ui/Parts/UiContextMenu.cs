namespace Rask;

/// <remarks>
///     <para><b>API Reference</b></para>
///     <para>shadcn's <c>ContextMenu</c>: a menu where the reader right-clicks, or asks for it with the keyboard's menu key.</para>
///     <para><b>Usage</b></para>
///     <para>A phone has no right click, and nothing says the menu is there: offer what it does somewhere else as well.</para>
/// </remarks>
public sealed partial class UiContextMenu : Component
{
    private string? _own;

    /// <inheritdoc />
    protected override Component? Render() =>
        Context.Provide(new PopupScope(_own ??= "ui-context-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture)))[Children ?? []];
}
