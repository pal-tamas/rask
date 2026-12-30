namespace Rask.Shadcn;

/// <summary>shadcn's <c>Tooltip</c>: a word on what the pointer is over, or the keyboard is on.</summary>
/// <remarks>It describes its trigger to assistive tech. A button with an icon alone needs a name of its own besides.</remarks>
public sealed partial class UiTooltip : Component
{
    private string? _own;

    /// <inheritdoc />
    protected override Component? Render()
    {
        _own ??= "ui-tooltip-" + UiInstanceCounter.Next().ToString(CultureInfo.InvariantCulture);
        // The runtime opens the words while the pointer is over this box, which draws nothing itself.
        return Span.Class("contents").Data(("slot", "tooltip"), ("rask-tooltip", _own))[Context.Provide(new TooltipScope(new PopupScope(_own)))[Children ?? []]];
    }
}
