namespace Rask;

/// <summary>shadcn's <c>Tooltip</c>: a word on what the pointer is over, or the keyboard is on.</summary>
/// <remarks>It describes its trigger to assistive tech. A button with an icon alone needs a name of its own besides.</remarks>
public sealed partial class UiTooltip : Component
{
    private string? _own;

    /// <inheritdoc />
    protected override Component? Render()
    {
        _own ??= "ui-tooltip-" + InstanceNumbers.Next().ToString(CultureInfo.InvariantCulture);
        return Context.Provide(new TooltipScope(new PopupScope(_own)))[Children ?? []];
    }
}
